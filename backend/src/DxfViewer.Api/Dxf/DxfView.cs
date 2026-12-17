namespace DxfViewer.Api.Dxf;

/// <summary>Çizimdeki bir pafta (ör. kat planı): PAFTA katmanındaki kapalı çerçeve ve içindeki başlık.</summary>
public sealed record DxfRegion(string Name, double MinX, double MinY, double MaxX, double MaxY);

public sealed record DxfQueryResult(IReadOnlyList<DxfEntity> Entities, int Total, bool Simplified);

/// <summary>
/// Tıklanan varlık: <see cref="DxfDrawing.Entities"/> içindeki sırası, kaynağı (model alanındaki nesne: tür, AutoCAD
/// tanıtıcısı, blok referansıysa blok adı), uzunluğu ya da çevresi ve kapalıysa alanı (çizim biriminde).
/// </summary>
public sealed record DxfPick(int Index, DxfEntity Entity, DxfObject? Source, double? Length, double? Area);

/// <summary>
/// Ayrıştırılmış çizimin görüntüleyici için hazırlanmış hâli: sınırlar, katman sayıları, paftalar ve
/// görünür alan sorgusu. Her varlığın sınır kutusu bir kez hesaplanır; böylece milyonlarca varlıklı
/// çizimlerde de yalnızca ekrandaki alan, ekran çözünürlüğünde anlamlı ayrıntıyla gönderilir.
/// </summary>
public sealed class DxfView
{
    /// <summary>Paftaların (kat planlarının) çerçeve ve başlıklarının çizildiği katman.</summary>
    public const string SheetLayer = "PAFTA";

    private readonly double _ox,
        _oy;
    private readonly float[] _box; // varlık başına minX, minY, maxX, maxY (_ox/_oy'ye göre)
    private readonly float[] _size; // görünürlük boyutu (dünya birimi); yazılarda yüksekliğin 1/8'i

    public DxfDrawing Drawing { get; }
    public (Point Min, Point Max)? Bounds { get; }
    public IReadOnlyList<DxfRegion> Regions { get; }
    public IReadOnlyDictionary<string, int> LayerEntityCounts { get; }

    public DxfView(DxfDrawing drawing)
    {
        Drawing = drawing;
        Bounds = drawing.Bounds();
        (_ox, _oy) = Bounds is { } s ? (s.Min.X, s.Min.Y) : (0, 0);

        var v = drawing.Entities;
        _box = new float[v.Count * 4];
        _size = new float[v.Count];
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < v.Count; i++)
        {
            var (min, max) = Box(v[i]);
            _box[i * 4] = (float)(min.X - _ox);
            _box[i * 4 + 1] = (float)(min.Y - _oy);
            _box[i * 4 + 2] = (float)(max.X - _ox);
            _box[i * 4 + 3] = (float)(max.Y - _oy);
            // Görüntüleyici 4 pikselden küçük yazıları çizmez; yazının boyutu buna göre ölçeklenir.
            _size[i] = v[i].Type is "TEXT" or "MTEXT"
                ? (float)((v[i].Height ?? 0) / 8)
                : (float)Math.Max(max.X - min.X, max.Y - min.Y);
            counts[v[i].Layer] = counts.GetValueOrDefault(v[i].Layer) + 1;
        }
        // Katman listesindeki sayılar düzenlerin kağıttaki varlıklarını da kapsar.
        foreach (var layout in drawing.Layouts)
        {
            foreach (var e in layout.Content.Entities)
            {
                counts[e.Layer] = counts.GetValueOrDefault(e.Layer) + 1;
            }
        }

