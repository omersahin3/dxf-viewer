namespace DxfViewer.Api.Dxf;

public readonly record struct Point(double X, double Y);

public static class DxfGeometry
{
    /// <summary>
    /// Bağlantı noktasından yazı bloğunun sol alt köşesine (son satırın taban çizgisinin sol ucu) kayma, yazının kendi
    /// eksenlerinde: <paramref name="width"/> blok genişliği, <paramref name="height"/> blok yüksekliği. Bağlantı yoksa
    /// (TEXT) kayma sıfırdır.
    /// </summary>
    public static (double X, double Y) AttachmentOffset(int? attachment, double width, double height)
    {
        if (attachment is not { } a || a is < 1 or > 9)
        {
            return (0, 0);
        }

        var column = (a - 1) % 3; // 0 sol, 1 orta, 2 sağ
        var row = (a - 1) / 3; // 0 üst, 1 orta, 2 alt
        return (-width * column / 2, -height * (2 - row) / 2);
    }

    /// <summary>MTEXT satır aralığı: AutoCAD'in varsayılanı, taban çizgileri arasında yazı yüksekliğinin 5/3'ü.</summary>
    public const double LineSpacing = 5.0 / 3;

    /// <summary>
    /// Yazının tahmini genişliği ve yüksekliği: en uzun satır × karakter başına 0,6 × yükseklik × genişlik çarpanı;
    /// satırlar arası <see cref="LineSpacing"/>. Kaydırma genişliği (<paramref name="wrap"/>) varsa daha uzun paragraflar o genişliğe
    /// sığan karakter sayısına bölünür. Yükseklik ilk satırın üstünden son satırın taban çizgisine kadardır. Paragraf
    /// biçimi (<paramref name="paragraphs"/>) varsa girintiler satırı sağa kaydırır ve sığan karakteri azaltır, her sekme
    /// bir sekme aralığı kadar yer tutar.
    /// </summary>
    public static (double Width, double Height, int Lines) TextSize(
        string? text,
        double height,
        double? wrap = null,
        double? widthFactor = null,
        IReadOnlyList<DxfParagraph>? paragraphs = null
    )
    {
        if (string.IsNullOrEmpty(text) || height <= 0)
        {
            return (0, height, 1);
        }

        var character = height * 0.6 * (widthFactor ?? 1);
        var lines = 0;
        double widest = 0;
        var all = text.Split('\n');
        for (var k = 0; k < all.Length; k++)
        {
            var paragraph = all[k];
            var f = paragraphs is not null && k < paragraphs.Count ? paragraphs[k] : null;
            double start = 0,
                length = paragraph.Length,
                room = wrap is > 0 and var w ? w : double.PositiveInfinity;
            if (f is not null)
            {
                start = f.Left + Math.Max(0, f.Indent);
                var tabs = paragraph.Count(c => c == '\t');
                length += tabs * (Math.Max(character, f.TabSize) / character - 1);
                room -= start + f.Right;
            }
            var perLine = Math.Max(1, Math.Floor(room / character));
            lines += Math.Max(1, (int)Math.Ceiling(length / perLine));
            widest = Math.Max(widest, start + Math.Min(length, perLine) * character);
        }
        return (widest, height + (lines - 1) * LineSpacing * height, lines);
    }

    public static double PolygonArea(IReadOnlyList<Point> n)
    {
        double total = 0;
        for (var i = 0; i < n.Count; i++)
        {
            var p = n[i];
            var q = n[(i + 1) % n.Count];
            total += p.X * q.Y - q.X * p.Y;
        }
        return Math.Abs(total) / 2;
    }

