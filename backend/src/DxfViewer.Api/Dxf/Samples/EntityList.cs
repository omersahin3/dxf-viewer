using System.Globalization;
using System.Text;
using static DxfViewer.Api.Dxf.DxfWriter;

namespace DxfViewer.Api.Dxf;

/// <summary>Çoklu çizgi köşesi: konum, sonraki kenarın bombesi (bulge = tan(açı/4); 1 yarım daire) ve genişlikleri.</summary>
public readonly record struct Vertex(
    double X,
    double Y,
    double Bulge = 0,
    double? StartWidth = null,
    double? EndWidth = null
)
{
    public static implicit operator Vertex((double X, double Y) p) => new(p.X, p.Y);
}

/// <summary>
/// Tarama deseninin bir çizgi ailesi (DXF'teki 53/43/44/45/46/79/49 grupları): açı (derece), taban noktası, bir sonraki
/// çizgiye kaydırma (dünya koordinatında) ve kesikler (artı çizgi, eksi boşluk, 0 nokta; boşsa düz çizgi).
/// </summary>
public sealed record PatternLine(
    double Angle,
    double BaseX,
    double BaseY,
    double OffsetX,
    double OffsetY,
    params double[] Dashes
)
{
    /// <summary>
    /// <paramref name="angle"/> açılı, birbirinden <paramref name="spacing"/> uzaklıktaki çizgiler; her çizgi bir
    /// öncekine göre çizgi boyunca <paramref name="shift"/> kadar kayar (tuğla derzlerinin şaşırtılması gibi).
    /// </summary>
    public static PatternLine Family(
        double angle,
        double spacing,
        double shift = 0,
        double baseX = 0,
        double baseY = 0,
        params double[] dashes
    )
    {
        var a = angle * Math.PI / 180;
        var (c, s) = (Math.Cos(a), Math.Sin(a));
        return new PatternLine(angle, baseX, baseY, shift * c - spacing * s, shift * s + spacing * c, dashes);
    }
}

/// <summary>Degrade dolgu: AutoCAD'in dokuz degradesinden biri (LINEAR, CYLINDER, SPHERICAL…), iki rengi (0xRRGGBB), açısı.</summary>
public sealed record Gradient(string Name, int Rgb1, int Rgb2, double Angle = 0, bool Centered = true);

/// <summary>Tarama sınırı halkası: çoklu çizgi (köşe + bombe) ya da tam daire.</summary>
public sealed record HatchLoop(Vertex[]? Points = null, (double X, double Y, double R)? Circle = null)
{
    public static HatchLoop Polygon(params Vertex[] points) => new(Points: points);

    public static HatchLoop Rectangle(double x1, double y1, double x2, double y2) =>
        Polygon((x1, y1), (x2, y1), (x2, y2), (x1, y2));

    public static HatchLoop Round(double x, double y, double r) => new(Circle: (x, y, r));
}

/// <summary>
/// Bir alanın (model, kağıt alanı ya da blok) varlıkları. Her yöntem bir DXF kaydı yazar ve kaydın tanıtıcısını
/// döndürür. Kayıtlar AutoCAD'in yazdığı alt sınıf sırasıyla (100 AcDbEntity, 100 AcDbLine…) yazılır.
/// </summary>
public sealed class EntityList(DxfWriter writer, string owner, bool paper)
{
    private readonly StringBuilder _sb = new();

    /// <summary>Alanın BLOCK_RECORD tanıtıcısı (kayıtların sahibi, 330).</summary>
    public string Owner => owner;

    public override string ToString() => _sb.ToString();

