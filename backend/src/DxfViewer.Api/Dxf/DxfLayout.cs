namespace DxfViewer.Api.Dxf;

/// <summary>
/// Kağıt alanı düzeni (AutoCAD'deki "Layout1", "A1 Pafta"… sekmeleri): kağıda doğrudan çizilen nesneler (antet,
/// notlar, pafta çerçevesi) ve modelin ölçekli, kırpılmış görüntüsünü gösteren görünüm pencereleri. Koordinatlar kağıt
/// birimidir (çoğunlukla mm). Boş düzenler (içeriksiz "Layout1" gibi) çizime alınmaz.
/// </summary>
public sealed class DxfLayout
{
    public string Name { get; init; } = "";

    /// <summary>Sekme sırası (LAYOUT 71); düzenler bu sırayla dizilir.</summary>
    public int TabOrder { get; init; }

    /// <summary>Kâğıdın kenarları, kağıt biriminde (yazdırma ayarlarındaki kâğıt boyutu ve kenar boşluklarından); bilinmiyorsa null.</summary>
    public (Point Min, Point Max)? Paper { get; init; }

    /// <summary>Kağıt birimi inç mi (LAYOUT 72 = 0); değilse mm.</summary>
    public bool Inches { get; init; }

    /// <summary>
    /// Kağıt alanındaki varlıklar (bloklar açılmış, çizim sırasıyla) ve kaynak nesneleri. Görünüm penceresinin
    /// dikdörtgen çerçevesi de pencerenin katmanında kapalı bir çoklu çizgi olarak buradadır. Katman, çizgi tipi ve
    /// başlık bilgileri çizimin kendisindedir.
    /// </summary>
    public DxfDrawing Content { get; init; } = new();

    /// <summary>Görünüm pencereleri, çizim sırasıyla (<see cref="DxfViewport.Order"/>).</summary>
    public List<DxfViewport> Viewports { get; } = [];

    /// <summary>Kâğıt, kağıttaki varlıklar ve görünüm pencerelerinin birleşik sınırları.</summary>
    public (Point Min, Point Max)? Bounds()
    {
        var all = new List<(Point Min, Point Max)>();
        if (Paper is { } paper)
        {
            all.Add(paper);
        }

        if (Content.Bounds() is { } content)
        {
            all.Add(content);
        }

        foreach (var v in Viewports)
        {
            all.Add(v.Box);
        }

        if (all.Count == 0)
        {
            return null;
        }

        return (
            new Point(all.Min(b => b.Min.X), all.Min(b => b.Min.Y)),
            new Point(all.Max(b => b.Max.X), all.Max(b => b.Max.Y))
        );
    }
}

/// <summary>
/// Görünüm penceresi (VIEWPORT): kağıtta <paramref name="Center"/> merkezli <paramref name="Width"/> ×
/// <paramref name="Height"/> dikdörtgen. İçinde modelin <paramref name="ViewCenter"/> çevresi <paramref name="Scale"/>
/// ölçeğinde (kağıt birimi / model birimi; 1:50 ölçekli mm kağıdında metre çizim için 20) ve
/// <paramref name="Twist"/> açısıyla (derece, saat yönünün tersine) döndürülmüş görünür. <paramref name="Clip"/>
/// doluysa pencere bu çokgene kırpılır (dikdörtgen olmayan pencere). <paramref name="FrozenLayers"/> yalnızca bu
/// pencerede dondurulmuş katmanlardır. <paramref name="Order"/>: pencerenin içeriği <see cref="DxfLayout.Content"/>
/// varlıklarından bu sıradakinden önce çizilir (öncekiler altında, sonrakiler üstünde kalır).
/// </summary>
public sealed record DxfViewport(
    Point Center,
    double Width,
    double Height,
    Point ViewCenter,
    double Scale,
    double Twist,
    IReadOnlyList<string> FrozenLayers,
    IReadOnlyList<Point>? Clip,
    int Order
)
{
    /// <summary>Model noktasını kağıda taşır.</summary>
    public DxfTransform ModelToPaper
    {
        get
        {
            var radians = Twist * Math.PI / 180;
            var (c, s) = (Math.Cos(radians) * Scale, Math.Sin(radians) * Scale);
            return new DxfTransform(
                c,
                s,
                -s,
                c,
                Center.X - (c * ViewCenter.X - s * ViewCenter.Y),
                Center.Y - (s * ViewCenter.X + c * ViewCenter.Y)
            );
        }
    }

    /// <summary>Kağıttaki noktanın modeldeki karşılığı.</summary>
    public Point ToModel(Point paper)
    {
        var radians = -Twist * Math.PI / 180;
        var (c, s) = (Math.Cos(radians) / Scale, Math.Sin(radians) / Scale);
        var (dx, dy) = (paper.X - Center.X, paper.Y - Center.Y);
        return new Point(ViewCenter.X + c * dx - s * dy, ViewCenter.Y + s * dx + c * dy);
    }

    /// <summary>Pencerenin kağıttaki sınır kutusu (kırpma çokgeni varsa onunki).</summary>
    public (Point Min, Point Max) Box =>
        Clip is { Count: > 0 } clip
            ? (new Point(clip.Min(n => n.X), clip.Min(n => n.Y)), new Point(clip.Max(n => n.X), clip.Max(n => n.Y)))
            : (
                new Point(Center.X - Width / 2, Center.Y - Height / 2),
                new Point(Center.X + Width / 2, Center.Y + Height / 2)
            );

    /// <summary>Kağıttaki nokta pencerenin içinde mi (kırpma çokgeninde çift-tek kuralıyla).</summary>
    public bool Contains(Point paper)
    {
        if (Clip is not { Count: >= 3 } n)
        {
            return Math.Abs(paper.X - Center.X) <= Width / 2 && Math.Abs(paper.Y - Center.Y) <= Height / 2;
        }

        var inside = false;
        for (int i = 0, j = n.Count - 1; i < n.Count; j = i++)
        {
            if (
                (n[i].Y > paper.Y) != (n[j].Y > paper.Y)
                && paper.X < (n[j].X - n[i].X) * (paper.Y - n[i].Y) / (n[j].Y - n[i].Y) + n[i].X
            )
            {
                inside = !inside;
            }
        }

        return inside;
    }
}