    /// <summary>
    /// Çember ya da yayın (açılar derece, başlangıçtan bitişe saat yönünün tersine) sınır kutusu. Yayın kutusu uç
    /// noktaları ile yayın geçtiği eksen uçlarından (0°, 90°, 180°, 270°) oluşur. Merkez ± yarıçap kullanılmaz:
    /// çok büyük yarıçaplı, neredeyse düz yaylarda (ör. 88 m yarıçap, 0,01°) sınırları çizimin kat kat dışına taşır.
    /// </summary>
    public static (Point Min, Point Max) CircularExtent(
        Point center,
        double radius,
        double? startDegrees,
        double? endDegrees
    )
    {
        var r = Math.Abs(radius);
        if (startDegrees is not { } a1 || endDegrees is not { } a2)
        {
            return (new Point(center.X - r, center.Y - r), new Point(center.X + r, center.Y + r));
        }

        var sweep = (a2 - a1) % 360;
        if (sweep <= 0)
        {
            sweep += 360;
        }

        double minX = double.MaxValue,
            minY = double.MaxValue,
            maxX = double.MinValue,
            maxY = double.MinValue;
        void Add(double degrees)
        {
            var t = degrees * Math.PI / 180;
            double x = center.X + r * Math.Cos(t),
                y = center.Y + r * Math.Sin(t);
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }
        Add(a1);
        Add(a1 + sweep);
        var start = (a1 % 360 + 360) % 360;
        for (var axis = 0; axis < 360; axis += 90)
        {
            if ((axis - start + 360) % 360 < sweep)
            {
                Add(axis);
            }
        }

        return (new Point(minX, minY), new Point(maxX, maxY));
    }

    /// <summary>
    /// Douglas–Peucker: çizgiden en çok <paramref name="tolerance"/> sapacak kadar nokta atar; ilk ve son nokta kalır.
    /// Yaylardan örneklenmiş sık noktalı çoklu çizgilerde (küçük yarıçaplı doğrama profilleri) noktaların çoğu düşer.
    /// </summary>
    public static IReadOnlyList<Point> Simplify(IReadOnlyList<Point> points, double tolerance)
    {
        if (points.Count <= 2)
        {
            return points;
        }

        var keep = new bool[points.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int A, int B)>();
        stack.Push((0, points.Count - 1));
        while (stack.TryPop(out var r))
        {
            double farthest = 0;
            var index = -1;
            for (var i = r.A + 1; i < r.B; i++)
            {
                var d = SegmentDistance(points[i], points[r.A], points[r.B]);
                if (d > farthest)
                {
                    (farthest, index) = (d, i);
                }
            }
            if (index < 0 || farthest <= tolerance)
            {
                continue;
            }

            keep[index] = true;
            stack.Push((r.A, index));
            stack.Push((index, r.B));
        }
        var result = new List<Point>();
        for (var i = 0; i < points.Count; i++)
        {
            if (keep[i])
            {
                result.Add(points[i]);
            }
        }

        return result.Count == points.Count ? points : result.ToArray();
    }

    private static double SegmentDistance(Point p, Point a, Point b)
    {
        double dx = b.X - a.X,
            dy = b.Y - a.Y,
            length = dx * dx + dy * dy;
        var t = length == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length, 0, 1);
        return Math.Sqrt(Math.Pow(p.X - a.X - t * dx, 2) + Math.Pow(p.Y - a.Y - t * dy, 2));
    }

    /// <summary>Tam çemberde yay parçası sayısı (5°'lik dilimler).</summary>
    private const int CircleSegments = 72;

    /// <summary>
    /// Elips yayı: merkez + u·cos t + v·sin t, t = <paramref name="t1"/>'den <paramref name="sweep"/> kadar (radyan, eksi
    /// saat yönü). Çemberde u ve v dik ve eşit uzunluktadır. Başlangıç noktası her zaman, bitiş noktası istenirse eklenir.
    /// </summary>
    public static void AddArc(
        List<Point> target,
        Point center,
        Point u,
        Point v,
        double t1,
        double sweep,
        bool includeEnd = true
    )
    {
        var part = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (2 * Math.PI) * CircleSegments));
        var end = includeEnd ? part : part - 1;
        for (var k = 0; k <= end; k++)
        {
            var t = t1 + sweep * k / part;
            var (c, s) = (Math.Cos(t), Math.Sin(t));
            target.Add(new Point(center.X + u.X * c + v.X * s, center.Y + u.Y * c + v.Y * s));
        }
    }

    /// <summary>
    /// Köşe + bulge (yay şişkinliği = tan(yay açısı/4)) dizisini noktalara çevirir. Bulge'lı kenarlar yay olarak
    /// parçalanır; kapalı çizgide son köşeden ilk köşeye giden kenar da dahildir (kapanış noktası tekrar eklenmez).
    /// <paramref name="starts"/> verilirse her köşenin kenarının <paramref name="target"/> içinde başladığı sıra
    /// yazılır: kenarın ilk noktası köşenin kendisidir, yay noktaları açıca eşit aralıklıdır.
    /// </summary>
    public static void AddPolyline(
        List<Point> target,
        IReadOnlyList<(Point Point, double Bulge)> vertices,
        bool isClosed,
        List<int>? starts = null
    )
    {
        for (var i = 0; i < vertices.Count; i++)
        {
            starts?.Add(target.Count);
            var (p1, bulge) = vertices[i];
            var isLastEdge = i == vertices.Count - 1;
            if (bulge == 0 || (isLastEdge && !isClosed))
            {
                target.Add(p1);
                continue;
            }

            var p2 = vertices[isLastEdge ? 0 : i + 1].Point;
            double dx = p2.X - p1.X,
                dy = p2.Y - p1.Y,
                d = Math.Sqrt(dx * dx + dy * dy);
            if (d == 0)
            {
                target.Add(p1);
                continue;
            }
            var sweep = 4 * Math.Atan(bulge);
            // Merkez, kirişin ortasından sol dik yönde (d/2)/tan(θ/2) uzaklıktadır.
            var h = d / 2 / Math.Tan(sweep / 2);
            var center = new Point((p1.X + p2.X) / 2 - dy / d * h, (p1.Y + p2.Y) / 2 + dx / d * h);
            var r = Math.Sqrt((p1.X - center.X) * (p1.X - center.X) + (p1.Y - center.Y) * (p1.Y - center.Y));
            var t1 = Math.Atan2(p1.Y - center.Y, p1.X - center.X);
            AddArc(target, center, new Point(r, 0), new Point(0, r), t1, sweep, includeEnd: false);
        }
    }
}