    /// <summary>Kaydın başı: tür, tanıtıcı, sahip, katman ve görünüş özellikleri, ardından türün alt sınıfı.</summary>
    private string Begin(string type, Pen pen, string subclass)
    {
        var handle = writer.NextHandle();
        _sb.Append(CultureInfo.InvariantCulture, $"0\n{type}\n5\n{handle}\n330\n{owner}\n100\nAcDbEntity\n");
        if (paper)
        {
            _sb.Append("67\n1\n");
        }

        _sb.Append(CultureInfo.InvariantCulture, $"8\n{pen.Layer}\n");
        if (pen.Linetype is { } linetype)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"6\n{linetype}\n");
        }

        if (pen.Color is { } color)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"62\n{color}\n");
        }

        if (pen.Rgb is { } rgb)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"420\n{rgb}\n");
        }

        if (pen.Lineweight is { } weight)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"370\n{weight}\n");
        }

        if (pen.LinetypeScale is { } scale)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"48\n{F(scale)}\n");
        }

        if (pen.Transparency is { } t)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"440\n{Transparency(t)}\n");
        }

        _sb.Append(CultureInfo.InvariantCulture, $"100\n{subclass}\n");
        return handle;
    }

    private EntityList Pairs(string pairs)
    {
        _sb.Append(pairs);
        return this;
    }

    private static string P(int code, double x, double y) => $"{code}\n{F(x)}\n{code + 10}\n{F(y)}\n{code + 20}\n0\n";

    public string Line(Pen pen, double x1, double y1, double x2, double y2)
    {
        var h = Begin("LINE", pen, "AcDbLine");
        Pairs(P(10, x1, y1) + P(11, x2, y2));
        return h;
    }

    public string Point(Pen pen, double x, double y)
    {
        var h = Begin("POINT", pen, "AcDbPoint");
        Pairs(P(10, x, y));
        return h;
    }

    public string Circle(Pen pen, double x, double y, double r)
    {
        var h = Begin("CIRCLE", pen, "AcDbCircle");
        Pairs(P(10, x, y) + $"40\n{F(r)}\n");
        return h;
    }

    /// <summary>Yay: merkez, yarıçap, başlangıç ve bitiş açısı (derece, saat yönünün tersine).</summary>
    public string Arc(Pen pen, double x, double y, double r, double start, double end)
    {
        var h = Begin("ARC", pen, "AcDbCircle");
        Pairs(P(10, x, y) + $"40\n{F(r)}\n100\nAcDbArc\n50\n{F(start)}\n51\n{F(end)}\n");
        return h;
    }

    public string Rectangle(Pen pen, double x1, double y1, double x2, double y2) =>
        Polyline(pen, true, (x1, y1), (x2, y1), (x2, y2), (x1, y2));

    public string Polyline(Pen pen, bool closed, params Vertex[] vertices) => Polyline(pen, closed, null, vertices);

    /// <summary>LWPOLYLINE; <paramref name="width"/> bütün kenarların sabit genişliği (43), köşe genişlikleri ona baskındır.</summary>
    public string Polyline(Pen pen, bool closed, double? width, params Vertex[] vertices)
    {
        var h = Begin("LWPOLYLINE", pen, "AcDbPolyline");
        _sb.Append(CultureInfo.InvariantCulture, $"90\n{vertices.Length}\n70\n{(closed ? 1 : 0)}\n");
        if (width is { } w)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"43\n{F(w)}\n");
        }

        foreach (var v in vertices)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"10\n{F(v.X)}\n20\n{F(v.Y)}\n");
            if (v.StartWidth is { } s)
            {
                _sb.Append(CultureInfo.InvariantCulture, $"40\n{F(s)}\n");
            }

            if (v.EndWidth is { } e)
            {
                _sb.Append(CultureInfo.InvariantCulture, $"41\n{F(e)}\n");
            }

            if (v.Bulge != 0)
            {
                _sb.Append(CultureInfo.InvariantCulture, $"42\n{F(v.Bulge)}\n");
            }
        }
        return h;
    }

    /// <summary>Eski tip çoklu çizgi (POLYLINE, VERTEX… SEQEND); başlıktaki 40/41 köşe genişliklerinin varsayılanıdır.</summary>
    public string OldPolyline(Pen pen, bool closed, double startWidth, double endWidth, params Vertex[] vertices)
    {
        var h = Begin("POLYLINE", pen, "AcDb2dPolyline");
        _sb.Append(
            CultureInfo.InvariantCulture,
            $"66\n1\n10\n0\n20\n0\n30\n0\n70\n{(closed ? 1 : 0)}\n40\n{F(startWidth)}\n41\n{F(endWidth)}\n"
        );
        foreach (var v in vertices)
        {
            Begin("VERTEX", pen with { Linetype = null, LinetypeScale = null }, "AcDbVertex");
            _sb.Append(CultureInfo.InvariantCulture, $"100\nAcDb2dVertex\n{P(10, v.X, v.Y)}");
            if (v.StartWidth is { } s)
            {
                _sb.Append(CultureInfo.InvariantCulture, $"40\n{F(s)}\n");
            }

            if (v.EndWidth is { } e)
            {
                _sb.Append(CultureInfo.InvariantCulture, $"41\n{F(e)}\n");
            }

            if (v.Bulge != 0)
            {
                _sb.Append(CultureInfo.InvariantCulture, $"42\n{F(v.Bulge)}\n");
            }
        }
        _sb.Append(
            CultureInfo.InvariantCulture,
            $"0\nSEQEND\n5\n{writer.NextHandle()}\n330\n{h}\n100\nAcDbEntity\n8\n{pen.Layer}\n"
        );
        return h;
    }

    /// <summary>
    /// Tek satırlık yazı (TEXT); konum sol alt (taban çizgisi başı). <paramref name="flags"/>: 2 ters, 4 baş aşağı.
    /// Genişlik çarpanı verilmezse stilinki yazılır (AutoCAD oluştururken stilden kopyalar).
    /// </summary>
    public string Text(
        Pen pen,
        double x,
        double y,
        double height,
        string text,
        string style = "Standard",
        double angle = 0,
        double widthFactor = 1,
        int flags = 0
    )
    {
        var h = Begin("TEXT", pen, "AcDbText");
        _sb.Append(CultureInfo.InvariantCulture, $"{P(10, x, y)}40\n{F(height)}\n1\n{text}\n");
        if (angle != 0)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"50\n{F(angle)}\n");
        }

        if (widthFactor != 1)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"41\n{F(widthFactor)}\n");
        }

        _sb.Append(CultureInfo.InvariantCulture, $"7\n{style}\n");
        if (flags != 0)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"71\n{flags}\n");
        }

        _sb.Append("100\nAcDbText\n");
        return h;
    }

    /// <summary>
    /// Çok satırlı yazı (MTEXT). <paramref name="attachment"/> bağlantı noktası: 1 sol üst, 2 orta üst, 3 sağ üst … 9 sağ alt.
    /// <paramref name="width"/> satır kaydırma genişliği (0: kaydırma yok). Yazıdaki biçim kodları (\P paragraf, \H, \f…)
    /// olduğu gibi yazılır; 250 karakterden uzun yazı AutoCAD'deki gibi 3 kodlu parçalara bölünür.
    /// </summary>
    public string MText(
        Pen pen,
        double x,
        double y,
        double height,
        string text,
        int attachment = 1,
        double width = 0,
        string style = "Standard",
        double angle = 0
    )
    {
        var h = Begin("MTEXT", pen, "AcDbMText");
        _sb.Append(
            CultureInfo.InvariantCulture,
            $"{P(10, x, y)}40\n{F(height)}\n41\n{F(width)}\n71\n{attachment}\n72\n5\n"
        );
        for (var i = 0; i < text.Length; i += 250)
        {
            _sb.Append(text.Length - i > 250 ? $"3\n{text.Substring(i, 250)}\n" : $"1\n{text[i..]}\n");
        }

        if (text.Length == 0)
        {
            _sb.Append("1\n\n");
        }

        _sb.Append(CultureInfo.InvariantCulture, $"7\n{style}\n");
        if (angle != 0)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"50\n{F(angle)}\n");
        }

        return h;
    }

    /// <summary>Dolu dörtgen (SOLID); köşeler 1-2-4-3 sırasıyla birleşir, üçgende 4. köşe yazılmaz.</summary>
    public string Solid(
        Pen pen,
        (double X, double Y) p1,
        (double X, double Y) p2,
        (double X, double Y) p3,
        (double X, double Y)? p4 = null
    )
    {
        var h = Begin("SOLID", pen, "AcDbTrace");
        _sb.Append(P(10, p1.X, p1.Y) + P(11, p2.X, p2.Y) + P(12, p3.X, p3.Y));
        if (p4 is { } q)
        {
            _sb.Append(P(13, q.X, q.Y));
        }

        return h;
    }

    /// <summary>Kare SOLID: sol alt köşe ve kenar.</summary>
    public string Square(Pen pen, double x, double y, double size) =>
        Solid(pen, (x, y), (x + size, y), (x, y + size), (x + size, y + size));

    /// <summary>Elips: merkez, büyük eksenin ucu (merkeze göre), küçük/büyük oranı, başlangıç ve bitiş parametresi (radyan).</summary>
    public string Ellipse(
        Pen pen,
        double x,
        double y,
        double majorX,
        double majorY,
        double ratio,
        double start = 0,
        double end = 2 * Math.PI
    )
    {
        var h = Begin("ELLIPSE", pen, "AcDbEllipse");
        Pairs(
            P(10, x, y)
                + P(11, majorX, majorY)
                + $"210\n0\n220\n0\n230\n1\n40\n{F(ratio)}\n41\n{F(start)}\n42\n{F(end)}\n"
        );
        return h;
    }

    /// <summary>Kontrol noktalarıyla tanımlı, uçları sabitlenmiş (clamped) düzgün düğümlü NURBS eğrisi (SPLINE).</summary>
    public string Spline(Pen pen, int degree, params (double X, double Y)[] control)
    {
        var knots = new List<double>();
        var spans = control.Length - degree;
        for (var i = 0; i <= degree; i++)
        {
            knots.Add(0);
        }

        for (var i = 1; i < spans; i++)
        {
            knots.Add((double)i / spans);
        }

        for (var i = 0; i <= degree; i++)
        {
            knots.Add(1);
        }

        var h = Begin("SPLINE", pen, "AcDbSpline");
        _sb.Append(
            CultureInfo.InvariantCulture,
            $"210\n0\n220\n0\n230\n1\n70\n8\n71\n{degree}\n72\n{knots.Count}\n73\n{control.Length}\n74\n0\n"
        );
        foreach (var k in knots)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"40\n{F(k)}\n");
        }

        foreach (var (x, y) in control)
        {
            _sb.Append(P(10, x, y));
        }

        return h;
    }

    /// <summary>
    /// Blok ekleme (INSERT): ölçek, açı ve dizi (MINSERT: sütun/satır sayısı ve aralığı). Öznitelikler (ATTRIB)
    /// eklemenin ardından ayrı kayıtlar olarak gelir ve SEQEND ile biter; konumları dünya koordinatındadır.
    /// </summary>
    public string Insert(
        Pen pen,
        string block,
        double x,
        double y,
        double scaleX = 1,
        double scaleY = 1,
        double angle = 0,
        int columns = 1,
        int rows = 1,
        double columnSpacing = 0,
        double rowSpacing = 0,
        params (string Tag, string Text, double X, double Y, double Height)[] attributes
    )
    {
        var h = Begin("INSERT", pen, "AcDbBlockReference");
        if (attributes.Length > 0)
        {
            _sb.Append("66\n1\n");
        }

        _sb.Append(CultureInfo.InvariantCulture, $"2\n{block}\n{P(10, x, y)}");
        if (scaleX != 1)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"41\n{F(scaleX)}\n");
        }

        if (scaleY != 1)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"42\n{F(scaleY)}\n");
        }

        if (angle != 0)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"50\n{F(angle)}\n");
        }

        if (columns > 1 || rows > 1)
        {
            _sb.Append(
                CultureInfo.InvariantCulture,
                $"70\n{columns}\n71\n{rows}\n44\n{F(columnSpacing)}\n45\n{F(rowSpacing)}\n"
            );
        }

        if (attributes.Length == 0)
        {
            return h;
        }

        foreach (var a in attributes)
        {
            var attribute = writer.NextHandle();
            _sb.Append(
                CultureInfo.InvariantCulture,
                $"0\nATTRIB\n5\n{attribute}\n330\n{h}\n100\nAcDbEntity\n{(paper ? "67\n1\n" : "")}8\n{pen.Layer}\n100\nAcDbText\n"
                    + $"{P(10, a.X, a.Y)}40\n{F(a.Height)}\n1\n{a.Text}\n100\nAcDbAttribute\n2\n{a.Tag}\n70\n0\n"
            );
        }
        _sb.Append(
            CultureInfo.InvariantCulture,
            $"0\nSEQEND\n5\n{writer.NextHandle()}\n330\n{h}\n100\nAcDbEntity\n8\n{pen.Layer}\n"
        );
        return h;
    }

    /// <summary>Öznitelik tanımı (ATTDEF): blok tanımında; görüntüleyici çizmez, eklemedeki ATTRIB değerleri çizilir.</summary>
    public string AttributeDefinition(
        Pen pen,
        string tag,
        string prompt,
        double x,
        double y,
        double height,
        string value = ""
    )
    {
        var h = Begin("ATTDEF", pen, "AcDbText");
        Pairs(
            $"{P(10, x, y)}40\n{F(height)}\n1\n{value}\n100\nAcDbAttributeDefinition\n3\n{prompt}\n2\n{tag}\n70\n0\n"
        );
        return h;
    }

    public string SolidHatch(Pen pen, params HatchLoop[] loops) => Hatch(pen, "SOLID", null, null, loops);

    public string PatternHatch(Pen pen, string name, PatternLine[] lines, params HatchLoop[] loops) =>
        Hatch(pen, name, lines, null, loops);

    public string GradientHatch(Pen pen, Gradient gradient, params HatchLoop[] loops) =>
        Hatch(pen, "SOLID", null, gradient, loops);

    /// <summary>
    /// Tarama (HATCH): sınır halkaları, ardından tarama stili (75: 0 normal, adalar boş kalır) ve desenin çizgi
    /// aileleri ya da degrade. İlk halka dış sınırdır; sonrakiler adalardır.
    /// </summary>
    private string Hatch(Pen pen, string name, PatternLine[]? lines, Gradient? gradient, HatchLoop[] loops)
    {
        var h = Begin("HATCH", pen, "AcDbHatch");
        var solid = lines is null;
        _sb.Append(
            CultureInfo.InvariantCulture,
            $"10\n0\n20\n0\n30\n0\n210\n0\n220\n0\n230\n1\n2\n{name}\n70\n{(solid ? 1 : 0)}\n71\n0\n91\n{loops.Length}\n"
        );
        for (var i = 0; i < loops.Length; i++)
        {
            var external = i == 0 ? 1 : 0;
            if (loops[i].Points is { } points)
            {
                var bulges = points.Any(p => p.Bulge != 0);
                _sb.Append(
                    CultureInfo.InvariantCulture,
                    $"92\n{2 | external}\n72\n{(bulges ? 1 : 0)}\n73\n1\n93\n{points.Length}\n"
                );
                foreach (var p in points)
                {
                    _sb.Append(CultureInfo.InvariantCulture, $"10\n{F(p.X)}\n20\n{F(p.Y)}\n");
                    if (bulges)
                    {
                        _sb.Append(CultureInfo.InvariantCulture, $"42\n{F(p.Bulge)}\n");
                    }
                }
            }
            else if (loops[i].Circle is var (cx, cy, r))
            {
                _sb.Append(
                    CultureInfo.InvariantCulture,
                    $"92\n{external}\n93\n1\n72\n2\n10\n{F(cx)}\n20\n{F(cy)}\n40\n{F(r)}\n50\n0\n51\n360\n73\n1\n"
                );
            }

            _sb.Append("97\n0\n");
        }
        _sb.Append("75\n0\n76\n1\n");
        if (lines is not null)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"52\n0\n41\n1\n77\n0\n78\n{lines.Length}\n");
            foreach (var l in lines)
            {
                _sb.Append(
                    CultureInfo.InvariantCulture,
                    $"53\n{F(l.Angle)}\n43\n{F(l.BaseX)}\n44\n{F(l.BaseY)}\n45\n{F(l.OffsetX)}\n46\n{F(l.OffsetY)}\n79\n{l.Dashes.Length}\n"
                );
                foreach (var d in l.Dashes)
                {
                    _sb.Append(CultureInfo.InvariantCulture, $"49\n{F(d)}\n");
                }
            }
        }
        _sb.Append("47\n0.05\n98\n0\n");
        if (gradient is { } g)
        {
            _sb.Append(
                CultureInfo.InvariantCulture,
                $"450\n1\n451\n0\n460\n{F(g.Angle * Math.PI / 180)}\n461\n{(g.Centered ? 0 : 1)}\n452\n0\n462\n0\n453\n2\n"
            );
            _sb.Append(
                CultureInfo.InvariantCulture,
                $"463\n0\n63\n5\n421\n{g.Rgb1}\n463\n1\n63\n2\n421\n{g.Rgb2}\n470\n{g.Name}\n"
            );
        }
        return h;
    }

    /// <summary>Örtü (WIPEOUT): dikdörtgen alanı zemin rengiyle kapatır; altındaki nesneler görünmez.</summary>
    public string Wipeout(Pen pen, double x1, double y1, double x2, double y2)
    {
        var h = Begin("WIPEOUT", pen, "AcDbWipeout");
        Pairs(
            $"90\n0\n{P(10, x1, y1)}{P(11, x2 - x1, 0)}{P(12, 0, y2 - y1)}13\n1\n23\n1\n340\n0\n70\n7\n280\n1\n281\n50\n282\n50\n283\n0\n"
                + "71\n1\n91\n2\n14\n-0.5\n24\n-0.5\n14\n0.5\n24\n0.5\n"
        );
        return h;
    }

    /// <summary>Öncü (LEADER): noktalar ok ucundan başlar; ok boyu ölçü stilinden (<paramref name="dimStyle"/>) gelir.</summary>
    public string Leader(Pen pen, string dimStyle, params (double X, double Y)[] points)
    {
        var h = Begin("LEADER", pen, "AcDbLeader");
        _sb.Append(
            CultureInfo.InvariantCulture,
            $"3\n{dimStyle}\n71\n1\n72\n0\n73\n3\n74\n0\n75\n0\n40\n0\n41\n0\n76\n{points.Length}\n"
        );
        foreach (var (x, y) in points)
        {
            _sb.Append(P(10, x, y));
        }

        return h;
    }

    /// <summary>
    /// Çoklu öncü (MULTILEADER), yazı içerikli: ok ucu, son öncü noktası, sağa doğru kırık (dogleg) ve yazı. Kayıt
    /// AutoCAD'in yazdığı sırayla: CONTEXT_DATA{ … LEADER{ … LEADER_LINE{ … } } } bölümleri, ardından stil özellikleri.
    /// </summary>
    public string MultiLeader(
        Pen pen,
        string text,
        (double X, double Y) tip,
        (double X, double Y) landing,
        double dogleg,
        double textHeight,
        double arrowSize,
        string textStyle
    )
    {
        var h = Begin("MULTILEADER", pen, "AcDbMLeader");
        const int ByBlock = -1056964608,
            ByLayer = -1073741824; // AcCmColor: 0xC1000000 bloğa, 0xC0000000 katmana göre
        var gap = textHeight * 0.4;
        _sb.Append(
            $"270\n2\n300\nCONTEXT_DATA{{\n40\n1\n{P(10, landing.X + dogleg, landing.Y)}41\n{F(textHeight)}\n140\n{F(arrowSize)}\n"
                + $"145\n{F(gap)}\n290\n1\n304\n{text}\n11\n0\n21\n0\n31\n1\n340\n{textStyle}\n{P(12, landing.X + dogleg + gap, landing.Y)}"
                + $"13\n1\n23\n0\n33\n0\n42\n0\n43\n0\n171\n4\n90\n{ByLayer}\n296\n0\n"
                + "110\n0\n120\n0\n130\n0\n111\n1\n121\n0\n131\n0\n112\n0\n122\n1\n132\n0\n297\n0\n"
                + $"302\nLEADER{{\n290\n1\n291\n1\n{P(10, landing.X, landing.Y)}11\n1\n21\n0\n31\n0\n90\n0\n40\n{F(dogleg)}\n"
                + $"304\nLEADER_LINE{{\n{P(10, tip.X, tip.Y)}91\n0\n305\n}}\n271\n0\n303\n}}\n272\n9\n273\n9\n301\n}}\n"
                + $"340\n0\n90\n101047972\n170\n1\n91\n{ByBlock}\n341\n0\n171\n-2\n290\n1\n291\n1\n41\n{F(dogleg)}\n42\n{F(arrowSize)}\n"
                + $"172\n2\n343\n{textStyle}\n173\n1\n95\n1\n174\n1\n175\n0\n92\n{ByLayer}\n292\n0\n93\n{ByBlock}\n10\n1\n20\n1\n30\n1\n43\n0\n"
        );
        return h;
    }

    /// <summary>
    /// Ölçü kaydı (DIMENSION, ARC_DIMENSION, LARGE_RADIAL_DIMENSION): çizilmiş hâli adsız bloktadır (*D…) ve dünya
    /// koordinatındadır. <paramref name="fields"/> türün alt sınıf alanları (ölçülen noktalar).
    /// </summary>
    public string Dimension(
        Pen pen,
        string type,
        string block,
        (double X, double Y) definition,
        (double X, double Y) textMiddle,
        int dimensionType,
        string fields,
        string style = "Standard"
    )
    {
        var h = Begin(type, pen, "AcDbDimension");
        Pairs(
            $"2\n{block}\n{P(10, definition.X, definition.Y)}{P(11, textMiddle.X, textMiddle.Y)}70\n{dimensionType | 32}\n3\n{style}\n{fields}"
        );
        return h;
    }

    /// <summary>
    /// AutoCAD tablosu (ACAD_TABLE): çizilmiş hâli adsız bloktadır (*T…), sol üst köşesi ekleme noktasında. Hücre
    /// değerleri de kayda yazılır (AutoCAD tabloyu düzenlerken onları kullanır); görüntüleyici bloğu çizer.
    /// (<paramref name="directionX"/>, <paramref name="directionY"/>) tablonun yatay yönüdür (11/21); (0, 1) 90° döndürülmüş tablo.
    /// </summary>
    public string Table(
        Pen pen,
        string block,
        double x,
        double y,
        double[] rowHeights,
        double[] columnWidths,
        string[,] cells,
        double directionX = 1,
        double directionY = 0
    )
    {
        var h = Begin("ACAD_TABLE", pen, "AcDbBlockReference");
        _sb.Append(
            CultureInfo.InvariantCulture,
            $"2\n{block}\n{P(10, x, y)}100\nAcDbTable\n280\n0\n343\n{block.TrimStart('*')}\n{P(11, directionX, directionY)}90\n22\n"
                + $"91\n{rowHeights.Length}\n92\n{columnWidths.Length}\n93\n0\n94\n0\n95\n0\n96\n0\n"
        );
        foreach (var r in rowHeights)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"141\n{F(r)}\n");
        }

        foreach (var c in columnWidths)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"142\n{F(c)}\n");
        }

        foreach (var cell in cells)
        {
            _sb.Append(
                "171\n1\n172\n0\n173\n0\n174\n0\n175\n1\n176\n1\n91\n0\n178\n0\n145\n0\n92\n0\n"
                    + $"301\nCELL_VALUE\n93\n6\n90\n4\n1\n{cell}\n94\n0\n304\nACVALUE_END\n"
            );
        }

        return h;
    }

    /// <summary>
    /// OLE nesnesi (OLE2FRAME): çerçevenin sol üst ve sağ alt köşesi, nesnenin türü (ör. "Microsoft Excel Çalışma
    /// Sayfası") ve ikili verisi (128 baytlık AutoCAD başlığı + OLE bileşik belgesi; 310 satırlarında onaltılık).
    /// </summary>
    public string Ole(Pen pen, double left, double top, double right, double bottom, string description, byte[] data)
    {
        var h = Begin("OLE2FRAME", pen, "AcDbOle2Frame");
        _sb.Append(
            CultureInfo.InvariantCulture,
            $"70\n2\n3\n{description}\n{P(10, left, top)}{P(11, right, bottom)}71\n2\n72\n0\n90\n{data.Length}\n"
        );
        var hex = Convert.ToHexString(data);
        for (var i = 0; i < hex.Length; i += 254)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"310\n{hex.AsSpan(i, Math.Min(254, hex.Length - i))}\n");
        }

        _sb.Append("1\nOLE\n");
        return h;
    }

    /// <summary>
    /// Bölge ya da katı (REGION, 3DSOLID) AutoCAD 2000–2010 biçiminde: geometri kaydın içinde SAT metnidir. AutoCAD her
    /// satırı şifreler (boşluk dışındaki her karakter 159 − kod; çıkan "^" DXF'te "^ " yazılır) ve 1 koduyla yazar.
    /// </summary>
    public string Modeler(Pen pen, string type, string sat)
    {
        var h = Begin(type, pen, "AcDbModelerGeometry");
        _sb.Append("70\n1\n");
        foreach (var line in sat.Split('\n'))
        {
            var encrypted = new StringBuilder();
            foreach (var c in line)
            {
                var e = c == ' ' ? ' ' : (char)(159 - c);
                encrypted.Append(e == '^' ? "^ " : e.ToString());
            }
            _sb.Append(CultureInfo.InvariantCulture, $"1\n{encrypted}\n");
        }
        return h;
    }

    /// <summary>
    /// Kağıt alanındaki görünüm penceresi (VIEWPORT): kağıtta merkez ve boyut, modelde görünüm merkezi ve yüksekliği
    /// (ölçek = pencere yüksekliği / görünüm yüksekliği), görünüm dönüşü. <paramref name="clip"/> pencereyi kırpan
    /// kağıttaki kapalı çoklu çizginin tanıtıcısı; <paramref name="frozen"/> bu pencerede dondurulan katmanların tanıtıcıları.
    /// Kimlik 1 kağıt alanının kendi penceresidir.
    /// </summary>
    public string Viewport(
        Pen pen,
        int id,
        double x,
        double y,
        double width,
        double height,
        double viewX,
        double viewY,
        double viewHeight,
        double twist = 0,
        string? clip = null,
        params string[] frozen
    )
    {
        var h = Begin("VIEWPORT", pen, "AcDbViewport");
        var flags = 32864 | (clip is null ? 0 : 0x10000);
        _sb.Append(
            CultureInfo.InvariantCulture,
            $"{P(10, x, y)}40\n{F(width)}\n41\n{F(height)}\n68\n{(id == 1 ? 1 : 2)}\n69\n{id}\n12\n{F(viewX)}\n22\n{F(viewY)}\n"
                + $"16\n0\n26\n0\n36\n1\n17\n0\n27\n0\n37\n0\n42\n50\n45\n{F(viewHeight)}\n50\n0\n51\n{F(twist)}\n72\n1000\n90\n{flags}\n"
        );
        if (clip is not null)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"340\n{clip}\n");
        }

        foreach (var f in frozen)
        {
            _sb.Append(CultureInfo.InvariantCulture, $"341\n{f}\n");
        }

        return h;
    }
}