        LayerEntityCounts = counts;
        Regions = FindRegions(drawing);
    }

    internal static (Point Min, Point Max) Box(DxfEntity v)
    {
        if (v.Points.Count == 0)
        {
            return (default, default);
        }

        double minX = double.MaxValue,
            minY = double.MaxValue,
            maxX = double.MinValue,
            maxY = double.MinValue;
        foreach (var n in v.Points)
        {
            minX = Math.Min(minX, n.X);
            minY = Math.Min(minY, n.Y);
            maxX = Math.Max(maxX, n.X);
            maxY = Math.Max(maxY, n.Y);
        }
        if (v.Radius is { } r)
        {
            ((minX, minY), (maxX, maxY)) = DxfGeometry.CircularExtent(v.Points[0], r, v.StartAngle, v.EndAngle);
        }
        // Geniş çoklu çizgi noktalarının iki yanına yarı genişliği kadar taşar.
        if (v.Widths is { Count: > 0 } widths && widths.Max() / 2 is > 0 and var half)
        {
            (minX, minY, maxX, maxY) = (minX - half, minY - half, maxX + half, maxY + half);
        }

        if (TextFrame(v) is var (p, w, h, c, s))
        {
            (minX, minY, maxX, maxY) = (p.X, p.Y, p.X, p.Y);
            foreach (var (x, y) in new[] { (w * c, w * s), (-h * s, h * c), (w * c - h * s, w * s + h * c) })
            {
                minX = Math.Min(minX, p.X + x);
                minY = Math.Min(minY, p.Y + y);
                maxX = Math.Max(maxX, p.X + x);
                maxY = Math.Max(maxY, p.Y + y);
            }
        }
        return (new Point(minX, minY), new Point(maxX, maxY));
    }

    /// <summary>
    /// Yazı bloğunun dikdörtgeni: sol alt köşesi, yazı ekseninde genişliği ve yüksekliği, açısının kosinüs ve sinüsü.
    /// Bağlantı noktasından sol alt köşeye kayılır, yazı açısıyla döndürülür; ters yazı bağlantı noktasının öbür yanına
    /// uzanır. Genişlik tahminidir (en uzun satır, karakter başına 0,6 × yükseklik × genişlik çarpanı). Bölüm biçimleri
    /// varsa en büyük yükseklik ve çarpan alınır: kutu küçük kalmaz. Yazı değilse null.
    /// </summary>
    private static (Point Corner, double Width, double Height, double Cos, double Sin)? TextFrame(DxfEntity v)
    {
        if (v.Type is not ("TEXT" or "MTEXT") || v.Height is not { } textHeight || v.Points.Count == 0)
        {
            return null;
        }

        var (size, factor) = (textHeight, v.WidthFactor ?? 1);
        if (v.Spans is { } spans)
        {
            foreach (var span in spans)
            {
                (size, factor) = (Math.Max(size, span.Height), Math.Max(factor, span.WidthFactor));
            }
        }

        var (w, h, _) = DxfGeometry.TextSize(v.Text, size, v.Width, factor, v.Paragraphs);
        // Paragraf hizası, girinti ve sekmeler satırları sütun genişliğinin herhangi bir yerine taşıyabilir: kutu
        // sütunun tamamıdır.
        if ((v.Alignment is not null || v.Paragraphs is not null) && v.Width is { } column)
        {
            w = Math.Max(w, column);
        }

        var angle = (v.Angle ?? 0) * Math.PI / 180;
        var (c, s) = (Math.Cos(angle), Math.Sin(angle));
        var (ox, oy) = DxfGeometry.AttachmentOffset(v.Attachment, w, h);
        if (v.Backward)
        {
            ox = -ox - w;
        }

        return (new Point(v.Points[0].X + ox * c - oy * s, v.Points[0].Y + ox * s + oy * c), w, h, c, s);
    }

    /// <summary>
    /// PAFTA katmanındaki kapalı çerçeveler; başka bir çerçevenin içinde kalanlar (iç çerçeve, antet) elenir.
    /// Pafta adı, çerçevenin içindeki en büyük PAFTA yazısıdır.
    /// </summary>
    private static List<DxfRegion> FindRegions(DxfDrawing c)
    {
        var frames = new List<(double MinX, double MinY, double MaxX, double MaxY, int Order)>();
        foreach (var v in c.Entities)
        {
            if (!v.Layer.Equals(SheetLayer, StringComparison.OrdinalIgnoreCase) || !v.IsClosed || v.Points.Count < 3)
            {
                continue;
            }

            var (min, max) = Box(v);
            if (max.X - min.X > 0 && max.Y - min.Y > 0)
            {
                frames.Add((min.X, min.Y, max.X, max.Y, frames.Count));
            }
        }

        var outerFrames = new List<(double MinX, double MinY, double MaxX, double MaxY, int Order)>();
        foreach (var f in frames.OrderByDescending(f => (f.MaxX - f.MinX) * (f.MaxY - f.MinY)))
        {
            if (!outerFrames.Any(d => f.MinX >= d.MinX && f.MinY >= d.MinY && f.MaxX <= d.MaxX && f.MaxY <= d.MaxY))
            {
                outerFrames.Add(f);
            }
        }

        outerFrames.Sort((a, b) => a.Order.CompareTo(b.Order));

        var names = new (string? Text, double Height)[outerFrames.Count];
        foreach (var v in c.Entities)
        {
            if (
                v.Type is not ("TEXT" or "MTEXT")
                || string.IsNullOrWhiteSpace(v.Text)
                || v.Points.Count == 0
                || !v.Layer.Equals(SheetLayer, StringComparison.OrdinalIgnoreCase)
            )
            {
                continue;
            }

            var p = v.Points[0];
            var i = outerFrames.FindIndex(d => p.X >= d.MinX && p.X <= d.MaxX && p.Y >= d.MinY && p.Y <= d.MaxY);
            if (i >= 0 && (v.Height ?? 0) > names[i].Height)
            {
                names[i] = (v.Text.Replace('\n', ' ').Trim(), v.Height ?? 0);
            }
        }
        return outerFrames
            .Select((d, i) => new DxfRegion(names[i].Text ?? $"Pafta {i + 1}", d.MinX, d.MinY, d.MaxX, d.MaxY))
            .ToList();
    }

    /// <summary>
    /// Kutuyla kesişen varlıklar. Ekranda <paramref name="pixel"/> (bir pikselin dünya birimi) ölçeğinde yarım
    /// pikselden küçük kalanlar atlanır; sonuç <paramref name="max"/>'yı aşarsa en büyük varlıklar tutulur.
    /// </summary>
    public DxfQueryResult Query(double minX, double minY, double maxX, double maxY, double pixel, int max)
    {
        float x1 = (float)(minX - _ox),
            y1 = (float)(minY - _oy),
            x2 = (float)(maxX - _ox),
            y2 = (float)(maxY - _oy);
        var threshold = (float)(Math.Max(pixel, 0) * 0.5);
        var candidates = new List<int>();
        var total = 0;
        for (var i = 0; i < _size.Length; i++)
        {
            var k = i * 4;
            if (_box[k] > x2 || _box[k + 2] < x1 || _box[k + 1] > y2 || _box[k + 3] < y1)
            {
                continue;
            }

            total++;
            // Noktaların boyutu yoktur; yalnızca sayı sınırında elenirler.
            if (_size[i] >= threshold || Drawing.Entities[i].Type == "POINT")
            {
                candidates.Add(i);
            }
        }

        var simplified = candidates.Count < total;
        if (candidates.Count > max)
        {
            simplified = true;
            candidates = Largest(candidates, Math.Max(max, 0), pixel);
        }
        return new DxfQueryResult(candidates.Select(i => Drawing.Entities[i]).ToList(), total, simplified);
    }

    /// <summary>Boyutu en büyük <paramref name="n"/> varlığı, dosyadaki sıralarını koruyarak seçer (log ölçekli histogram).</summary>
    private List<int> Largest(List<int> candidates, int n, double pixel)
    {
        const int BucketCount = 160;
        var scale = pixel > 0 ? pixel : 1;
        int Bucket(float b) => b <= 0 ? 0 : Math.Clamp((int)(Math.Log2(b / scale) * 4) + 60, 1, BucketCount - 1);

        var buckets = new int[BucketCount];
        foreach (var i in candidates)
        {
            buckets[Bucket(_size[i])]++;
        }

        int thresholdBucket = BucketCount - 1,
            accumulated = 0;
        for (; thresholdBucket > 0 && accumulated + buckets[thresholdBucket] <= n; thresholdBucket--)
        {
            accumulated += buckets[thresholdBucket];
        }

        var takeFromThreshold = n - accumulated;

        var result = new List<int>(n);
        foreach (var i in candidates)
        {
            var d = Bucket(_size[i]);
            if (d > thresholdBucket || (d == thresholdBucket && takeFromThreshold-- > 0))
            {
                result.Add(i);
            }
        }
        return result;
    }

    // ---------------- Seçim (tıklanan nesne) ----------------

    /// <summary>Kaynak nesneler, ürettikleri ilk varlığın sırasına göre (varlıktan nesneye ikili arama için).</summary>
    private (int[] Starts, int[] Objects)? _sources;

    // ---------------- Düzenler (kağıt alanı) ----------------

    private DxfView?[]? _layouts;

    /// <summary>Düzenin kağıttaki varlıklarının görünümü (sorgu ve seçim için); ilk istendiğinde hazırlanır.</summary>
    public DxfView Layout(int index)
    {
        var views = _layouts ??= new DxfView?[Drawing.Layouts.Count];
        return views[index] ??= new DxfView(Drawing.Layouts[index].Content);
    }

    /// <summary>
    /// Düzende (<paramref name="index"/>) kağıt koordinatındaki noktaya tıklanan nesne: önce kağıttaki varlıklar; yakında
    /// yoksa noktayı içeren en üstteki görünüm penceresinin gösterdiği model nesnesi (o pencerede dondurulan katmanlar
    /// hariç). Pencereden seçilen nesne model koordinatında ve model birimindedir; <c>Viewport</c> o pencerenin sırasıdır
    /// (kağıttaki nesnede boş).
    /// </summary>
    public (DxfPick Pick, int? Viewport)? PickInLayout(
        int index,
        double x,
        double y,
        double tolerance,
        IReadOnlySet<string>? hiddenLayers = null
    )
    {
        if (Layout(index).Pick(x, y, tolerance, hiddenLayers) is { } onPaper)
        {
            return (onPaper, null);
        }

        var q = new Point(x, y);
        var viewports = Drawing.Layouts[index].Viewports;
        for (var i = viewports.Count - 1; i >= 0; i--)
        {
            var v = viewports[i];
            if (!v.Contains(q))
            {
                continue;
            }

            var hidden =
                v.FrozenLayers.Count == 0
                    ? hiddenLayers
                    : new HashSet<string>(
                        [.. hiddenLayers ?? new HashSet<string>(), .. v.FrozenLayers],
                        StringComparer.OrdinalIgnoreCase
                    );
            var m = v.ToModel(q);
            return Pick(m.X, m.Y, Math.Max(tolerance, 0) / v.Scale, hidden) is { } inModel ? (inModel, i) : null;
        }
        return null;
    }

    /// <summary>Varlığı üreten model alanı nesnesi (blok referansının bütün varlıkları aynı nesneye aittir).</summary>
    public DxfObject? SourceOf(int entity)
    {
        var (starts, objects) = _sources ??= BuildSources();
        var i = Array.BinarySearch(starts, entity);
        if (i < 0)
        {
            i = ~i - 1;
        }

        if (i < 0)
        {
            return null;
        }

        var o = Drawing.Objects[objects[i]];
        return entity < o.Start + o.Count ? o : null;
    }

    private (int[], int[]) BuildSources()
    {
        var list = new List<(int Start, int Index)>();
        for (var i = 0; i < Drawing.Objects.Count; i++)
        {
            if (Drawing.Objects[i].Count > 0)
            {
                list.Add((Drawing.Objects[i].Start, i));
            }
        }

        list.Sort();
        return (list.Select(x => x.Start).ToArray(), list.Select(x => x.Index).ToArray());
    }

    /// <summary>
    /// (<paramref name="x"/>, <paramref name="y"/>) noktasına tıklanan varlık. Kenarı (yazıda kutusu)
    /// <paramref name="tolerance"/> içinde kalanların en yakını seçilir; eşitlikte üstte çizilen. Yakında kenar yoksa
    /// noktayı içine alan dolgulardan (tarama, SOLID) en küçüğü. Gizli katmanlardaki varlıklar seçilmez.
    /// </summary>
    public DxfPick? Pick(double x, double y, double tolerance, IReadOnlySet<string>? hiddenLayers = null)
    {
        tolerance = Math.Max(tolerance, 0);
        float x1 = (float)(x - tolerance - _ox),
            y1 = (float)(y - tolerance - _oy),
            x2 = (float)(x + tolerance - _ox),
            y2 = (float)(y + tolerance - _oy);
        var q = new Point(x, y);
        (int Index, int Rank, double Distance, double Size) best = (-1, int.MaxValue, double.MaxValue, double.MaxValue);
        for (var i = 0; i < _size.Length; i++)
        {
            var k = i * 4;
            if (_box[k] > x2 || _box[k + 2] < x1 || _box[k + 1] > y2 || _box[k + 3] < y1)
            {
                continue;
            }

            var v = Drawing.Entities[i];
            if (v.Points.Count == 0 || hiddenLayers?.Contains(v.Layer) == true)
            {
                continue;
            }

            var (rank, distance) = Hit(v, q, tolerance);
            if (rank < 0)
            {
                continue;
            }

            var size = (double)(_box[k + 2] - _box[k]) * (_box[k + 3] - _box[k + 1]);
            // Aynı uzaklıkta sonra çizilen (üstteki) seçilir; dolgularda en küçüğü.
            if (rank < best.Rank || rank == best.Rank && (rank == 0 ? distance <= best.Distance : size <= best.Size))
            {
                best = (i, rank, distance, size);
            }
        }
        if (best.Index < 0)
        {
            return null;
        }

        var e = Drawing.Entities[best.Index];
        return new DxfPick(best.Index, e, SourceOf(best.Index), Length(e), AreaOf(e));
    }

    /// <summary>Kenar (yazıda kutu) uzaklığı tolerans içindeyse (0, uzaklık), nokta dolgunun içindeyse (1, 0), değilse (-1, 0).</summary>
    private static (int Rank, double Distance) Hit(DxfEntity v, Point q, double tolerance)
    {
        var n = v.Points;
        double distance;
        if (TextFrame(v) is var (corner, w, h, c, s))
        {
            // Yazının kendi eksenlerine çevrilen noktanın dikdörtgene uzaklığı.
            var (dx, dy) = (q.X - corner.X, q.Y - corner.Y);
            var (u, t) = (dx * c + dy * s, -dx * s + dy * c);
            distance = Math.Sqrt(
                Math.Pow(Math.Max(0, Math.Max(-u, u - w)), 2) + Math.Pow(Math.Max(0, Math.Max(-t, t - h)), 2)
            );
        }
        else if (v.Radius is { } r && v.Type is "CIRCLE" or "ARC")
        {
            var d = Math.Sqrt((q.X - n[0].X) * (q.X - n[0].X) + (q.Y - n[0].Y) * (q.Y - n[0].Y));
            distance = Math.Abs(d - r);
            if (
                v.Type == "ARC"
                && !OnArc(Math.Atan2(q.Y - n[0].Y, q.X - n[0].X) * 180 / Math.PI, v.StartAngle ?? 0, v.EndAngle ?? 360)
            )
            {
                // Yayın dışında kalan açıda en yakın yer uç noktalarıdır.
                Point End(double degrees) =>
                    new(n[0].X + r * Math.Cos(degrees * Math.PI / 180), n[0].Y + r * Math.Sin(degrees * Math.PI / 180));
                distance = Math.Min(Distance(q, End(v.StartAngle ?? 0)), Distance(q, End(v.EndAngle ?? 360)));
            }
        }
        else if (n.Count == 1)
        {
            distance = Distance(q, n[0]);
        }
        else
        {
            var rings = v.Rings is { Count: > 0 } list ? list : [0];
            var closed = v.IsClosed || v.Type is "HATCH" or "SOLID" or "WIPEOUT";
            distance = double.MaxValue;
            for (var h2 = 0; h2 < rings.Count; h2++)
            {
                var (start, end) = (rings[h2], h2 + 1 < rings.Count ? rings[h2 + 1] : n.Count);
                for (var i = start; i + 1 < end; i++)
                {
                    distance = Math.Min(distance, SegmentDistance(q, n[i], n[i + 1]));
                }

                if (closed && end - start > 2)
                {
                    distance = Math.Min(distance, SegmentDistance(q, n[end - 1], n[start]));
                }
            }
            // Geniş çoklu çizgi yarı genişliği kadar dolgundur.
            if (v.Widths is { Count: > 0 } widths)
            {
                distance = Math.Max(0, distance - widths.Max() / 2);
            }

            if (distance > tolerance && v.Type is "HATCH" or "SOLID" && Inside(v, q))
            {
                return (1, 0);
            }
        }
        return distance <= tolerance ? (0, distance) : (-1, 0);
    }

    private static bool OnArc(double degrees, double start, double end)
    {
        double Norm(double a) => (a % 360 + 360) % 360;
        var (a, s, e) = (Norm(degrees), Norm(start), Norm(end));
        return s <= e ? a >= s && a <= e : a >= s || a <= e;
    }

    private static double Distance(Point a, Point b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static double SegmentDistance(Point q, Point a, Point b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var length2 = dx * dx + dy * dy;
        var t = length2 == 0 ? 0 : Math.Clamp(((q.X - a.X) * dx + (q.Y - a.Y) * dy) / length2, 0, 1);
        return Distance(q, new Point(a.X + t * dx, a.Y + t * dy));
    }

    /// <summary>Nokta dolgunun içinde mi: halkalar çift-tek kuralıyla (adalar boş).</summary>
    private static bool Inside(DxfEntity v, Point q)
    {
        var n = v.Points;
        var rings = v.Rings is { Count: > 0 } list ? list : [0];
        var inside = false;
        for (var h = 0; h < rings.Count; h++)
        {
            var (start, end) = (rings[h], h + 1 < rings.Count ? rings[h + 1] : n.Count);
            for (int i = start, j = end - 1; i < end; j = i++)
            {
                if (
                    (n[i].Y > q.Y) != (n[j].Y > q.Y)
                    && q.X < (n[j].X - n[i].X) * (q.Y - n[i].Y) / (n[j].Y - n[i].Y) + n[i].X
                )
                {
                    inside = !inside;
                }
            }
        }
        return inside;
    }

    /// <summary>Çizginin uzunluğu ya da kapalı şeklin çevresi; yazı, nokta ve dolgularda null.</summary>
    private static double? Length(DxfEntity v)
    {
        var n = v.Points;
        switch (v.Type)
        {
            case "CIRCLE" when v.Radius is { } r:
                return 2 * Math.PI * r;
            case "ARC" when v.Radius is { } r:
                var sweep = ((v.EndAngle ?? 360) - (v.StartAngle ?? 0)) % 360;
                return r * (sweep <= 0 ? sweep + 360 : sweep) * Math.PI / 180;
            case "TEXT" or "MTEXT" or "POINT" or "HATCH" or "SOLID" or "WIPEOUT":
                return null;
        }
        if (n.Count < 2)
        {
            return null;
        }

        double total = 0;
        for (var i = 0; i + 1 < n.Count; i++)
        {
            total += Distance(n[i], n[i + 1]);
        }

        if (v.IsClosed)
        {
            total += Distance(n[^1], n[0]);
        }

        return total;
    }

    /// <summary>Kapalı şeklin alanı; taramada adalar düşülür (iç içe halkalar çift-tek kuralıyla).</summary>
    private static double? AreaOf(DxfEntity v)
    {
        if (v.Area is { } area)
        {
            return area;
        }

        var n = v.Points;
        if (v.Type == "SPLINE" && v.IsClosed && n.Count >= 3)
        {
            return DxfGeometry.PolygonArea(n);
        }

        if (v.Type is not ("HATCH" or "SOLID") || n.Count < 3)
        {
            return null;
        }

        var rings = v.Rings is { Count: > 0 } list ? list : [0];
        var parts = Enumerable
            .Range(0, rings.Count)
            .Select(h => n.Skip(rings[h]).Take((h + 1 < rings.Count ? rings[h + 1] : n.Count) - rings[h]).ToList())
            .Where(ring => ring.Count >= 3)
            .ToList();
        double total = 0;
        foreach (var ring in parts)
        {
            // Halkanın içinde kaldığı öteki halkaların sayısı tekse ada (boşluk), çiftse dolu bölgedir.
            var depth = parts.Count(other =>
                !ReferenceEquals(other, ring) && Inside(new DxfEntity { Points = other }, ring[0])
            );
            total += (depth % 2 == 0 ? 1 : -1) * DxfGeometry.PolygonArea(ring);
        }
        return Math.Max(total, 0);
    }
}