/// <summary>Düzlemde afin dönüşüm: x' = A·x + C·y + E, y' = B·x + D·y + F.</summary>
public readonly record struct DxfTransform(double A, double B, double C, double D, double E, double F)
{
    public static readonly DxfTransform Identity = new(1, 0, 0, 1, 0, 0);

    /// <summary>Uzama yönü (0, 0, -1) olan nesne koordinat sistemi (OCS): X ekseni ters döner.</summary>
    public static readonly DxfTransform MirrorX = new(-1, 0, 0, 1, 0, 0);

    public Point Apply(Point n) => new(A * n.X + C * n.Y + E, B * n.X + D * n.Y + F);

    /// <summary>Yön vektörü (öteleme uygulanmaz).</summary>
    public Point Direction(double x, double y) => new(A * x + C * y, B * x + D * y);

    /// <summary>Önce <paramref name="inner"/>, sonra bu dönüşüm.</summary>
    public DxfTransform Compose(DxfTransform inner) =>
        new(
            A * inner.A + C * inner.B,
            B * inner.A + D * inner.B,
            A * inner.C + C * inner.D,
            B * inner.C + D * inner.D,
            A * inner.E + C * inner.F + E,
            B * inner.E + D * inner.F + F
        );

    public double Determinant => A * D - B * C;

    /// <summary>Çemberi çember olarak koruyan (dönme, eşit ölçek, ayna) dönüşüm mü.</summary>
    public bool IsSimilarity
    {
        get
        {
            var tol = 1e-9 * (Math.Abs(A) + Math.Abs(B) + Math.Abs(C) + Math.Abs(D));
            return (Math.Abs(A - D) <= tol && Math.Abs(B + C) <= tol)
                || (Math.Abs(A + D) <= tol && Math.Abs(B - C) <= tol);
        }
    }

    /// <summary>Blok referansı: blok tabanını sıfıra taşı, ölçekle, dizi aralığı kadar kaydır, döndür, ekleme noktasına taşı.</summary>
    public static DxfTransform ForInsert(
        Point insertionPoint,
        double scaleX,
        double scaleY,
        double angleDegrees,
        Point basePoint,
        double offsetX = 0,
        double offsetY = 0
    )
    {
        var radians = angleDegrees * Math.PI / 180;
        var (c, s) = (Math.Cos(radians), Math.Sin(radians));
        double ma = c * scaleX,
            mb = s * scaleX,
            mc = -s * scaleY,
            md = c * scaleY;
        return new DxfTransform(
            ma,
            mb,
            mc,
            md,
            insertionPoint.X + c * offsetX - s * offsetY - (ma * basePoint.X + mc * basePoint.Y),
            insertionPoint.Y + s * offsetX + c * offsetY - (mb * basePoint.X + md * basePoint.Y)
        );
    }
}
