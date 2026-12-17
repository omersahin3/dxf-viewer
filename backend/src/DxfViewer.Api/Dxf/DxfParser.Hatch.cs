namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    /// <summary>
    /// HATCH sınır halkaları. Her halka 92 (yol türü) ile başlar; çoklu çizgi yolu köşe + bulge, kenar yolu çizgi,
    /// yay, elips yayı ve spline kenarlarından oluşur. Desenli taramanın çizgi aileleri halkalardan sonra gelir (78).
    /// </summary>
    private static DxfEntity? ParseHatch(string layer, int? color, List<(int Code, string Value)> fields)
    {
        var i = fields.FindIndex(c => c.Code == 91);
        if (i < 0)
        {
            return null;
        }

        var pathCount = ParseInt(fields[i].Value);
        var points = new List<Point>();
        var rings = new List<int>();

        for (var path = 0; path < pathCount; path++)
        {
            while (i < fields.Count && fields[i].Code is not (92 or 75))
            {
                i++;
            }

            if (i >= fields.Count || fields[i].Code != 92)
            {
                break;
            }

            var pathType = ParseInt(fields[i++].Value);
            var start = points.Count;

            if ((pathType & 2) != 0)
            {
                // Çoklu çizgi: 72 bulge var mı, 73 kapalı, 93 köşe sayısı, ardından 10/20[/42].
                var vertexCount = 0;
                for (; i < fields.Count && fields[i].Code is 72 or 73 or 93; i++)
                {
                    if (fields[i].Code == 93)
                    {
                        vertexCount = ParseInt(fields[i].Value);
                    }
                }

                var vertices = new List<(Point, double)>(vertexCount);
                while (
                    vertices.Count < vertexCount
                    && i + 1 < fields.Count
                    && fields[i].Code == 10
                    && fields[i + 1].Code == 20
                )
                {
                    var p = new Point(ParseDouble(fields[i].Value), ParseDouble(fields[i + 1].Value));
                    i += 2;
                    var bulge = 0.0;
                    if (i < fields.Count && fields[i].Code == 42)
                    {
                        bulge = ParseDouble(fields[i++].Value);
                    }

                    vertices.Add((p, bulge));
                }
                DxfGeometry.AddPolyline(points, vertices, isClosed: true);
            }
            else
            {
                while (i < fields.Count && fields[i].Code is not (93 or 92 or 75))
                {
                    i++;
                }

                var edgeCount = i < fields.Count && fields[i].Code == 93 ? ParseInt(fields[i++].Value) : 0;
                for (var k = 0; k < edgeCount; k++)
                {
                    // Her kenar 72 (kenar türü) ile başlar ve bir sonraki 72'ye, yola (92) ya da desene (75) kadar sürer.
                    while (i < fields.Count && fields[i].Code is not (72 or 92 or 75))
                    {
                        i++;
                    }

                    if (i >= fields.Count || fields[i].Code != 72)
                    {
                        break;
                    }

                    var edgeType = ParseInt(fields[i].Value);
                    var end = i + 1;
                    while (end < fields.Count && fields[end].Code is not (72 or 92 or 75))
                    {
                        end++;
                    }

                    AddEdge(points, edgeType, fields, i + 1, end);
                    i = end;
                }
            }
            if (points.Count - start >= 3)
            {
                rings.Add(start);
            }
            else
            {
                points.RemoveRange(start, points.Count - start);
            }
        }
        if (rings.Count == 0)
        {
            return null;
        }

        var solid = (IntValueOrNull(fields, 70) ?? 0) == 1;
        return new DxfEntity
        {
            Type = "HATCH",
            Layer = layer,
            Color = color,
            Points = points.ToArray(),
            Rings = rings.ToArray(),
            Pattern = solid ? "SOLID" : (StringValue(fields, 2) ?? ""),
            PatternLines = solid ? null : HatchLines(fields, i),
            Gradient = solid ? Gradient(fields, i) : null,
        };
    }

    /// <summary>
    /// Degrade (tohum noktalarından sonra): 450 = 1 degrade, 460 açı (radyan), 461 ortalanmamışlık, 462 tek renkli
    /// degradenin açıklığı, 453 renk sayısı; her renk 463 ile başlar, 63 ACI ve 421 gerçek renk (0xRRGGBB), en sonda 470
    /// degradenin adı. Gerçek renk varsa o alınır.
    /// </summary>
    private static DxfGradient? Gradient(List<(int Code, string Value)> fields, int from)
    {
        var at = fields.FindIndex(Math.Min(from, fields.Count), c => c.Code == 450);
        if (at < 0 || ParseInt(fields[at].Value) != 1)
        {
            return null;
        }

        double angle = 0,
            shift = 0,
            tint = 0;
        var name = "LINEAR";
        var colors = new List<int>();
        int? aci = null,
            rgb = null;
        void Flush()
        {
            if (rgb is { } t)
            {
                colors.Add(DxfColor.FromRgb(t));
            }
            else if (aci is { } a)
            {
                colors.Add(a);
            }

            (aci, rgb) = (null, null);
        }
        for (var j = at + 1; j < fields.Count; j++)
        {
            var (code, value) = fields[j];
            switch (code)
            {
                case 460:
                    angle = ParseDouble(value) * 180 / Math.PI;
                    break;
                case 461:
                    shift = Math.Clamp(ParseDouble(value), 0, 1);
                    break;
                case 462:
                    tint = Math.Clamp(ParseDouble(value), 0, 1);
                    break;
                case 463:
                    Flush();
                    break;
                // 463 yazılmamışsa yeni renk, aynı kodun yinelenmesinden anlaşılır.
                case 63:
                    if (aci is not null)
                    {
                        Flush();
                    }

                    aci = ParseInt(value);
                    break;
                case 421:
                    if (rgb is not null)
                    {
                        Flush();
                    }

                    rgb = ParseInt(value);
                    break;
                case 470:
                    name = value.Trim().ToUpperInvariant();
                    break;
            }
        }
        Flush();
        if (colors.Count == 0)
        {
            return null;
        }

        if (name.StartsWith("GR_", StringComparison.Ordinal))
        {
            name = name[3..];
        }

        angle %= 360;
        if (angle < 0)
        {
            angle += 360;
        }

        return new DxfGradient(
            name.Length == 0 ? "LINEAR" : name,
            colors[0],
            colors.Count > 1 ? colors[1] : null,
            angle,
            shift,
            tint
        );
    }

    /// <summary>
    /// Desen çizgi aileleri: 78 (aile sayısı) ardından her aile 53 ile başlar (43/44, 45/46, 79 kesik sayısı, 49
    /// kesikler); desen 47, 98 ya da başka bir grupla biter. Kaydırması çizgiye paralel olan (aralığı sıfır) aileler
    /// çizilemediği için alınmaz.
    /// </summary>
    private static List<DxfHatchLine>? HatchLines(List<(int Code, string Value)> fields, int from)
    {
        var at = fields.FindIndex(Math.Min(from, fields.Count), c => c.Code == 78);
        if (at < 0)
        {
            return null;
        }

        var lines = new List<DxfHatchLine>();
        double angle = 0,
            bx = 0,
            by = 0,
            ox = 0,
            oy = 0;
        List<double>? dashes = null;
        void Flush()
        {
            if (dashes is null)
            {
                return;
            }

            var radians = angle * Math.PI / 180;
            if (Math.Abs(ox * -Math.Sin(radians) + oy * Math.Cos(radians)) > 1e-12)
            {
                lines.Add(new DxfHatchLine(angle, new Point(bx, by), new Point(ox, oy), dashes.ToArray()));
            }
        }
        for (var j = at + 1; j < fields.Count; j++)
        {
            var (code, value) = fields[j];
            if (code == 53)
            {
                Flush();
                (angle, bx, by, ox, oy, dashes) = (ParseDouble(value), 0, 0, 0, 0, []);
            }
            else if (code == 43)
            {
                bx = ParseDouble(value);
            }
            else if (code == 44)
            {
                by = ParseDouble(value);
            }
            else if (code == 45)
            {
                ox = ParseDouble(value);
            }
            else if (code == 46)
            {
                oy = ParseDouble(value);
            }
            else if (code == 49)
            {
                dashes?.Add(ParseDouble(value));
            }
            else if (code != 79)
            {
                break;
            }
        }
        Flush();
        return lines.Count > 0 ? lines : null;
    }

    private static void AddEdge(List<Point> target, int type, List<(int Code, string Value)> fields, int start, int end)
    {
        double D(int code, double fallback = 0)
        {
            for (var j = start; j < end; j++)
            {
                if (fields[j].Code == code)
                {
                    return ParseDouble(fields[j].Value);
                }
            }

            return fallback;
        }
        var center = new Point(D(10), D(20));
        switch (type)
        {
            case 1: // çizgi
                target.Add(center);
                target.Add(new Point(D(11), D(21)));
                break;
            case 2: // çember yayı
            {
                var r = D(40);
                AddArcEdge(target, center, new Point(r, 0), new Point(0, r), D(50), D(51), D(73, 1) != 0);
                break;
            }
            case 3: // elips yayı: 11/21 büyük eksenin ucu (merkeze göre), 40 küçük/büyük oranı
            {
                var u = new Point(D(11), D(21));
                var ratio = D(40, 1);
                AddArcEdge(target, center, u, new Point(-u.Y * ratio, u.X * ratio), D(50), D(51), D(73, 1) != 0);
                break;
            }
            case 4: // spline: 94 derece, 40 düğümler, 10/20 kontrol noktaları, 42 ağırlıklar, 11/21 uydurma noktaları
            {
                var degrees = (int)D(94, 3);
                var nodes = new List<double>();
                var check = new List<Point>();
                var weights = new List<double>();
                var fitPoints = new List<Point>();
                for (var j = start; j < end; j++)
                {
                    var (code, value) = fields[j];
                    if (code == 40)
                    {
                        nodes.Add(ParseDouble(value));
                    }
                    else if (code == 10 && j + 1 < end && fields[j + 1].Code == 20)
                    {
                        check.Add(new Point(ParseDouble(value), ParseDouble(fields[++j].Value)));
                    }
                    else if (code == 42)
                    {
                        weights.Add(ParseDouble(value));
                    }
                    else if (code == 11 && j + 1 < end && fields[j + 1].Code == 21)
                    {
                        fitPoints.Add(new Point(ParseDouble(value), ParseDouble(fields[++j].Value)));
                    }
                }
                if (check.Count >= 2)
                {
                    AddSpline(target, degrees, nodes, check, weights.Count == check.Count ? weights : null);
                }
                else
                {
                    target.AddRange(fitPoints);
                }

                break;
            }
        }
    }

    /// <summary>
    /// Tarama kenarındaki yay; açılar derecedir. Saat yönündeki (73 = 0) yayların açıları ters işaretli saklanır:
    /// gerçek yay -başlangıçtan -bitişe saat yönünde ilerler.
    /// </summary>
    private static void AddArcEdge(
        List<Point> target,
        Point center,
        Point u,
        Point v,
        double begin,
        double end,
        bool counterClockwise
    )
    {
        var sweep = end - begin;
        sweep %= 360;
        if (sweep <= 0)
        {
            sweep += 360;
        }

        var t1 = (counterClockwise ? begin : -begin) * Math.PI / 180;
        DxfGeometry.AddArc(target, center, u, v, t1, (counterClockwise ? sweep : -sweep) * Math.PI / 180);
    }

    /// <summary>NURBS eğrisini de Boor algoritmasıyla örnekler; düğüm vektörü uyumsuzsa kontrol çokgeni kullanılır.</summary>
    private static void AddSpline(List<Point> target, int p, List<double> u, List<Point> check, List<double>? w)
    {
        var n = check.Count;
        if (p < 1 || p >= n || u.Count != n + p + 1 || u[n] <= u[p])
        {
            target.AddRange(check);
            return;
        }
        var sample = Math.Clamp(n * 8, 16, 512);
        var dx = new double[p + 1];
        var dy = new double[p + 1];
        var dw = new double[p + 1];
        for (var s = 0; s <= sample; s++)
        {
            var t = u[p] + (u[n] - u[p]) * s / sample;
            var k = p;
            while (k < n - 1 && u[k + 1] <= t)
            {
                k++;
            }

            for (var j = 0; j <= p; j++)
            {
                var weight = w?[k - p + j] ?? 1;
                var c = check[k - p + j];
                (dx[j], dy[j], dw[j]) = (c.X * weight, c.Y * weight, weight);
            }
            for (var r = 1; r <= p; r++)
            {
                for (var j = p; j >= r; j--)
                {
                    var ii = k - p + j;
                    var denominator = u[ii + p - r + 1] - u[ii];
                    var alpha = denominator == 0 ? 0 : (t - u[ii]) / denominator;
                    dx[j] = (1 - alpha) * dx[j - 1] + alpha * dx[j];
                    dy[j] = (1 - alpha) * dy[j - 1] + alpha * dy[j];
                    dw[j] = (1 - alpha) * dw[j - 1] + alpha * dw[j];
                }
            }

            target.Add(dw[p] == 0 ? check[k] : new Point(dx[p] / dw[p], dy[p] / dw[p]));
        }
    }
}
