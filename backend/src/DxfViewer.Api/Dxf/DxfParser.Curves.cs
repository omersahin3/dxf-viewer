namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    /// <summary>
    /// Çoklu çizginin noktaları ve genişlikleri (<see cref="DxfEntity.Widths"/>). Köşe genişlikleri kenarı boyunca
    /// doğrusal değişir; yaylara bölünen kenarda her parça kendi payını alır. Kenarların hepsi aynı sabit genişlikteyse
    /// tek değer, hepsi sıfırsa boş döner (açık çizginin son köşesinin genişliği kullanılmaz).
    /// </summary>
    private static (IReadOnlyList<Point> Points, IReadOnlyList<double>? Widths) Polyline(
        List<(Point Point, double Bulge)> vertices,
        IReadOnlyList<(double Start, double End)>? widths,
        bool isClosed
    )
    {
        var starts = new List<int>(vertices.Count);
        Point[] points;
        if (vertices.TrueForAll(k => k.Bulge == 0))
        {
            points = vertices.Select(k => k.Point).ToArray();
            for (var i = 0; i < vertices.Count; i++)
            {
                starts.Add(i);
            }
        }
        else
        {
            var n = new List<Point>(vertices.Count * 4);
            DxfGeometry.AddPolyline(n, vertices, isClosed, starts);
            points = n.ToArray();
        }

        var edges = isClosed ? vertices.Count : vertices.Count - 1;
        if (widths is null || edges < 1 || points.Length < 2)
        {
            return (points, null);
        }

        var used = widths.Take(edges).ToArray();
        if (used.All(w => w is (0, 0)))
        {
            return (points, null);
        }

        if (used.All(w => w.Start == used[0].Start && w.End == used[0].Start))
        {
            return (points, [used[0].Start]);
        }

        var result = new double[2 * (isClosed ? points.Length : points.Length - 1)];
        for (var i = 0; i < edges; i++)
        {
            var (start, end) = used[i];
            int first = starts[i],
                next = i + 1 < starts.Count ? starts[i + 1] : points.Length,
                parts = next - first;
            for (var k = first; k < next; k++)
            {
                result[2 * k] = start + (end - start) * (k - first) / parts;
                result[2 * k + 1] = start + (end - start) * (k - first + 1) / parts;
            }
        }
        return (points, result);
    }

    private static DxfEntity Ellipse(string layer, int? color, List<(int Code, string Value)> fields)
    {
        var center = new Point(DoubleValue(fields, 10), DoubleValue(fields, 20));
        var u = new Point(DoubleValue(fields, 11), DoubleValue(fields, 21));
        var ratio = DoubleValueOrNull(fields, 40) ?? 1;
        // Küçük eksen = uzama yönü × büyük eksen; uzama yönü -Z ise ters yöndedir.
        var reversed = DoubleValueOrNull(fields, 230) < 0;
        var v = reversed ? new Point(u.Y * ratio, -u.X * ratio) : new Point(-u.Y * ratio, u.X * ratio);
        double t1 = DoubleValue(fields, 41),
            t2 = DoubleValueOrNull(fields, 42) ?? 2 * Math.PI;
        var sweep = t2 - t1;
        while (sweep <= 0)
        {
            sweep += 2 * Math.PI;
        }

        var full = Math.Abs(sweep - 2 * Math.PI) < 1e-6;
        var n = new List<Point>();
        DxfGeometry.AddArc(n, center, u, v, t1, full ? 2 * Math.PI : sweep, includeEnd: !full);
        return new DxfEntity
        {
            Type = "ELLIPSE",
            Layer = layer,
            Color = color,
            Points = n.ToArray(),
            IsClosed = full,
        };
    }

    /// <summary>
    /// SPLINE: 71 derece, 40 düğümler, 10/20 kontrol noktaları, 41 ağırlıklar, 11/21 uydurma noktaları; 70 bayrağının
    /// 1 biti kapalı eğridir. Kontrol noktası varsa NURBS eğrisi örneklenir, yoksa uydurma noktaları birleştirilir.
    /// </summary>
    private static DxfEntity? Spline(string layer, int? color, List<(int Code, string Value)> fields)
    {
        var knots = new List<double>();
        var control = new List<Point>();
        var weights = new List<double>();
        var fit = new List<Point>();
        for (var j = 0; j < fields.Count; j++)
        {
            var (code, value) = fields[j];
            if (code == 40)
            {
                knots.Add(ParseDouble(value));
            }
            else if (code == 41)
            {
                weights.Add(ParseDouble(value));
            }
            else if (code == 10 && j + 1 < fields.Count && fields[j + 1].Code == 20)
            {
                control.Add(new Point(ParseDouble(value), ParseDouble(fields[++j].Value)));
            }
            else if (code == 11 && j + 1 < fields.Count && fields[j + 1].Code == 21)
            {
                fit.Add(new Point(ParseDouble(value), ParseDouble(fields[++j].Value)));
            }
        }
        var points = new List<Point>();
        if (control.Count >= 2)
        {
            AddSpline(
                points,
                IntValueOrNull(fields, 71) ?? 3,
                knots,
                control,
                weights.Count == control.Count ? weights : null
            );
        }
        else
        {
            points.AddRange(fit);
        }

        if (points.Count < 2)
        {
            return null;
        }

        return new DxfEntity
        {
            Type = "SPLINE",
            Layer = layer,
            Color = color,
            Points = points.ToArray(),
            IsClosed = ((IntValueOrNull(fields, 70) ?? 0) & 1) != 0,
        };
    }
}
