using System.Globalization;
using System.Text;

namespace DxfViewer.Api.Dxf;

public readonly record struct Point(double X, double Y);

/// <summary>
/// Renk değerleri (<see cref="DxfLayer.Color"/>, <see cref="DxfEntity.Color"/>, <see cref="DxfTextSpan.Color"/>):
/// 1–255 ACI dizini, 0 bloğa göre, 256 katmana göre; <see cref="TrueColor"/> bayrağını taşıyanlar gerçek renktir
/// (alt 24 bit 0xRRGGBB, DXF 420). Gerçek renk de aynı alanda tutulduğu için bloklarda "bloğa göre" ve "katmana göre"
/// renk kalıtımı ACI'deki gibi işler.
/// </summary>
public static class DxfColor
{
    public const int TrueColor = 0x1000000;

    /// <summary>
    /// Sabit renk bayrağı (gerçek renkle birlikte): görüntüleyici bu rengi zemine göre ters çevirmez. OLE nesnelerinin
    /// önizleme resminde kullanılır: AutoCAD resmi beyaz zeminiyle, koyu temada da olduğu gibi gösterir.
    /// </summary>
    public const int Fixed = 0x2000000;

    /// <summary>0xRRGGBB gerçek rengin renk değeri.</summary>
    public static int FromRgb(int rgb) => TrueColor | (rgb & 0xFFFFFF);

    /// <summary>0xRRGGBB rengin sabit (zemine göre değişmeyen) renk değeri.</summary>
    public static int FixedRgb(int rgb) => TrueColor | Fixed | (rgb & 0xFFFFFF);

    public static bool IsTrueColor(int? color) => color >= TrueColor;
}

public sealed class DxfLayer
{
    public string Name { get; init; } = "";

    /// <summary>ACI dizini ya da gerçek renk (<see cref="DxfColor"/>).</summary>
    public int Color { get; init; } = 7;
    public bool IsOff { get; init; }
    public bool IsFrozen { get; init; }

    /// <summary>Katmanın çizgi tipi adı ("HIDDEN", "Continuous"…); boşsa düz.</summary>
    public string? Linetype { get; init; }

    /// <summary>Katmanın çizgi kalınlığı, mm'nin yüzde biri (0, 5, 9 … 211); boşsa varsayılan (<see cref="DxfDrawing.LineweightDefault"/>).</summary>
    public int? Lineweight { get; init; }

    /// <summary>
    /// Katmanın opaklığı, 0 (tam saydam) – 255 (opak): AutoCAD'deki %t saydamlık (1 - t/100) × 255'tir. Boşsa opak.
    /// </summary>
    public int? Alpha { get; init; }
}

public sealed record DxfEntity
{
    public string Type { get; init; } = "";
    public string Layer { get; init; } = "0";

    /// <summary>ACI dizini, 0 bloğa göre ya da gerçek renk (<see cref="DxfColor"/>); boşsa katmanın rengi.</summary>
    public int? Color { get; init; }
    public IReadOnlyList<Point> Points { get; init; } = [];
    public bool IsClosed { get; init; }
    public double? Radius { get; init; }
    public double? StartAngle { get; init; }
    public double? EndAngle { get; init; }
    public string? Text { get; init; }
    public double? Height { get; init; }

    /// <summary>Yazının dönüş açısı (derece, saat yönünün tersine).</summary>
    public double? Angle { get; init; }

    /// <summary>
    /// MTEXT bağlantı noktası: konum yazının neresidir. 1 sol üst, 2 orta üst, 3 sağ üst, 4–6 ortada, 7–9 altta
    /// (sol, orta, sağ). Boşsa (TEXT) konum taban çizgisinin sol ucudur.
    /// </summary>
    public int? Attachment { get; init; }

    /// <summary>MTEXT satır kaydırma genişliği: daha uzun satırlar sözcük sınırından alta iner. Boşsa kaydırılmaz.</summary>
    public double? Width { get; init; }

    /// <summary>
    /// Yazının genişlik çarpanı: harfler yazı yönünde bu oranda daralır ya da genişler (0,8 → %80). Boşsa 1.
    /// TEXT/ATTRIB'de kaydın kendisinde (41), MTEXT'te yazı stilinde ya da yazının başındaki \W kodundadır.
    /// </summary>
    public double? WidthFactor { get; init; }

    /// <summary>
    /// Yazı tipi ailesi (ör. "Arial", "Times New Roman"): yazı stilinden ya da MTEXT'in başındaki \f kodundan.
    /// AutoCAD'in SHX çizgi yazı tiplerinde dosya adıdır ("romans.shx"); bilinmeyen dosyalarda boştur (görüntüleyicinin
    /// varsayılanı).
    /// </summary>
    public string? Font { get; init; }

    public bool Bold { get; init; }
    public bool Italic { get; init; }

    /// <summary>
    /// Ters yazı: harfler yazının kendi X ekseninde aynalanır (sağdan sola, ayna görüntüsü) ve yazı konumun öbür yanına
    /// uzanır. TEXT/ATTRIB'in "ters" bayrağıdır (71 &amp; 2). "Baş aşağı" bayrağı (71 &amp; 4) 180° döndürülmüş ters yazıyla
    /// aynı görünür, öyle kaydedilir. Aynalanmış blok (negatif ölçek) içindeki yazılarda da çevrilir.
    /// </summary>
    public bool Backward { get; init; }

    /// <summary>
    /// MTEXT paragraf hizaları, paragraf başına bir harf: 'l' sola, 'c' ortaya, 'r' sağa. Satırlar yazı bloğunun
    /// sütununda (tanımlı genişlik varsa o, yoksa en geniş satır) hizalanır. Boşsa her paragraf bağlantı noktasının
    /// sütununa göre hizalanır (sol, orta, sağ).
    /// </summary>
    public string? Alignment { get; init; }

    /// <summary>
    /// MTEXT paragraf girintileri ve sekme durakları, paragraf başına (<see cref="Text"/> satırlarıyla aynı sırada).
    /// Boşsa girinti yoktur ve yazıda sekme karakteri yoktur.
    /// </summary>
    public IReadOnlyList<DxfParagraph>? Paragraphs { get; init; }

    /// <summary>
    /// Yazının bölüm biçimleri, <see cref="Text"/> içindeki sırayla: yazının ortasındaki biçim kodları (MTEXT'te \H, \W,
    /// \f, \C, \L…, TEXT'te %%u/%%o) bölümlere farklı yükseklik, yazı tipi, renk ya da çizgi verir. Boşsa yazının
    /// tamamı varlığın kendi biçimindedir (<see cref="Height"/>, <see cref="WidthFactor"/>, <see cref="Font"/>…).
    /// </summary>
    public IReadOnlyList<DxfTextSpan>? Spans { get; init; }

    /// <summary>
    /// Çizgi tipi adı (<see cref="DxfDrawing.Linetypes"/>): boşsa katmanınki (ByLayer). Blok içinde "bloğa göre"
    /// (ByBlock) olanlar blok referansınınkini alır. "Continuous" ve deseni olmayan adlar düz çizilir.
    /// </summary>
    public string? Linetype { get; init; }

    /// <summary>
    /// Çizgi tipi ölçeği: nesnenin kendi ölçeği (48) × blok ölçeği; boşsa 1. Çizimin genel ölçeği
    /// (<see cref="DxfDrawing.LinetypeScale"/>) ayrıca uygulanır. Yalnızca kesikli çizilen nesnelerde tutulur.
    /// </summary>
    public double? LinetypeScale { get; init; }

    /// <summary>
    /// Çizgi kalınlığı, mm'nin yüzde biri (DXF 370): boşsa katmanınki (ByLayer), -3 varsayılan
    /// (<see cref="DxfDrawing.LineweightDefault"/>). Blok içinde "bloğa göre" (-2) olanlar blok referansınınkini alır;
    /// model alanında kalan -2 de varsayılan sayılır. Yalnızca çizgi olarak çizilen nesnelerde tutulur.
    /// </summary>
    public int? Lineweight { get; init; }

    /// <summary>
    /// Opaklık (DXF 440), 0 (tam saydam) – 255 (opak): boşsa katmanınki (ByLayer). Blok içinde "bloğa göre" (-2)
    /// olanlar blok referansınınkini alır; model alanında kalan -2 opak sayılır. Örtüler (WIPEOUT) her zaman opaktır.
    /// </summary>
    public int? Alpha { get; init; }

    /// <summary>
    /// Çoklu çizgi genişliği, çizim birimi (dolu bant olarak çizilir, ekranla değil çizimle ölçeklenir). Tek değer bütün
    /// kenarların sabit genişliğidir; değilse <see cref="Points"/> kenarı başına başlangıç ve bitiş genişliği (2 × kenar
    /// sayısı; kapalı çizgide son noktadan ilkine giden kenar dahil). Boşsa çizgi incedir.
    /// </summary>
    public IReadOnlyList<double>? Widths { get; init; }

    /// <summary>HATCH: her sınır halkasının <see cref="Points"/> içinde başladığı sıra.</summary>
    public IReadOnlyList<int>? Rings { get; init; }

    /// <summary>
    /// HATCH desen çizgileri (desenli taramalarda): görüntüleyici çizgileri sınır halkalarına kırparak çizer; boşsa ya
    /// da desen ekranda çok sıksa alan yarı saydam doldurulur.
    /// </summary>
    public IReadOnlyList<DxfHatchLine>? PatternLines { get; init; }

    /// <summary>HATCH/SOLID dolgu deseni; "SOLID" tam dolgudur.</summary>
    public string? Pattern { get; init; }

    /// <summary>HATCH degrade dolgusu (desen "SOLID"); boşsa dolgu tek renklidir.</summary>
    public DxfGradient? Gradient { get; init; }

    /// <summary>Kapalı çoklu çizgi veya elips ise çokgen alanı (shoelace), çember ise πr².</summary>
    public double? Area =>
        Type switch
        {
            "CIRCLE" when Radius is { } r => Math.PI * r * r,
            "LWPOLYLINE" or "POLYLINE" or "ELLIPSE" when IsClosed && Points.Count >= 3 => DxfGeometry.PolygonArea(
                Points
            ),
            _ => null,
        };
}

/// <summary>
/// MTEXT paragraf biçimi; uzunluklar çizim birimidir ve yazı ekseninde sütunun sol kenarından ölçülür.
/// <paramref name="Indent"/> ilk satırın sol girintiye göre kayması (eksiyse asılı girinti: ilk satır solda başlar,
/// sonrakiler girintide), <paramref name="Left"/> ve <paramref name="Right"/> sol ve sağ girinti,
/// <paramref name="Tabs"/> sekme durakları (artan), <paramref name="TabSize"/> durakların ardından varsayılan aralık.
/// </summary>
public sealed record DxfParagraph(double Indent, double Left, double Right, IReadOnlyList<double> Tabs, double TabSize)
{
    /// <summary>Girintisi ve kendi sekme durağı yok.</summary>
    public bool IsPlain => Indent == 0 && Left == 0 && Right == 0 && Tabs.Count == 0;

    /// <summary>Blok ölçeği: uzunluklar yazı yönündeki ölçekle büyür.</summary>
    public DxfParagraph Scale(double k) =>
        new(Indent * k, Left * k, Right * k, Tabs.Count == 0 ? Tabs : Tabs.Select(t => t * k).ToArray(), TabSize * k);
}

/// <summary>
/// Yazının bir bölümünün biçimi: <c>Start</c> konumundaki karakterden sonraki bölümün başına (sonuncusunda
/// yazının sonuna) kadar. Değerler mutlaktır: göreli kodlar ("\H0.8x;") çözülmüştür. Satır sonları da bir bölüme
/// aittir; boş satırın yüksekliği onun bölümünden gelir.
/// </summary>
/// <summary>
/// Tarama deseninin bir çizgi ailesi (DXF 53 açı, 43/44 başlangıç noktası, 45/46 kaydırma, 49 kesikler; desen ölçeği
/// ve açısı uygulanmış, çizim biriminde): başlangıç noktasından açı yönünde giden çizgi, kaydırma vektörü adımlarıyla
/// iki yana tekrarlanır. Kesikler sırayla: artı çizgi, eksi boşluk, 0 nokta; boşsa çizgiler kesintisizdir ve kesik
/// düzeni her çizginin kendi başlangıç noktasından başlar.
/// </summary>
public sealed record DxfHatchLine(double Angle, Point Base, Point Offset, IReadOnlyList<double> Dashes);

/// <summary>
/// Degrade dolgu (HATCH 450 = 1): <paramref name="Name"/> AutoCAD'deki dokuz degradeden biri (LINEAR, CYLINDER,
/// INVCYLINDER, SPHERICAL, INVSPHERICAL, HEMISPHERICAL, INVHEMISPHERICAL, CURVED, INVCURVED); renkler ACI dizini ya da
/// gerçek renk (<see cref="DxfColor"/>). Tek renkli degradede ikinci renk dosyada hesaplanmış durur; yoksa boştur ve
/// <paramref name="Tint"/> (0 koyu – 1 açık) ilk renkten üretilir. <paramref name="Angle"/> degradenin yönü (derece),
/// <paramref name="Shift"/> ortalanmamışlık (0 ortalı, 1 sola ve yukarı kaymış). <paramref name="Mirrored"/>: aynalı
/// blokta degradenin "yukarı" yönü de aynalanmıştır (yön açının 90° saat yönünde dönüğüdür).
/// </summary>
public sealed record DxfGradient(
    string Name,
    int Color1,
    int? Color2,
    double Angle,
    double Shift,
    double Tint,
    bool Mirrored = false
);

/// <summary>
/// Karmaşık çizgi tipindeki şekil ya da yazı. Desenin <paramref name="Element"/> sıradaki öğesinin bittiği noktaya
/// yerleşir; <paramref name="X"/> çizgi boyunca ileri, <paramref name="Y"/> çizginin soluna kaydırır (desen birimi,
/// çizgi tipi ölçekleriyle büyür). <paramref name="Rotation"/> derecedir: çizginin yönüne göre, <paramref name="Absolute"/>
/// ise X eksenine göre. Şekil, SHX şekil dosyasındaki (<paramref name="File"/>, ör. "ltypeshp.shx") numaralı şekildir
/// (<paramref name="Shape"/>), <paramref name="Scale"/> katı büyüklükte. Yazı (<paramref name="Text"/>) stilinin yazı
/// tipi ve genişlik çarpanıyla, <paramref name="Height"/> yüksekliğinde, sol alt köşesi yerleşim noktasında yazılır.
/// </summary>
public sealed record DxfLinetypeShape(
    int Element,
    double X,
    double Y,
    double Rotation,
    bool Absolute,
    double Scale,
    int? Shape = null,
    string? File = null,
    string? Text = null,
    double Height = 0,
    double WidthFactor = 1,
    string? Font = null
);

public sealed record DxfTextSpan
{
    /// <summary>Bölümün <see cref="DxfEntity.Text"/> içindeki ilk karakteri.</summary>
    public int Start { get; init; }

    /// <summary>Yazı (büyük harf) yüksekliği, çizim birimi.</summary>
    public double Height { get; init; }

    public double WidthFactor { get; init; } = 1;

    /// <summary>Yazı tipi ailesi ya da SHX dosya adı ("romans.shx"); boşsa görüntüleyicinin varsayılanı.</summary>
    public string? Font { get; init; }

    public bool Bold { get; init; }
    public bool Italic { get; init; }

    /// <summary>ACI rengi (1–255), 256 (katmanın rengi) ya da gerçek renk (<see cref="DxfColor"/>); boşsa yazının kendi rengi.</summary>
    public int? Color { get; init; }

    public bool Underline { get; init; }
    public bool Overline { get; init; }
    public bool Strike { get; init; }

    /// <summary>Eğiklik açısı (derece; artıysa harfler sağa yatar).</summary>
    public double Oblique { get; init; }

    /// <summary>Harf aralığı çarpanı (1 olağan, 0,75–4).</summary>
    public double Tracking { get; init; } = 1;

    /// <summary>Satırdaki dikey hiza (\A): 0 taban çizgisi, 1 orta, 2 üst. Satırda daha büyük harfler varsa görünür.</summary>
    public int VerticalAlign { get; init; }

    /// <summary>
    /// Yığılmış yazı (\S): '/' yatay çizgili kesir, '#' eğik çizgili kesir, '^' çizgisiz (tolerans, üst ya da alt
    /// simge). Böyle bir bölüm yalnızca yığını kapsar: üst kısım, iki kısım da doluysa bir ayraç ('/' ya da bölünmez
    /// boşluk) ve alt kısım.
    /// </summary>
    public char? Stack { get; init; }

    /// <summary>Yığının üst kısmının uzunluğu.</summary>
    public int Split { get; init; }
}

/// <summary>
/// Model alanındaki bir nesne (çizgi, blok referansı, ölçü, yazı…): AutoCAD tanıtıcısı (handle, kod 5; dosyada yoksa
/// 0), DXF türü, <see cref="DxfDrawing.Entities"/> içinde ürettiği varlıkların aralığı ve kaydın içerik özeti.
/// Sürüm karşılaştırmasında nesneler tanıtıcıyla eşleştirilir. Desteklenmeyen türler varlık üretmez (Count = 0),
/// ama içerik özeti sayesinde değişiklikleri yine sayılır. <paramref name="BlockName"/> blok referansının (INSERT)
/// bloğudur; ölçülerin adsız blokları (*D…) tutulmaz.
/// </summary>
public readonly record struct DxfObject(
    ulong Handle,
    string Type,
    int Start,
    int Count,
    ulong ContentHash,
    string? BlockName = null
);

/// <summary>Süreçten bağımsız 64 bit özet (disk önbelleğine yazıldığı için <see cref="HashCode"/> kullanılmaz).</summary>
public static class DxfHash
{
    public const ulong Seed = 14695981039346656037;

    public static ulong Add(ulong h, ulong value)
    {
        h ^= value;
        h *= 0x9E3779B97F4A7C15;
        return h ^ (h >> 29);
    }

    /// <summary>Sayılar 6 ondalığa yuvarlanır: yeniden kaydetmede oluşan son hane farkları değişiklik sayılmaz.</summary>
    public static ulong Add(ulong h, double value)
    {
        var rounded = Math.Round(value, 6);
        return Add(h, (ulong)BitConverter.DoubleToInt64Bits(rounded == 0 ? 0 : rounded));
    }

    public static ulong Add(ulong h, string? value)
    {
        if (value is null)
        {
            return Add(h, ulong.MaxValue);
        }

        foreach (var c in value)
        {
            h = (h ^ c) * 0x100000001B3;
        }

        return Add(h, (ulong)value.Length);
    }
}

public sealed class DxfDrawing
{
    public string? Version { get; set; }
    public Dictionary<string, List<(int Code, string Value)>> Header { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<DxfLayer> Layers { get; } = [];
    public List<DxfEntity> Entities { get; } = [];

    /// <summary>Model alanındaki nesneler, dosyadaki sırayla (sürüm karşılaştırması için).</summary>
    public List<DxfObject> Objects { get; } = [];

    /// <summary>İçeriği olan kağıt alanı düzenleri, sekme sırasıyla. Kağıttaki nesneler <see cref="Entities"/>'te değildir.</summary>
    public List<DxfLayout> Layouts { get; } = [];
    public int UnsupportedEntityCount { get; set; }

    /// <summary>Açılan blok referansı (INSERT, DIMENSION, ACAD_TABLE) sayısı; iç içe olanlar ve dizi hücreleri dahil.</summary>
    public int BlockReferenceCount { get; set; }

    /// <summary>$INSUNITS: 0 birimsiz, 4 mm, 5 cm, 6 m.</summary>
    public int? Unit => HeaderInt("$INSUNITS");

    /// <summary>
    /// Kesikli çizgi tiplerinin desenleri (ada göre, büyük/küçük harf ayrımsız), çizim birimi: artı çizgi, eksi boşluk,
    /// 0 nokta (DXF 49 değerleri, sırasıyla). Düz çizgi tipleri (boşluğu ve şekli olmayan) burada yoktur.
    /// </summary>
    public Dictionary<string, double[]> Linetypes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Karmaşık çizgi tiplerinin şekilleri ve yazıları (ada göre; desenleri <see cref="Linetypes"/>'tadır). Desenin
    /// boşluklarına yerleşirler.
    /// </summary>
    public Dictionary<string, DxfLinetypeShape[]> LinetypeShapes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Çizimin genel çizgi tipi ölçeği ($LTSCALE); yoksa 1.</summary>
    public double LinetypeScale =>
        Header.TryGetValue("$LTSCALE", out var d)
        && d.Count > 0
        && double.TryParse(d[0].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
        && v > 0
            ? v
            : 1;

    /// <summary>Varsayılan çizgi kalınlığı ($LWDEFAULT, mm'nin yüzde biri); yoksa 25 (0,25 mm).</summary>
    public int LineweightDefault => HeaderInt("$LWDEFAULT") is int w and >= 0 ? w : 25;

    /// <summary>Çizgi kalınlıkları ekranda gösterilir mi ($LWDISPLAY); yoksa hayır (AutoCAD'in varsayılanı).</summary>
    public bool LineweightDisplay => HeaderInt("$LWDISPLAY") == 1;

    public int? HeaderInt(string name) =>
        Header.TryGetValue(name, out var d)
        && d.Count > 0
        && int.TryParse(d[0].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
            ? v
            : null;

    /// <summary>Tüm varlıklardan hesaplanan sınırlar; çember ve yaylarda yalnızca çizilen kısım.</summary>
    public (Point Min, Point Max)? Bounds()
    {
        double minX = double.MaxValue,
            minY = double.MaxValue,
            maxX = double.MinValue,
            maxY = double.MinValue;
        var found = false;
        void Include(Point n)
        {
            minX = Math.Min(minX, n.X);
            minY = Math.Min(minY, n.Y);
            maxX = Math.Max(maxX, n.X);
            maxY = Math.Max(maxY, n.Y);
        }
        foreach (var v in Entities)
        {
            if (v.Points.Count == 0)
            {
                continue;
            }

            found = true;
            if (v.Radius is { } r)
            {
                var (min, max) = DxfGeometry.CircularExtent(v.Points[0], r, v.StartAngle, v.EndAngle);
                Include(min);
                Include(max);
            }
            else
            {
                foreach (var n in v.Points)
                {
                    Include(n);
                }
            }
        }
        return found ? (new Point(minX, minY), new Point(maxX, maxY)) : null;
    }

    /// <summary>Tanımlı katmanlar ile varlıklarda (düzenlerin kağıttaki varlıkları dahil) kullanılan katmanların birleşimi.</summary>
    public IReadOnlySet<string> AllLayerNames()
    {
        var names = new HashSet<string>(Layers.Select(k => k.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var v in Entities)
        {
            names.Add(v.Layer);
        }

        foreach (var layout in Layouts)
        {
            foreach (var v in layout.Content.Entities)
            {
                names.Add(v.Layer);
            }
        }

        return names;
    }
}

public sealed class DxfException(string message) : Exception(message);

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

/// <summary>
/// ASCII DXF ayrıştırıcısı. HEADER değişkenleri, LAYER ve BLOCK_RECORD tabloları, BLOCKS ve ENTITIES bölümlerini okur:
/// LINE, LWPOLYLINE/POLYLINE (bulge yaylarıyla), CIRCLE, ARC, ELLIPSE, SPLINE, TEXT, MTEXT, ATTRIB, POINT, SOLID, HATCH,
/// WIPEOUT (örtü çokgeni) ve MULTILEADER (yazı, öncü çizgileri ve ok başlarına açılır).
/// Blok referansları (INSERT, DIMENSION, ACAD_TABLE) iç içe bloklar dahil dünya koordinatlarına açılır; 0 katmanındaki ve
/// BYBLOCK renkli varlıklar referansın katmanını ve rengini alır. Varlıklar AutoCAD'in çizim sırasıyla dizilir
/// (OBJECTS bölümündeki SORTENTSTABLE): örtüler yalnızca kendilerinden önce çizilenleri gizler. Kağıt alanı
/// (etkin düzeninki ENTITIES'te 67 bayrağıyla, ötekiler *Paper_Space… bloklarında) model alanından ayrılır ve
/// OBJECTS'teki LAYOUT nesneleriyle düzenlere (<see cref="DxfLayout"/>) bağlanır. Dosya akış olarak okunur.
/// </summary>
public static class DxfParser
{
    /// <summary>Blok açılımı dahil en fazla varlık; iç içe dizi bloklarıyla belleğin tükenmesini önler.</summary>
    public const int MaxEntities = 12_000_000;

    public static bool IsDxfFile(string fileName) => fileName.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Yükleme anındaki hızlı yapı denetimi: yalnızca dosyanın başı ve sonu okunur (tam ayrıştırma arka planda
    /// yapılır). İkili DXF'i, DXF olmayan içeriği ve yarıda kesilmiş dosyayı (son kayıt "0 / EOF" değil) yakalar.
    /// Sorun yoksa null, varsa kullanıcıya gösterilecek reddetme nedeni döner.
    /// </summary>
    public static string? CheckStructure(Stream stream)
    {
        const string NotDxf = "Dosya geçerli bir DXF değil: DXF dosyası bir SECTION kaydıyla başlamalıdır.";
        var head = new byte[4096];
        var loaded = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        if (loaded >= 18 && Encoding.ASCII.GetString(head, 0, 18) == "AutoCAD Binary DXF")
        {
            return "İkili (binary) DXF desteklenmiyor; dosyayı CAD programında ASCII DXF olarak kaydedin.";
        }

        var bom = loaded >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF;
        var lines = Encoding.Latin1.GetString(head, bom ? 3 : 0, loaded - (bom ? 3 : 0)).Split('\n');
        // İlk kayıt (999 yorumlarından sonra) "0 / SECTION" olmalıdır; son satır yarım okunmuş olabileceği için atlanır.
        for (var i = 0; i + 2 < lines.Length; i += 2)
        {
            var code = lines[i].Trim();
            if (code == "999")
            {
                continue;
            }

            if (code != "0" || !lines[i + 1].Trim().Equals("SECTION", StringComparison.OrdinalIgnoreCase))
            {
                return NotDxf;
            }

            break;
        }
        if (loaded == 0 || lines.All(string.IsNullOrWhiteSpace))
        {
            return "Boş dosya yüklenemez.";
        }

        if (!stream.CanSeek)
        {
            return null;
        }

        var tailLength = (int)Math.Min(stream.Length, 1024);
        var tail = new byte[tailLength];
        stream.Seek(-tailLength, SeekOrigin.End);
        stream.ReadAtLeast(tail, tailLength, throwOnEndOfStream: false);
        // Sondaki boşluk, NUL ve eski DOS dosya sonu (Ctrl+Z) karakterleri yok sayılır.
        var last = Encoding.Latin1.GetString(tail).TrimEnd(' ', '\t', '\r', '\n', '\0', '\x1a').Split('\n');
        if (
            last.Length >= 2
            && last[^1].Trim().Equals("EOF", StringComparison.OrdinalIgnoreCase)
            && last[^2].Trim() == "0"
        )
        {
            return null;
        }

        return "Dosya eksik ya da yarıda kesilmiş: DXF dosya sonu (EOF) bulunamadı. Dosya kopyalama veya aktarım sırasında "
            + "kesilmiş olabilir; çizimi CAD programında yeniden kaydedip tekrar yükleyin.";
    }

    /// <summary>DXF sürüm kodları ($ACADVER) ve karşılık gelen AutoCAD sürümleri.</summary>
    public static readonly IReadOnlyDictionary<string, string> KnownVersions = new Dictionary<string, string>(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["AC1009"] = "AutoCAD R12",
        ["AC1012"] = "AutoCAD R13",
        ["AC1014"] = "AutoCAD R14",
        ["AC1015"] = "AutoCAD 2000",
        ["AC1018"] = "AutoCAD 2004",
        ["AC1021"] = "AutoCAD 2007",
        ["AC1024"] = "AutoCAD 2010",
        ["AC1027"] = "AutoCAD 2013",
        ["AC1032"] = "AutoCAD 2018",
    };

    /// <summary>Sürüm kodunun okunur adı, ör. "AC1032 (AutoCAD 2018)".</summary>
    public static string VersionName(string code) =>
        KnownVersions.TryGetValue(code, out var name) ? $"{code} ({name})" : code;

    /// <summary>
    /// HEADER bölümündeki DXF sürümü ($ACADVER, ör. "AC1032"); yalnızca dosyanın başı okunur. Sürümü yazılmamış DXF
    /// (HEADER bölümü olmayan ya da $ACADVER içermeyen), CAD programlarının da varsaydığı gibi R12 ("AC1009") sayılır.
    /// Dosya okunamazsa null.
    /// </summary>
    public static string? ReadVersion(Stream stream)
    {
        try
        {
            using var reader = new PairReader(stream);
            while (reader.Advance())
            {
                if (reader.Code == 9 && reader.Value == "$ACADVER")
                {
                    return reader.Advance() && reader.Code == 1 && reader.Value.Length > 0
                        ? reader.Value.ToUpperInvariant()
                        : null;
                }
                // HEADER ilk bölümdür; bittiyse ya da başka bir bölüme gelindiyse sürüm yazılmamıştır.
                if (
                    reader.AtSectionEnd
                    || reader.Code == 2 && reader.Value is "CLASSES" or "TABLES" or "BLOCKS" or "ENTITIES" or "OBJECTS"
                )
                {
                    return "AC1009";
                }
            }
        }
        catch (DxfException) { }
        return null;
    }

    private const int MaxBlockDepth = 32;

    public static DxfDrawing Parse(Stream stream)
    {
        using var reader = new PairReader(stream);
        if (!reader.Advance())
        {
            throw new DxfException("DXF dosyası boş.");
        }

        var d = new ParserState();
        while (!reader.AtEnd)
        {
            if (reader.Code == 0 && reader.Value == "EOF")
            {
                break;
            }

            if (reader.Code != 0 || reader.Value != "SECTION")
            {
                reader.Advance();
                continue;
            }
            if (!reader.Advance() || reader.Code != 2)
            {
                continue;
            }

            var section = reader.Value.ToUpperInvariant();
            reader.Advance();
            switch (section)
            {
                case "HEADER":
                    ReadHeader(reader, d.Drawing);
                    d.DetermineEncoding();
                    break;
                case "TABLES":
                    ReadLayers(reader, d);
                    break;
                case "BLOCKS":
                    ReadBlocks(reader, d);
                    break;
                case "ENTITIES":
                    ReadEntities(reader, d);
                    break;
                case "OBJECTS":
                    ReadObjects(reader, d);
                    break;
                case "ACDSDATA":
                    ReadModelerData(reader, d);
                    break;
                default:
                    SkipToSectionEnd(reader);
                    break;
            }
            if (reader.AtEnd)
            {
                throw new DxfException($"{section} bölümü kapatılmamış (ENDSEC yok).");
            }

            reader.Advance();
        }

        d.Build();
        var drawing = d.Drawing;
        if (drawing.Header.TryGetValue("$ACADVER", out var version) && version.Count > 0)
        {
            drawing.Version = version[0].Value;
        }

        return drawing;
    }

    /// <summary>Grup kodu/değer çiftlerini sırayla okur; geçerli çift <see cref="Code"/> ve <see cref="Value"/>'dedir.</summary>
    private sealed class PairReader : IDisposable
    {
        private readonly StreamReader _reader;
        private long _lineNo;

        public void Dispose() => _reader.Dispose();

        public PairReader(Stream stream)
        {
            var start = new byte[22];
            var loaded = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            if (loaded >= 18 && Encoding.ASCII.GetString(start, 0, 18) == "AutoCAD Binary DXF")
            {
                throw new DxfException("İkili (binary) DXF desteklenmiyor; dosyayı ASCII DXF olarak kaydedin.");
            }

            var bom = loaded >= 3 && start[0] == 0xEF && start[1] == 0xBB && start[2] == 0xBF;
            stream.Seek(bom ? 3 : 0, SeekOrigin.Begin);
            // Satırlar bayt bayt (Latin-1) okunur: kod sayfası ancak HEADER okununca bilinir. Sayılar ve grup kodları
            // ASCII'dir; metinler ve katman adları sonradan Durum.Coz ile çözülür.
            _reader = new StreamReader(
                stream,
                Encoding.Latin1,
                detectEncodingFromByteOrderMarks: false,
                bufferSize: 1 << 16,
                leaveOpen: true
            );
        }

        public int Code { get; private set; }
        public string Value { get; private set; } = "";

        /// <summary>Değer satırının kırpılmamış hâli: baştaki ve sondaki boşluklar anlamlı olabilir (parçalara bölünmüş SAT metni).</summary>
        public string RawValue { get; private set; } = "";

        public bool AtEnd { get; private set; }

        public bool Advance()
        {
            if (AtEnd)
            {
                return false;
            }

            var codeLine = _reader.ReadLine();
            if (codeLine is null)
            {
                AtEnd = true;
                return false;
            }
            _lineNo++;
            var valueLine = _reader.ReadLine();
            _lineNo++;
            if (valueLine is null)
            {
                if (string.IsNullOrWhiteSpace(codeLine))
                {
                    AtEnd = true;
                    return false;
                }
                throw new DxfException($"Satır {_lineNo - 1}: grup kodunun değeri eksik.");
            }
            if (
                !int.TryParse(
                    codeLine.AsSpan().Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var code
                )
            )
            {
                throw new DxfException(
                    $"Satır {_lineNo - 1}: geçersiz grup kodu '{codeLine.Trim()}'. Dosya geçerli bir ASCII DXF değil."
                );
            }

            Code = code;
            RawValue = valueLine;
            Value = valueLine.Trim();
            return true;
        }

        public bool AtSectionEnd => Code == 0 && Value == "ENDSEC";

        /// <summary>Geçerli kayıttan (kod 0) sonraki alanları bir sonraki kod 0'a kadar <paramref name="fields"/>'a okur.</summary>
        public void ReadFields(List<(int Code, string Value)> fields)
        {
            fields.Clear();
            while (Advance() && Code != 0)
            {
                fields.Add((Code, Value));
            }
        }

        /// <summary>
        /// <see cref="ReadFields(List{ValueTuple{int, string}})"/> gibi; ayrıca metin alanlarının (1, 3) kırpılmamış değerlerini
        /// <paramref name="rawText"/>'e yazar (2013 öncesi bölge ve katıların SAT metni parça sınırındaki boşluğu korumalı).
        /// </summary>
        public void ReadFields(List<(int Code, string Value)> fields, List<(int Code, string Value)> rawText)
        {
            fields.Clear();
            rawText.Clear();
            while (Advance() && Code != 0)
            {
                fields.Add((Code, Value));
                if (Code is 1 or 3)
                {
                    rawText.Add((Code, RawValue));
                }
            }
        }
    }

    private sealed class Block
    {
        public Point BasePoint { get; init; }

        /// <summary>
        /// Bloğun varlıkları (<see cref="DxfEntity"/>) ve iç içe blok referansları (<see cref="BlockReference"/>):
        /// okunurken dosyadaki, <see cref="Sort"/>'tan sonra çizim sırasıyla.
        /// </summary>
        public List<object> Items { get; } = [];

        /// <summary><see cref="Items"/> ile aynı sırada çizim sırası kimlikleri (bkz. <see cref="SortIdentity"/>).</summary>
        public List<ulong> Keys { get; } = [];

        public int Unsupported { get; set; }

        public void Add(object item, ulong key)
        {
            Items.Add(item);
            Keys.Add(key);
        }

        /// <summary>Katı modelleyici nesnelerini (<see cref="ModelerRef"/>) kenarlarına açar; verisi olmayanlar desteklenmeyen sayılır.</summary>
        public void ResolveModelers(Func<ModelerRef, IReadOnlyList<DxfEntity>?> edges)
        {
            if (!Items.Exists(item => item is ModelerRef))
            {
                return;
            }

            var (items, keys) = (Items.ToArray(), Keys.ToArray());
            Items.Clear();
            Keys.Clear();
            for (var i = 0; i < items.Length; i++)
            {
                if (items[i] is not ModelerRef m)
                {
                    Add(items[i], keys[i]);
                }
                else if (edges(m) is { } parts)
                {
                    foreach (var part in parts)
                    {
                        Add(part, keys[i]);
                    }
                }
                else
                {
                    Unsupported++;
                }
            }
        }

        public void Sort(Dictionary<ulong, ulong> table)
        {
            var order = DrawOrder(Keys, table);
            var items = order.Select(i => Items[i]).ToArray();
            var keys = order.Select(i => Keys[i]).ToArray();
            Items.Clear();
            Items.AddRange(items);
            Keys.Clear();
            Keys.AddRange(keys);
        }
    }

    /// <summary>
    /// AutoCAD varlıkları sıralama tanıtıcısına göre çizer ("öne getir/arkaya gönder" bu tanıtıcıları değiştirir);
    /// tabloda olmayan varlığın sıralama tanıtıcısı kendi tanıtıcısıdır, eşitler dosyadaki sırasını korur.
    /// Tablo yoksa dosyadaki sıra çizim sırasıdır. Dönen: <paramref name="keys"/> sıra numaraları, çizim sırasıyla.
    /// </summary>
    private static int[] DrawOrder(IReadOnlyList<ulong> keys, Dictionary<ulong, ulong>? table)
    {
        var order = Enumerable.Range(0, keys.Count).ToArray();
        if (table is null || table.Count == 0)
        {
            return order;
        }

        var sortKeys = keys.Select(k => table.GetValueOrDefault(k, k)).ToArray();
        // Array.Sort kararlı değildir: eşitlikte sıra numarası karşılaştırılır.
        Array.Sort(order, (a, b) => sortKeys[a] != sortKeys[b] ? sortKeys[a].CompareTo(sortKeys[b]) : a.CompareTo(b));
        return order;
    }

    /// <summary>
    /// Kaydın çizim sırasındaki kimliği: tanıtıcısı (5). Öznitelik (ATTRIB) sahibi blok referansıyla (330) aynı
    /// kimliği alır; böylece referans öne/arkaya alındığında öznitelikleri de onunla gider.
    /// </summary>
    private static ulong SortIdentity(string type, List<(int Code, string Value)> fields) =>
        HandleValue(StringValue(fields, type == "ATTRIB" ? 330 : 5));

    private static ulong HandleValue(string? s) =>
        ulong.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var h) ? h : 0;

    /// <summary>
    /// INSERT (dizi ekleme dahil), DIMENSION ya da ACAD_TABLE'ın çizdiği blok. Çizgi tipi, kalınlığı ve opaklığı, içerikteki
    /// "bloğa göre" nesnelere geçer; boşsa katmanınkidir.
    /// </summary>
    private sealed record BlockReference(
        string Name,
        string Layer,
        int? Color,
        Point InsertionPoint,
        double ScaleX,
        double ScaleY,
        double Angle,
        int Column,
        int Row,
        double ColumnSpacing,
        double RowSpacing,
        bool MirroredOcs,
        bool IsDimension,
        string? Linetype = null,
        int? Lineweight = null,
        int? Alpha = null
    )
    {
        public DxfTransform Cell(int column, int row, Point basePoint)
        {
            // Ölçü blokları (*D...) dünya koordinatlarında çizilmiştir.
            if (IsDimension)
            {
                return DxfTransform.Identity;
            }

            var t = DxfTransform.ForInsert(
                InsertionPoint,
                ScaleX,
                ScaleY,
                Angle,
                basePoint,
                column * ColumnSpacing,
                row * RowSpacing
            );
            return MirroredOcs ? DxfTransform.MirrorX.Compose(t) : t;
        }
    }

    /// <summary>Kayıt okunmuş ama çizime bir şey eklemiyor (VERTEX, SEQEND, ATTDEF, görünmez ATTRIB, konumsuz OLE2FRAME).</summary>
    private static readonly object Ignored = new();

    /// <summary>Birden çok parçaya açılan kayıt (MULTILEADER, LEADER, OLE2FRAME): varlıklar ve blok referansları, çizim sırasıyla.</summary>
    private sealed record Compound(IReadOnlyList<object> Items);

    /// <summary>
    /// Katı modelleyici nesnesi (REGION, 3DSOLID, BODY): geometrisi AutoCAD 2013 ve sonrasında dosyanın sonlarındaki
    /// ACDSDATA bölümünde, daha eskilerde kaydın içindeki SAT metnindedir; <see cref="ParserState.Build"/>'de kenarlarına açılır.
    /// </summary>
    private sealed record ModelerRef(
        ulong Handle,
        string Layer,
        int? Color,
        string? Linetype = null,
        double? LinetypeScale = null,
        int? Lineweight = null,
        int? Alpha = null
    );

    /// <summary>
    /// Kağıt alanındaki görünüm penceresi kaydı (VIEWPORT): <paramref name="ViewCenter"/> modelde (dünya koordinatı),
    /// <paramref name="Frozen"/> pencerede dondurulmuş katmanların tanıtıcıları, <paramref name="Clip"/> dikdörtgen
    /// olmayan pencerenin kırpma sınırı olan varlığın tanıtıcısı (yoksa 0). <see cref="ParserState.Build"/>'de
    /// <see cref="DxfViewport"/>'a çevrilir.
    /// </summary>
    private sealed record ViewportRef(
        string Layer,
        int? Color,
        int Id,
        Point Center,
        double Width,
        double Height,
        Point ViewCenter,
        double ViewHeight,
        double Twist,
        bool Off,
        IReadOnlyList<string> Frozen,
        ulong Clip
    );

    /// <summary>
    /// Bir kağıt alanının kayıtları (dosyadaki sırayla, çizim sırası kimlikleri ve <see cref="DxfDrawing.Objects"/>
    /// sıralarıyla) ve açıldıkları içerik.
    /// </summary>
    private sealed class PaperSpace
    {
        public List<(object Item, ulong Key, int ObjectIndex)> Items { get; } = [];
        public DxfDrawing Content { get; } = new();
        public List<DxfViewport> Viewports { get; } = [];
    }

    /// <summary>
    /// OBJECTS bölümündeki düzen (LAYOUT): adı, sekme sırası, kağıt alanı bloğunun BLOCK_RECORD tanıtıcısı, kâğıdın
    /// kenarları (kağıt biriminde) ve kağıt biriminin inç olup olmadığı.
    /// </summary>
    private sealed record LayoutInfo(
        string Name,
        int TabOrder,
        string Record,
        (Point Min, Point Max)? Paper,
        bool Inches
    );

    /// <summary>Etkin düzenin kağıt alanı bloğu: ENTITIES'teki 67 bayraklı kayıtlar ona aittir.</summary>
    private const string ActivePaperSpace = "*Paper_Space";

    /// <summary>Kağıt alanı bloğu mu ("*Paper_Space", "*Paper_Space0"…; R12'de "$PAPER_SPACE").</summary>
    private static bool IsPaperSpace(string blockName) =>
        blockName.StartsWith("*Paper_Space", StringComparison.OrdinalIgnoreCase)
        || blockName.StartsWith("$Paper_Space", StringComparison.OrdinalIgnoreCase);

    /// <summary>Ölçü stili: ok boyu (DIMASZ), genel ölçek (DIMSCALE) ve öncü ok bloğu (DIMLDRBLK, BLOCK_RECORD tanıtıcısı).</summary>
    private sealed record DimStyle(double ArrowSize, double Scale, string? LeaderArrow);

    /// <summary>MULTILEADER'ın bir öncüsü: çizgiler (ilk noktası ok ucu), son öncü noktası ve kırık (dogleg).</summary>
    private sealed class LeaderData
    {
        public Point? Last { get; set; }
        public Point Dogleg { get; set; }
        public double DoglegLength { get; set; }
        public List<List<Point>> Lines { get; } = [];
    }

    private sealed class ParserState
    {
        public DxfDrawing Drawing { get; } = new();
        public Dictionary<string, Block> Blocks { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Model alanı kayıtları (dosyadaki sırayla), çizim sırası kimlikleri ve <see cref="DxfDrawing.Objects"/> sıraları.
        /// Dosya sonunda (<see cref="Build"/>) sıralanıp açılır: sıra tabloları OBJECTS bölümündedir, BLOCKS bölümü de
        /// ENTITIES'ten sonra gelebilir.
        /// </summary>
        public List<(object Item, ulong Key, int ObjectIndex)> Model { get; } = [];

        /// <summary>Kağıt alanları, blok adına göre ("*Paper_Space" etkin düzeninki).</summary>
        public Dictionary<string, PaperSpace> PaperSpaces { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>OBJECTS bölümündeki düzenler (LAYOUT), dosyadaki sırayla.</summary>
        public List<LayoutInfo> Layouts { get; } = [];

        /// <summary>LAYER tanıtıcısı → katman adı; görünüm penceresinde dondurulan katmanlar tanıtıcıyla anılır.</summary>
        public Dictionary<string, string> LayerHandles { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>BLOCK_RECORD tanıtıcısı → blok adı; MULTILEADER ok ve içerik blokları tanıtıcıyla anılır.</summary>
        public Dictionary<string, string> BlockNames { get; } = new(StringComparer.OrdinalIgnoreCase);

        public PaperSpace PaperSpaceOf(string blockName)
        {
            if (!PaperSpaces.TryGetValue(blockName, out var space))
            {
                PaperSpaces[blockName] = space = new PaperSpace();
            }

            return space;
        }

        /// <summary>BLOCK_RECORD tanıtıcısı → çizim sırası tablosu (varlık tanıtıcısı → sıralama tanıtıcısı).</summary>
        public Dictionary<string, Dictionary<ulong, ulong>> SortTables { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Yazı stilleri: ada (yazılar, ham hâliyle) ve tanıtıcıya (MULTILEADER) göre.</summary>
        public Dictionary<string, TextStyle> Styles { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, TextStyle> StylesByHandle { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, DimStyle> DimStyles { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Katı modelleyici nesnesinin tanıtıcısı → kenarları (ACDSDATA bölümünden).</summary>
        public Dictionary<ulong, List<Point[]>> ModelerEdges { get; } = [];
        private readonly Dictionary<string, string> _fontNames = new(StringComparer.Ordinal);

        private readonly Dictionary<string, string> _alignments = new(StringComparer.Ordinal);

        /// <summary>Paragraf hizası dizgisi, tek örnek olarak.</summary>
        public string? Alignment(string? value) =>
            value is null ? null
            : _alignments.TryGetValue(value, out var shared) ? shared
            : _alignments[value] = value;

        /// <summary>
        /// Yazı tipi adı: çözülür (<paramref name="decoded"/> ise çözülmüş gelir), Windows'un eski dil ekleri
        /// ("Arial Tur") atılır, yazım hataları ve SHX'in aile adı olarak yazılması düzeltilir (<see cref="FontNames"/>)
        /// ve tek örnek tutulur.
        /// </summary>
        public string? FontName(string? raw, bool decoded = false)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            var key = decoded ? "\0" + raw : raw;
            if (_fontNames.TryGetValue(key, out var shared))
            {
                return shared;
            }

            return _fontNames[key] = FontNames.Canonical(
                CharsetSuffix.Replace((decoded ? raw : Decode(raw)).Trim(), "")
            );
        }

        public List<(int Code, string Value)> Fields { get; } = [];

        /// <summary>Son okunan kaydın 1 ve 3 kodlu metinleri, kırpılmadan (bkz. <see cref="PairReader.RawValue"/>).</summary>
        public List<(int Code, string Value)> RawText { get; } = [];
        public List<(int Code, string Value)> Vertex { get; } = [];
        private readonly Dictionary<string, string> _layerNames = new(StringComparer.Ordinal);
        private readonly HashSet<Block> _expanding = [];

        /// <summary>2007 öncesi dosyalarda metinlerin kod sayfası ($DWGCODEPAGE); bildirilmemişse Türkçe Windows (1254).</summary>
        public Encoding CodePage { get; private set; } = FindCodePage(null);

        public void DetermineEncoding()
        {
            if (Drawing.Header.TryGetValue("$DWGCODEPAGE", out var k) && k.Count > 0)
            {
                CodePage = FindCodePage(k[0].Value);
            }
        }

        /// <summary>
        /// Latin-1 olarak okunmuş ham metni çözer. ASCII metin olduğu gibi döner; diğerleri önce UTF-8 olarak denenir
        /// (AutoCAD 2007 ve sonrası UTF-8 yazar, eski biçimde UTF-8 yazan programlar da vardır), geçersizse kod
        /// sayfasıyla çözülür. AutoCAD'in kod sayfasında olmayan karakterler için yazdığı \U+XXXX kaçışları da çevrilir.
        /// </summary>
        public string Decode(string raw)
        {
            var s = raw;
            if (s.AsSpan().IndexOfAnyExceptInRange('\0', '\x7f') >= 0)
            {
                var bytes = Encoding.Latin1.GetBytes(s);
                try
                {
                    s = StrictUtf8.GetString(bytes);
                }
                catch (DecoderFallbackException)
                {
                    s = CodePage.GetString(bytes);
                }
            }
            return s.Contains("\\U+", StringComparison.OrdinalIgnoreCase)
                ? UnicodeEscape.Replace(s, m => char.ConvertFromUtf32(Convert.ToInt32(m.Groups[1].Value, 16)))
                : s;
        }

        private readonly Dictionary<string, string> _typeNames = new(StringComparer.Ordinal);

        /// <summary>Nesne türü adı (büyük harf), tek örnek olarak.</summary>
        public string TypeName(string raw)
        {
            if (_typeNames.TryGetValue(raw, out var shared))
            {
                return shared;
            }

            return _typeNames[raw] = raw.ToUpperInvariant();
        }

        /// <summary>Katman adları milyonlarca varlıkta tekrarlanır; her ad bir kez çözülür ve tek örnek tutulur.</summary>
        public string Layer(string name)
        {
            if (_layerNames.TryGetValue(name, out var shared))
            {
                return shared;
            }

            var decoded = Decode(name);
            _layerNames[name] = decoded;
            return decoded;
        }

        /// <summary>Çizgi tipi adı (çözülmüş, tek örnek): "katmana göre" (ByLayer) ya da boşsa null; ByBlock ve Continuous tek yazımla.</summary>
        public string? LinetypeName(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.Equals("ByLayer", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (raw.Equals("ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                return "ByBlock";
            }

            if (raw.Equals("Continuous", StringComparison.OrdinalIgnoreCase))
            {
                return "Continuous";
            }

            return Layer(raw);
        }

        private Dictionary<string, DxfLayer>? _layersByName;

        /// <summary>Adı verilen katman (katman tablosu okunduktan sonra, blok açılırken sorulur); yoksa null.</summary>
        private DxfLayer? LayerOf(string layer)
        {
            _layersByName ??= Drawing
                .Layers.GroupBy(k => k.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            return _layersByName.GetValueOrDefault(layer);
        }

        /// <summary>Katmanın çizgi tipi.</summary>
        public string? LayerLinetype(string layer) => LayerOf(layer)?.Linetype;

        /// <summary>Katmanın çizgi kalınlığı; tanımsızsa varsayılan (-3).</summary>
        public int LayerLineweight(string layer) => LayerOf(layer)?.Lineweight ?? DefaultLineweight;

        /// <summary>Katmanın opaklığı; tanımsızsa opak (255).</summary>
        public int LayerAlpha(string layer) => LayerOf(layer)?.Alpha ?? Opaque;

        /// <summary>Kesikli çizilen (deseni olan) çizgi tipi mi.</summary>
        public bool Dashed(string? linetype) => linetype is not null && Drawing.Linetypes.ContainsKey(linetype);

        /// <summary>Açılan varlıkların eklendiği çizim: model alanı ya da açılmakta olan kağıt alanının içeriği.</summary>
        private DxfDrawing? _target;
        private DxfDrawing Target => _target ?? Drawing;

        /// <summary>Bütün alanlarda eklenen varlık ve açılan blok referansı sayısı (sınırlar çizimin tamamı içindir).</summary>
        private int _added,
            _references;

        public void Add(DxfEntity v)
        {
            if (++_added > MaxEntities)
            {
                throw new DxfException(
                    $"Çizim çok büyük: bloklar açıldığında {MaxEntities:N0} varlık sınırı aşılıyor."
                );
            }

            Target.Entities.Add(v);
        }

        /// <summary>
        /// Referansı <paramref name="outer"/> dönüşümüyle açar; 0 katmanı, BYBLOCK renk, çizgi tipi, çizgi kalınlığı ve
        /// opaklık dıştaki referanstan alınır. Referansın çizgi tipi, kalınlığı ya da opaklığı "katmana göre" ise
        /// katmanınki geçer. Kesikli çizilen nesnelerin çizgi tipi ölçeği blok ölçeğiyle büyür (desen bloğun içinde
        /// üretilip dönüştürülür); çizgi kalınlığı ise ekranda (ve kâğıtta) sabittir, ölçekle değişmez. Opaklıklar
        /// çarpılmaz: AutoCAD'deki gibi blok, yalnızca "bloğa göre" nesnelerini saydamlaştırır.
        /// </summary>
        public void Expand(
            BlockReference r,
            DxfTransform outer,
            string outerLayer,
            int? outerColor,
            string? outerLinetype,
            int outerLineweight,
            int outerAlpha,
            int depth
        )
        {
            if (!Blocks.TryGetValue(r.Name, out var block))
            {
                Target.UnsupportedEntityCount++;
                return;
            }
            if (depth >= MaxBlockDepth || !_expanding.Add(block))
            {
                throw new DxfException(
                    $"'{r.Name}' bloğu kendini içeriyor ya da {MaxBlockDepth} düzeyden derin iç içe."
                );
            }

            Target.UnsupportedEntityCount += block.Unsupported;
            var layer = r.Layer == "0" ? outerLayer : r.Layer;
            var color = r.Color == 0 ? outerColor : r.Color;
            var linetype = r.Linetype switch
            {
                null => LayerLinetype(layer),
                "ByBlock" => outerLinetype,
                var name => name,
            };
            var lineweight = r.Lineweight switch
            {
                null => LayerLineweight(layer),
                ByBlockLineweight => outerLineweight,
                var w => w.Value,
            };
            var alpha = r.Alpha switch
            {
                null => LayerAlpha(layer),
                ByBlockAlpha => outerAlpha,
                var a => a.Value,
            };
            for (var row = 0; row < r.Row; row++)
            {
                for (var column = 0; column < r.Column; column++)
                {
                    // Boş blokların iç içe dizileri varlık eklemeden de çok uzun sürebilir; açılan referanslar da sınırlanır.
                    Target.BlockReferenceCount++;
                    if (++_references > MaxEntities)
                    {
                        throw new DxfException($"Çizim çok büyük: {MaxEntities:N0}'den fazla blok referansı açılıyor.");
                    }

                    var t = outer.Compose(r.Cell(column, row, block.BasePoint));
                    var lineScale = Math.Sqrt(Math.Abs(t.Determinant));
                    foreach (var item in block.Items)
                    {
                        if (item is DxfEntity v)
                        {
                            var entityLayer = v.Layer == "0" ? layer : v.Layer;
                            var entityLinetype = v.Linetype == "ByBlock" ? linetype : v.Linetype;
                            Add(
                                Transform(v, t) with
                                {
                                    Layer = entityLayer,
                                    Color = v.Color == 0 ? color : v.Color,
                                    Linetype = entityLinetype,
                                    Lineweight = v.Lineweight == ByBlockLineweight ? lineweight : v.Lineweight,
                                    // Katmanınkiyle aynı opaklık tutulmaz (ölçü bloklarındaki binlerce "bloğa göre" nesne).
                                    Alpha =
                                        v.Alpha == ByBlockAlpha
                                            ? (alpha == LayerAlpha(entityLayer) ? null : alpha)
                                            : v.Alpha,
                                    LinetypeScale =
                                        Stroked(v.Type) && Dashed(entityLinetype ?? LayerLinetype(entityLayer))
                                            ? LinetypeScaleOrNull((v.LinetypeScale ?? 1) * lineScale)
                                            : null,
                                }
                            );
                        }
                        else if (item is BlockReference inner)
                        {
                            Expand(inner, t, layer, color, linetype, lineweight, alpha, depth + 1);
                        }
                    }
                }
            }

            _expanding.Remove(block);
        }

        /// <summary>Katı modelleyici nesnesinin kenarları: doğrular ve yaylar; verisi yoksa ya da okunamadıysa null.</summary>
        private IReadOnlyList<DxfEntity>? Modeler(ModelerRef m) =>
            ModelerEdges.TryGetValue(m.Handle, out var edges)
                ? edges
                    .Select(n => new DxfEntity
                    {
                        Type = n.Length == 2 ? "LINE" : "ELLIPSE",
                        Layer = m.Layer,
                        Color = m.Color,
                        Points = n,
                        Linetype = m.Linetype,
                        LinetypeScale = m.LinetypeScale,
                        Lineweight = m.Lineweight,
                        Alpha = m.Alpha,
                    })
                    .ToArray()
                : null;

        /// <summary>
        /// Blokları, model alanını ve kağıt alanlarını çizim sırasına dizer; model alanını ve kağıt alanlarını açar,
        /// nesnelerin varlık aralıklarını yazar ve kağıt alanlarını düzenlere bağlar.
        /// </summary>
        public void Build()
        {
            foreach (var block in Blocks.Values)
            {
                block.ResolveModelers(Modeler);
            }

            Dictionary<ulong, ulong>? modelTable = null;
            var paperTables = new Dictionary<string, Dictionary<ulong, ulong>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (record, table) in SortTables)
            {
                if (!BlockNames.TryGetValue(record, out var name))
                {
                    continue;
                }

                if (name.Equals("*Model_Space", StringComparison.OrdinalIgnoreCase))
                {
                    modelTable = table;
                }
                else if (IsPaperSpace(name))
                {
                    paperTables[name] = table;
                }
                else if (Blocks.TryGetValue(name, out var block))
                {
                    block.Sort(table);
                }
            }

            Lay(Model, modelTable, viewport: null);
            Model.Clear();

            foreach (var (name, space) in PaperSpaces)
            {
                _target = space.Content;
                // İlk görünüm penceresi (dosyadaki sırayla) kağıt alanının kendi görünümüdür; kimliği (69) yalnızca
                // etkin düzende güvenilirdir (orada 1'dir, öteki düzenlerde bütün pencerelerinki 0 olabilir).
                var first = space.Items.Find(m => m.Item is ViewportRef).Item;
                Lay(space.Items, paperTables.GetValueOrDefault(name), v =>
                {
                    if (
                        v.Off
                        || v.Id == 1
                        || ReferenceEquals(v, first) && v.Id == 0
                        || v.ViewHeight <= 0
                        || v.Width <= 0
                        || v.Height <= 0
                    )
                    {
                        return;
                    }

                    var clip = v.Clip != 0 ? ClipBoundary(space, v.Clip) : null;
                    var order = space.Content.Entities.Count;
                    // Dikdörtgen pencerenin çerçevesi pencerenin katmanında çizilir; kırpılmış pencerenin çerçevesi
                    // kırpma sınırı olan varlığın kendisidir.
                    if (clip is null)
                    {
                        double x1 = v.Center.X - v.Width / 2,
                            x2 = v.Center.X + v.Width / 2,
                            y1 = v.Center.Y - v.Height / 2,
                            y2 = v.Center.Y + v.Height / 2;
                        Add(
                            new DxfEntity
                            {
                                Type = "LWPOLYLINE",
                                Layer = v.Layer,
                                Color = v.Color,
                                IsClosed = true,
                                Points = new Point[] { new(x1, y1), new(x2, y1), new(x2, y2), new(x1, y2) },
                            }
                        );
                    }
                    var frozen = v
                        .Frozen.Select(h => LayerHandles.GetValueOrDefault(h))
                        .OfType<string>()
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    space.Viewports.Add(
                        new DxfViewport(
                            v.Center,
                            v.Width,
                            v.Height,
                            v.ViewCenter,
                            v.Height / v.ViewHeight,
                            v.Twist,
                            frozen,
                            clip,
                            order
                        )
                    );
                });
                _target = null;
                space.Items.Clear();
            }

            // Düzenler sekme sırasıyla; LAYOUT nesnesi olmayan kağıt alanı (R12 gibi) "Kağıt alanı" adıyla sona eklenir.
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddLayout(string name, int tabOrder, PaperSpace space, (Point, Point)? paper, bool inches)
            {
                if (space.Content.Entities.Count == 0 && space.Viewports.Count == 0)
                {
                    return;
                }

                var layout = new DxfLayout
                {
                    Name = name,
                    TabOrder = tabOrder,
                    Paper = paper,
                    Inches = inches,
                    Content = space.Content,
                };
                layout.Viewports.AddRange(space.Viewports);
                Drawing.Layouts.Add(layout);
            }
            foreach (var info in Layouts.OrderBy(l => l.TabOrder))
            {
                if (
                    BlockNames.TryGetValue(info.Record, out var name)
                    && PaperSpaces.TryGetValue(name, out var space)
                    && used.Add(name)
                )
                {
                    AddLayout(info.Name, info.TabOrder, space, info.Paper, info.Inches);
                }
            }

            foreach (var (name, space) in PaperSpaces)
            {
                if (used.Add(name))
                {
                    AddLayout("Kağıt alanı", int.MaxValue, space, null, false);
                }
            }
        }

        /// <summary>
        /// Kayıtları çizim sırasıyla geçerli hedefe (<see cref="Target"/>) açar ve nesnelerinin varlık aralıklarını yazar.
        /// Görünüm pencereleri, sıraları geldiğinde <paramref name="viewport"/>'a verilir.
        /// </summary>
        private void Lay(
            List<(object Item, ulong Key, int ObjectIndex)> items,
            Dictionary<ulong, ulong>? table,
            Action<ViewportRef>? viewport
        )
        {
            var target = Target;
            foreach (var i in DrawOrder(items.Select(m => m.Key).ToArray(), table))
            {
                var (item, _, objectIndex) = items[i];
                var start = target.Entities.Count;
                switch (item)
                {
                    case DxfEntity v:
                        Add(v);
                        break;
                    case Compound g:
                        foreach (var part in g.Items)
                        {
                            if (part is DxfEntity pv)
                            {
                                Add(pv);
                            }
                            // Dosyada tanımı olmayan ok bloğu çizilmez (desteklenmeyen sayılmaz).
                            else if (part is BlockReference pr && Blocks.ContainsKey(pr.Name))
                            {
                                Expand(pr, DxfTransform.Identity, "0", null, null, DefaultLineweight, Opaque, 0);
                            }
                        }

                        break;
                    case BlockReference r:
                        Expand(r, DxfTransform.Identity, "0", null, null, DefaultLineweight, Opaque, 0);
                        break;
                    case ModelerRef m:
                        if (Modeler(m) is { } parts)
                        {
                            foreach (var part in parts)
                            {
                                Add(part);
                            }
                        }
                        else
                        {
                            target.UnsupportedEntityCount++;
                        }

                        break;
                    case ViewportRef v:
                        viewport?.Invoke(v);
                        break;
                }
                target.Objects[objectIndex] = target.Objects[objectIndex] with
                {
                    Start = start,
                    Count = target.Entities.Count - start,
                };
            }
        }

        /// <summary>
        /// Dikdörtgen olmayan görünüm penceresinin kırpma çokgeni: kağıt alanındaki sınır varlığının (kapalı çoklu çizgi,
        /// çember, elips, eğri…) noktaları; bulunamazsa ya da alan çevrelemiyorsa null (pencere dikdörtgen kırpılır).
        /// </summary>
        private static IReadOnlyList<Point>? ClipBoundary(PaperSpace space, ulong handle)
        {
            if (space.Items.Find(m => m.Key == handle && m.Item is DxfEntity).Item is not DxfEntity v)
            {
                return null;
            }

            if (v.Type == "CIRCLE" && v.Radius is > 0 and var r && v.Points.Count > 0)
            {
                var circle = new List<Point>();
                DxfGeometry.AddArc(
                    circle,
                    v.Points[0],
                    new Point(r, 0),
                    new Point(0, r),
                    0,
                    2 * Math.PI,
                    includeEnd: false
                );
                return circle;
            }
            return v.Points.Count >= 3 && v.Type is "LWPOLYLINE" or "POLYLINE" or "ELLIPSE" or "SPLINE"
                ? v.Points
                : null;
        }
    }

    private static void SkipToSectionEnd(PairReader reader)
    {
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            reader.Advance();
        }
    }

    private static void ReadHeader(PairReader reader, DxfDrawing drawing)
    {
        string? name = null;
        for (; !reader.AtEnd && !reader.AtSectionEnd; reader.Advance())
        {
            if (reader.Code == 9)
            {
                name = reader.Value;
                drawing.Header[name] = [];
            }
            else if (name is not null)
            {
                drawing.Header[name].Add((reader.Code, reader.Value));
            }
        }
    }

    private static void ReadLayers(PairReader reader, ParserState d)
    {
        var drawing = d.Drawing;
        var table = "";
        var fields = new List<(int Code, string Value)>();
        var complex = new Dictionary<string, List<LinetypeElement>>(StringComparer.OrdinalIgnoreCase);
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            if (reader.Code != 0)
            {
                reader.Advance();
                continue;
            }
            var entry = reader.Value;
            reader.ReadFields(fields);
            if (entry == "TABLE")
            {
                table = StringValue(fields, 2) ?? "";
                continue;
            }
            if (table == "BLOCK_RECORD" && entry == "BLOCK_RECORD")
            {
                if (StringValue(fields, 5) is { } handle && StringValue(fields, 2) is { Length: > 0 } blockName)
                {
                    d.BlockNames[handle] = blockName;
                }

                continue;
            }
            if (table == "STYLE" && entry == "STYLE")
            {
                var style = new TextStyle(
                    DoubleValueOrNull(fields, 41) is > 0 and var width ? width : 1,
                    StyleFont(fields),
                    DoubleValue(fields, 40)
                );
                if (StringValue(fields, 2) is { Length: > 0 } styleName)
                {
                    d.Styles[styleName] = style;
                }

                if (StringValue(fields, 5) is { } handle)
                {
                    d.StylesByHandle[handle] = style;
                }

                continue;
            }
            if (table == "DIMSTYLE" && entry == "DIMSTYLE")
            {
                if (StringValue(fields, 2) is { Length: > 0 } dimName)
                {
                    d.DimStyles[dimName] = new DimStyle(
                        DoubleValueOrNull(fields, 41) ?? 2.5,
                        DoubleValue(fields, 40),
                        StringValue(fields, 341)
                    );
                }

                continue;
            }
            if (table == "LTYPE" && entry == "LTYPE")
            {
                // Desen öğeleri (49) sırayla: artı çizgi, eksi boşluk, 0 nokta. Karmaşık çizgi tiplerinin yazı ve
                // şekilleri (74) öğelerin ardına yerleşir; stilleri tablolar okununca çözülür (STYLE tablosu sonra gelir).
                // Boşluğu olmayan desen düz çizgidir; şekilli olanı (TRACKS: düz çizgi üzerinde traversler) dışında.
                var pattern = fields.Where(f => f.Code == 49).Select(f => ParseDouble(f.Value)).ToArray();
                var elements = LinetypeElements(fields);
                if (
                    d.LinetypeName(StringValue(fields, 2)) is { } linetypeName
                    && (pattern.Any(e => e < 0) || elements.Count > 0)
                    && pattern.Sum(Math.Abs) > 0
                )
                {
                    drawing.Linetypes[linetypeName] = pattern;
                    if (elements.Count > 0)
                    {
                        complex[linetypeName] = elements;
                    }
                }
                continue;
            }
            if (table != "LAYER" || entry != "LAYER")
            {
                continue;
            }

            var name = d.Layer(StringValue(fields, 2) ?? "");
            // Kapalı katmanın ACI rengi eksidir; gerçek rengi (420) varsa o kullanılır.
            var color = IntValueOrNull(fields, 62) ?? 7;
            var flags = IntValueOrNull(fields, 70) ?? 0;
            if (name.Length > 0 && StringValue(fields, 5) is { } layerHandle)
            {
                d.LayerHandles[layerHandle] = name;
            }

            if (name.Length > 0)
            {
                drawing.Layers.Add(
                    new DxfLayer
                    {
                        Name = name,
                        Color = TrueColorOrNull(fields) ?? Math.Abs(color),
                        IsOff = color < 0,
                        IsFrozen = (flags & 1) != 0,
                        Linetype = d.LinetypeName(StringValue(fields, 6)),
                        Lineweight = LineweightOrNull(IntValueOrNull(fields, 370)) is >= 0 and var w ? w : null,
                        Alpha = LayerTransparency(fields),
                    }
                );
            }
        }

        // Karmaşık çizgi tiplerinin stilleri: şekil dosyası (ltypeshp.shx) ya da yazının yazı tipi, yüksekliği.
        foreach (var (linetype, elements) in complex)
        {
            var shapes = new List<DxfLinetypeShape>();
            foreach (var e in elements)
            {
                var style = e.Style is null ? null : d.StylesByHandle.GetValueOrDefault(e.Style);
                var file = style?.Font?.Family;
                var shape = new DxfLinetypeShape(e.Element, e.X, e.Y, e.Rotation, (e.Flags & 1) != 0, e.Scale);
                if ((e.Flags & 2) != 0 && !string.IsNullOrEmpty(e.Text))
                {
                    shapes.Add(
                        shape with
                        {
                            Text = d.Decode(e.Text),
                            Font = d.FontName(file),
                            Height = e.Scale * (style is { Height: > 0 } ? style.Height : 1),
                            WidthFactor = style?.Width ?? 1,
                        }
                    );
                }
                else if ((e.Flags & 4) != 0 && e.Shape > 0 && IsShxFont(file))
                {
                    shapes.Add(shape with { Shape = e.Shape, File = d.FontName(file) });
                }
            }
            if (shapes.Count > 0)
            {
                drawing.LinetypeShapes[linetype] = [.. shapes];
            }
        }
    }

    /// <summary>Karmaşık çizgi tipi öğesi, stili çözülmeden önce (74 bayrakları: 1 mutlak açı, 2 yazı, 4 şekil).</summary>
    private sealed record LinetypeElement(
        int Element,
        int Flags,
        int Shape,
        string? Style,
        double Scale,
        double Rotation,
        double X,
        double Y,
        string? Text
    );

    /// <summary>
    /// Çizgi tipinin şekil ve yazı öğeleri: her 49 yeni bir desen öğesi başlatır; ardından gelen 74 (bayraklar), 75
    /// (şekil numarası), 340 (stil), 46 (ölçek), 50 (açı, derece), 44/45 (kaydırma) ve 9 (yazı) o öğenindir.
    /// </summary>
    private static List<LinetypeElement> LinetypeElements(List<(int Code, string Value)> fields)
    {
        var elements = new List<LinetypeElement>();
        var element = -1;
        LinetypeElement? e = null;
        void Flush()
        {
            if (e is { Flags: var f } && (f & 6) != 0)
            {
                elements.Add(e);
            }

            e = null;
        }
        foreach (var (code, value) in fields)
        {
            if (code == 49)
            {
                Flush();
                element++;
                e = new LinetypeElement(element, 0, 0, null, 1, 0, 0, 0, null);
                continue;
            }
            if (e is null)
            {
                continue;
            }

            e = code switch
            {
                74 => e with { Flags = ParseInt(value) },
                75 => e with { Shape = ParseInt(value) },
                340 => e with { Style = value },
                46 => e with { Scale = ParseDouble(value) is var s && s != 0 ? s : 1 },
                50 => e with { Rotation = ParseDouble(value) },
                44 => e with { X = ParseDouble(value) },
                45 => e with { Y = ParseDouble(value) },
                9 => e with { Text = value },
                _ => e,
            };
        }
        Flush();
        return elements;
    }

    private static void ReadBlocks(PairReader reader, ParserState d)
    {
        var header = new List<(int Code, string Value)>();
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            if (reader.Code != 0 || reader.Value != "BLOCK")
            {
                reader.Advance();
                continue;
            }
            reader.ReadFields(header);
            var block = new Block { BasePoint = new Point(DoubleValue(header, 10), DoubleValue(header, 20)) };
            var name = StringValue(header, 2) ?? "";
            // Kağıt alanı blokları (etkin olmayan düzenler) blok olarak değil, düzen içeriği olarak tutulur.
            var paper = IsPaperSpace(name) ? d.PaperSpaceOf(name) : null;
            while (!reader.AtEnd && !reader.AtSectionEnd && !(reader.Code == 0 && reader.Value == "ENDBLK"))
            {
                if (reader.Code != 0)
                {
                    reader.Advance();
                    continue;
                }
                var type = d.TypeName(reader.Value);
                var item = WithStyle(ReadItem(reader, d), d);
                if (item == Ignored)
                {
                    continue;
                }

                if (paper is not null)
                {
                    AddRecord(d, type, item, paper.Content, paper.Items);
                    continue;
                }
                if (item is null)
                {
                    block.Unsupported++;
                    continue;
                }
                // ReadItem'den sonra d.Fields hâlâ bu kaydın alanlarını tutar.
                var key = SortIdentity(type, d.Fields);
                if (item is Compound g)
                {
                    foreach (var part in g.Items)
                    {
                        block.Add(part, key);
                    }
                }
                else
                {
                    block.Add(item, key);
                }
            }
            if (!reader.AtEnd && reader.Code == 0 && reader.Value == "ENDBLK")
            {
                reader.ReadFields(d.Fields);
            }

            // Dış referans (xref, bayrak 4) bloklarının içeriği bu dosyada değildir.
            if (name.Length > 0 && StringValue(header, 330) is { } owner)
            {
                d.BlockNames.TryAdd(owner, name);
            }

            if (name.Length > 0 && paper is null && ((IntValueOrNull(header, 70) ?? 0) & 4) == 0)
            {
                d.Blocks[name] = block;
            }
        }
    }

    /// <summary>
    /// Model alanı kayıtları ve etkin düzenin kağıt alanı kayıtları (67 bayrağı; öznitelikler sahibi blok referansının
    /// alanında). Her kayıt kendi alanının nesne listesine yazılır; varlıklarına Build'de açılır.
    /// </summary>
    private static void ReadEntities(PairReader reader, ParserState d)
    {
        var insertInPaper = false;
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            if (reader.Code != 0)
            {
                reader.Advance();
                continue;
            }
            var type = d.TypeName(reader.Value);
            var item = WithStyle(ReadItem(reader, d), d);
            if (item == Ignored)
            {
                continue;
            }
            // ReadItem'den sonra d.Fields hâlâ bu kaydın alanlarını tutar.
            var inPaper = type == "ATTRIB" ? insertInPaper : StringValue(d.Fields, 67) == "1";
            if (type == "INSERT")
            {
                insertInPaper = inPaper;
            }

            if (!inPaper)
            {
                AddRecord(d, type, item, d.Drawing, d.Model);
            }
            else
            {
                var space = d.PaperSpaceOf(ActivePaperSpace);
                AddRecord(d, type, item, space.Content, space.Items);
            }
        }
    }

    /// <summary>
    /// Okunan kaydı alanının (model ya da kağıt) kayıt listesine ve nesne listesine ekler; d.Fields kaydın alanlarıdır.
    /// Desteklenmeyen kayıt yalnızca nesne olarak (varlıksız) sayılır. Varlık aralığı açılınca (Build) yazılır.
    /// </summary>
    private static void AddRecord(
        ParserState d,
        string type,
        object? item,
        DxfDrawing target,
        List<(object Item, ulong Key, int ObjectIndex)> records
    )
    {
        var hash = ContentHash(d.Fields, drawn: item is DxfEntity or BlockReference or Compound or ModelerRef);
        if (item is null)
        {
            target.UnsupportedEntityCount++;
        }
        else
        {
            records.Add((item, SortIdentity(type, d.Fields), target.Objects.Count));
        }
        // Blok adı dosyadaki ham hâliyle (Latin-1) tutulur; gösterilecek ad kod sayfasıyla ya da UTF-8 olarak çözülür.
        var blockName =
            item is BlockReference { IsDimension: false, Name: { Length: > 0 } name } && !name.StartsWith('*')
                ? d.Decode(name)
                : null;
        target.Objects.Add(new DxfObject(HandleValue(StringValue(d.Fields, 5)), type, 0, 0, hash, blockName));
    }

    /// <summary>
    /// OBJECTS bölümünden çizim sırası tabloları (SORTENTSTABLE) ve düzenler (LAYOUT). Sıra tablosu bir bloğun, model
    /// ya da kağıt alanının (BLOCK_RECORD tanıtıcısı, AcDbSortentsTable'dan sonraki 330) varlık (331) → sıralama
    /// tanıtıcısı (5) çiftleridir. Diğer nesneler okunmadan geçilir.
    /// </summary>
    private static void ReadObjects(PairReader reader, ParserState d)
    {
        var fields = new List<(int Code, string Value)>();
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            if (reader.Code != 0 || reader.Value is not ("SORTENTSTABLE" or "LAYOUT"))
            {
                reader.Advance();
                continue;
            }
            var objectType = reader.Value;
            reader.ReadFields(fields);
            if (objectType == "LAYOUT")
            {
                if (ReadLayout(fields, d) is { } layout)
                {
                    d.Layouts.Add(layout);
                }

                continue;
            }
            string? record = null;
            ulong? entity = null;
            var inTable = false;
            var table = new Dictionary<ulong, ulong>();
            foreach (var (code, value) in fields)
            {
                if (code == 100)
                {
                    inTable = value == "AcDbSortentsTable";
                }
                else if (!inTable)
                {
                    continue;
                }
                else if (code == 330)
                {
                    record ??= value;
                }
                else if (code == 331)
                {
                    entity = HandleValue(value);
                }
                else if (code == 5 && entity is { } e)
                {
                    table[e] = HandleValue(value);
                    entity = null;
                }
            }
            if (record is not null && table.Count > 0)
            {
                d.SortTables[record] = table;
            }
        }
    }

    /// <summary>
    /// LAYOUT nesnesi. Yazdırma ayarları bölümünde (AcDbPlotSettings) kenar boşlukları (40–43, mm), kâğıt boyutu (44/45,
    /// mm), çizim başlangıcının kaydırması (46/47, mm), özel ölçek (142 kâğıt / 143 çizim birimi), kağıt birimi (72: 0 inç)
    /// ve döndürme (73: 1 = 90°, 2 = 180°, 3 = 270°); düzen bölümünde (AcDbLayout) ad (1), sekme sırası (71), sınırlar
    /// (10/20, 11/21) ve kağıt alanı bloğunun BLOCK_RECORD tanıtıcısı (330). Kâğıt, düzenin başlangıcı yazdırılabilir
    /// alanın sol alt köşesinde (artı kaydırma) olacak biçimde yerleşir; kâğıt boyutu yoksa sınırlar kullanılır.
    /// </summary>
    private static LayoutInfo? ReadLayout(List<(int Code, string Value)> fields, ParserState d)
    {
        string? name = null,
            record = null;
        var plot = new double[8];
        int tabOrder = 0,
            units = 1,
            rotation = 0;
        double numerator = 1,
            denominator = 1;
        double[] limits = [0, 0, 0, 0];
        var section = "";
        foreach (var (code, value) in fields)
        {
            if (code == 100)
            {
                section = value;
                continue;
            }
            if (section == "AcDbPlotSettings")
            {
                switch (code)
                {
                    case >= 40 and <= 47:
                        plot[code - 40] = ParseDouble(value);
                        break;
                    case 72:
                        units = ParseInt(value);
                        break;
                    case 73:
                        rotation = ParseInt(value);
                        break;
                    case 142:
                        numerator = ParseDouble(value);
                        break;
                    case 143:
                        denominator = ParseDouble(value);
                        break;
                }
            }
            else if (section == "AcDbLayout")
            {
                switch (code)
                {
                    case 1:
                        name = d.Decode(value);
                        break;
                    case 71:
                        tabOrder = ParseInt(value);
                        break;
                    case 10:
                        limits[0] = ParseDouble(value);
                        break;
                    case 20:
                        limits[1] = ParseDouble(value);
                        break;
                    case 11:
                        limits[2] = ParseDouble(value);
                        break;
                    case 21:
                        limits[3] = ParseDouble(value);
                        break;
                    case 330:
                        record ??= value;
                        break;
                }
            }
        }
        if (name is null || record is null)
        {
            return null;
        }

        // Kâğıt döndürülünce genişlik ve yükseklik yer değiştirir; düzenin sol ve alt kenarına kâğıdın başka kenarları gelir.
        var (width, height) = rotation is 1 or 3 ? (plot[5], plot[4]) : (plot[4], plot[5]);
        var (left, bottom) = rotation switch
        {
            1 => (plot[1], plot[2]),
            2 => (plot[2], plot[3]),
            3 => (plot[3], plot[0]),
            _ => (plot[0], plot[1]),
        };
        var k = (units == 0 ? 1 / 25.4 : 1) * (numerator > 0 && denominator > 0 ? denominator / numerator : 1);
        (Point, Point)? paper = null;
        if (width > 0 && height > 0)
        {
            var min = new Point(-(left + plot[6]) * k, -(bottom + plot[7]) * k);
            paper = (min, new Point(min.X + width * k, min.Y + height * k));
        }
        else if (limits[2] > limits[0] && limits[3] > limits[1])
        {
            paper = (new Point(limits[0], limits[1]), new Point(limits[2], limits[3]));
        }

        return new LayoutInfo(name, tabOrder, record, paper, units == 0);
    }

    /// <summary>
    /// ACDSDATA bölümünden katı modelleyici verisi: her ASM_Data kaydı bir nesnenin (320 tanıtıcısı) ikili ACIS verisidir
    /// (94 bayt sayısı, 310 onaltılık parçalar). Veri okunurken kenarlarına çevrilir; diğer kayıtlar (önizleme
    /// resimleri vb.) geçilir.
    /// </summary>
    private static void ReadModelerData(PairReader reader, ParserState d)
    {
        var fields = new List<(int Code, string Value)>();
        var hex = new StringBuilder();
        while (!reader.AtEnd && !reader.AtSectionEnd)
        {
            if (reader.Code != 0 || reader.Value != "ACDSRECORD")
            {
                reader.Advance();
                continue;
            }
            reader.ReadFields(fields);
            if (!fields.Contains((2, "ASM_Data")) || StringValue(fields, 320) is not { } owner)
            {
                continue;
            }

            hex.Clear();
            foreach (var (code, value) in fields)
            {
                if (code == 310)
                {
                    hex.Append(value);
                }
            }

            byte[] data;
            try
            {
                data = Convert.FromHexString(hex.ToString());
            }
            catch (FormatException)
            {
                continue;
            }
            if (IntValueOrNull(fields, 94) is > 0 and var size && size < data.Length)
            {
                data = data[..size];
            }

            if (DxfAcis.Edges(data) is { } edges)
            {
                d.ModelerEdges[HandleValue(owner)] = edges;
            }
        }
    }

    /// <summary>
    /// Kaydın içerik özeti. Görünüşü değiştirmeyen ve her kaydetmede değişebilen alanlar katılmaz: tanıtıcı (5),
    /// sınıf işaretleri (100), uygulama grupları (102), başka nesnelere işaretçiler (320–369, 390–399, 480–481),
    /// genişletilmiş veri (1000+) ve AutoCAD'in her kayıtta yeniden numaralandırdığı anonim blok adları (*D…, *T…, *U…).
    /// Çizilen kayıtlarda (<paramref name="drawn"/>) nokta koordinatları (10–39, 110–139), uzama yönü (210–239) ve
    /// vekil grafik (160, 310–319: kaydın AutoCAD'siz programlar için hazır çizimi) de katılmaz:
    /// karşılaştırma geometriyi açılmış varlıklardan toleranslı olarak inceler. Blok içeriğindeki değişiklikler de böyle yakalanır.
    /// </summary>
    private static ulong ContentHash(List<(int Code, string Value)> fields, bool drawn)
    {
        var h = DxfHash.Seed;
        foreach (var (code, value) in fields)
        {
            if (code is 5 or 100 or 102 or (>= 320 and <= 369) or (>= 390 and <= 399) or 480 or 481 or >= 1000)
            {
                continue;
            }

            if (
                drawn
                && code is (>= 10 and <= 39) or (>= 110 and <= 139) or (>= 210 and <= 239) or 160 or (>= 310 and <= 319)
            )
            {
                continue;
            }

            if (code == 2 && value.StartsWith('*'))
            {
                continue;
            }

            h = DxfHash.Add(h, (ulong)code);
            h = code is (>= 10 and <= 59) or (>= 110 and <= 149) or (>= 210 and <= 239) or (>= 460 and <= 469)
                ? DxfHash.Add(h, ParseDouble(value))
                : DxfHash.Add(h, value);
        }
        return h;
    }

    /// <summary>Çizgi olarak çizilen türler: çizgi tipi ve kalınlığı yalnızca bunlara uygulanır.</summary>
    private static bool Stroked(string type) =>
        type is "LINE" or "LWPOLYLINE" or "POLYLINE" or "CIRCLE" or "ARC" or "ELLIPSE" or "SPLINE" or "LEADER";

    /// <summary>1'den farklı, pozitif çizgi tipi ölçeği; değilse boş (1).</summary>
    private static double? LinetypeScaleOrNull(double value) => value > 0 && Math.Abs(value - 1) > 1e-9 ? value : null;

    /// <summary>"Bloğa göre" (ByBlock) çizgi kalınlığı.</summary>
    private const int ByBlockLineweight = -2;

    /// <summary>Varsayılan çizgi kalınlığı (<see cref="DxfDrawing.LineweightDefault"/>).</summary>
    private const int DefaultLineweight = -3;

    /// <summary>
    /// DXF 370 değeri: "katmana göre" (-1) ve geçersiz değerler null; -2 bloğa göre, -3 varsayılan, 0–211 mm'nin yüzde biri.
    /// </summary>
    private static int? LineweightOrNull(int? value) =>
        value is ByBlockLineweight or DefaultLineweight or (>= 0 and <= 211) ? value : null;

    /// <summary>"Bloğa göre" (ByBlock) opaklık.</summary>
    private const int ByBlockAlpha = -2;

    /// <summary>Saydam olmayan nesnenin opaklığı.</summary>
    private const int Opaque = 255;

    /// <summary>
    /// DXF saydamlık değeri (440; katmanda AcCmTransparency 1071): 0x2000000 bitiyle en düşük bayt opaklıktır,
    /// 0x1000000 "bloğa göre" (-2); öteki değerler (0: katmana göre ya da ayarlanmamış) null.
    /// </summary>
    private static int? AlphaOrNull(long? value) =>
        value is not { } t ? null
        : (t & 0x2000000) != 0 ? (int)(t & 0xFF)
        : (t & 0x1000000) != 0 ? ByBlockAlpha
        : null;

    /// <summary>Katmanın saydamlığı, genişletilmiş verisinden (1001 AcCmTransparency, 1071 değer); opaksa null.</summary>
    private static int? LayerTransparency(List<(int Code, string Value)> fields)
    {
        var app = false;
        foreach (var (code, value) in fields)
        {
            if (code == 1001)
            {
                app = value == "AcCmTransparency";
            }
            else if (
                app
                && code == 1071
                && long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var t)
            )
            {
                return AlphaOrNull(t) is >= 0 and < Opaque and var alpha ? alpha : null;
            }
        }

        return null;
    }

    /// <summary>
    /// Kaydın çizgi tipi (6), çizgi tipi ölçeği (48), çizgi kalınlığı (370) ve saydamlığı (440), <see cref="ReadItem"/>'in
    /// ürettiğine yazılır (d.Fields hâlâ kaydın alanlarıdır). Çizgi tipi ve kalınlığı çizgi olarak çizilen varlıklara,
    /// öncülerin çizgilerine ve katıların kenarlarına; saydamlık örtü dışındaki bütün varlıklara ve parçalara. Blok
    /// referansı ise "bloğa göre" içeriğine geçirmek için kendisininkileri taşır.
    /// </summary>
    private static object? WithStyle(object? item, ParserState d)
    {
        var alpha = AlphaOrNull(IntValueOrNull(d.Fields, 440));
        item = WithLineStyle(item, d);
        if (alpha is null)
        {
            return item;
        }

        return item switch
        {
            DxfEntity v => v.Type == "WIPEOUT" ? v : v with { Alpha = alpha },
            BlockReference r => r with { Alpha = alpha },
            Compound g => new Compound(
                g.Items.Select(p =>
                        p switch
                        {
                            DxfEntity v => v with { Alpha = alpha },
                            BlockReference r => r with { Alpha = alpha },
                            _ => p,
                        }
                    )
                    .ToArray()
            ),
            ModelerRef m => m with { Alpha = alpha },
            _ => item,
        };
    }

    private static object? WithLineStyle(object? item, ParserState d)
    {
        var name = d.LinetypeName(StringValue(d.Fields, 6));
        var scale = DoubleValueOrNull(d.Fields, 48) is { } s ? LinetypeScaleOrNull(s) : null;
        var weight = LineweightOrNull(IntValueOrNull(d.Fields, 370));
        if (name is null && scale is null && weight is null)
        {
            return item;
        }

        DxfEntity Styled(DxfEntity v) => v with { Linetype = name, LinetypeScale = scale, Lineweight = weight };
        return item switch
        {
            DxfEntity v when Stroked(v.Type) => Styled(v),
            // Desen çizgilerinin kesikleri desenden gelir; taramaya yalnızca çizgi kalınlığı uygulanır.
            DxfEntity { Type: "HATCH" } v when weight is not null => v with { Lineweight = weight },
            BlockReference r => r with { Linetype = name, Lineweight = weight },
            Compound g => new Compound(
                g.Items.Select(p => p is DxfEntity v && Stroked(v.Type) ? Styled(v) : p).ToArray()
            ),
            ModelerRef m => m with { Linetype = name, LinetypeScale = scale, Lineweight = weight },
            _ => item,
        };
    }

    /// <summary>
    /// Geçerli kaydı (kod 0) okur ve sonraki kayda ilerler. Dönen: <see cref="DxfEntity"/>, <see cref="BlockReference"/>,
    /// <see cref="Ignored"/> ya da desteklenmeyen kayıtlar için null.
    /// </summary>
    private static object? ReadItem(PairReader reader, ParserState d)
    {
        var type = reader.Value.ToUpperInvariant();
        var fields = d.Fields;
        reader.ReadFields(fields, d.RawText);
        var layer = d.Layer(StringValue(fields, 8) ?? "0");
        // Gerçek renk (420) varsa ACI'nin (62, en yakın ACI) yerine geçer.
        var color = TrueColorOrNull(fields) ?? IntValueOrNull(fields, 62);
        // Nesne koordinat sistemindeki (OCS) türler: uzama yönü -Z ise koordinatlar X'te aynalanmıştır.
        var ocs = true;

        DxfEntity? v;
        switch (type)
        {
            case "LINE":
                return new DxfEntity
                {
                    Type = "LINE",
                    Layer = layer,
                    Color = color,
                    Points = new Point[]
                    {
                        new(DoubleValue(fields, 10), DoubleValue(fields, 20)),
                        new(DoubleValue(fields, 11), DoubleValue(fields, 21)),
                    },
                };
            case "POINT":
                return new DxfEntity
                {
                    Type = "POINT",
                    Layer = layer,
                    Color = color,
                    Points = new Point[] { new(DoubleValue(fields, 10), DoubleValue(fields, 20)) },
                };
            case "LWPOLYLINE":
            {
                // Köşe başına başlangıç (40) ve bitiş (41) genişliği; hiçbiri yoksa sabit genişlik (43) bütün kenarlarındır.
                var vertices = new List<(Point, double)>();
                var widths = new List<(double Start, double End)>();
                var varying = false;
                double? x = null;
                foreach (var (code, value) in fields)
                {
                    if (code == 10)
                    {
                        x = ParseDouble(value);
                    }
                    else if (code == 20 && x is { } xv)
                    {
                        vertices.Add((new Point(xv, ParseDouble(value)), 0));
                        widths.Add((0, 0));
                        x = null;
                    }
                    else if (code == 42 && vertices.Count > 0)
                    {
                        vertices[^1] = (vertices[^1].Item1, ParseDouble(value));
                    }
                    else if (code is 40 or 41 && vertices.Count > 0)
                    {
                        var w = Math.Max(0, ParseDouble(value));
                        widths[^1] = code == 40 ? (w, widths[^1].End) : (widths[^1].Start, w);
                        varying |= w > 0;
                    }
                }
                if (!varying && DoubleValueOrNull(fields, 43) is double constant and > 0)
                {
                    for (var i = 0; i < widths.Count; i++)
                    {
                        widths[i] = (constant, constant);
                    }
                }

                var isClosed = ((IntValueOrNull(fields, 70) ?? 0) & 1) != 0;
                var (points, polylineWidths) = Polyline(vertices, widths, isClosed);
                v = new DxfEntity
                {
                    Type = "LWPOLYLINE",
                    Layer = layer,
                    Color = color,
                    Points = points,
                    IsClosed = isClosed,
                    Widths = polylineWidths,
                };
                break;
            }
            case "POLYLINE":
            {
                // Eski tip çoklu çizgi: ardından VERTEX varlıkları ve SEQEND gelir.
                var flags = IntValueOrNull(fields, 70) ?? 0;
                ocs = (flags & (8 | 16 | 64)) == 0; // 3B çizgi ve ağlar dünya koordinatındadır
                // Köşe genişlikleri (40/41) yoksa çizginin varsayılanları (başlıktaki 40/41) geçerlidir; 3B çizgi ve
                // ağların genişliği yoktur.
                double defaultStart = DoubleValue(fields, 40),
                    defaultEnd = DoubleValue(fields, 41);
                var vertices = new List<(Point, double)>();
                var widths = new List<(double Start, double End)>();
                while (!reader.AtEnd && reader.Code == 0 && reader.Value == "VERTEX")
                {
                    reader.ReadFields(d.Vertex);
                    // Çokyüzlü ağın yüz kayıtlarının (bayrak 128, 64 değil) koordinatı yoktur.
                    var vb = IntValueOrNull(d.Vertex, 70) ?? 0;
                    if ((vb & 128) != 0 && (vb & 64) == 0)
                    {
                        continue;
                    }

                    vertices.Add(
                        (new Point(DoubleValue(d.Vertex, 10), DoubleValue(d.Vertex, 20)), DoubleValue(d.Vertex, 42))
                    );
                    widths.Add(
                        (
                            Math.Max(0, DoubleValueOrNull(d.Vertex, 40) ?? defaultStart),
                            Math.Max(0, DoubleValueOrNull(d.Vertex, 41) ?? defaultEnd)
                        )
                    );
                }
                if (!reader.AtEnd && reader.Code == 0 && reader.Value == "SEQEND")
                {
                    reader.ReadFields(d.Vertex);
                }

                var isClosed = (flags & 1) != 0;
                var (points, polylineWidths) = Polyline(vertices, ocs ? widths : null, isClosed);
                v = new DxfEntity
                {
                    Type = "POLYLINE",
                    Layer = layer,
                    Color = color,
                    Points = points,
                    IsClosed = isClosed,
                    Widths = polylineWidths,
                };
                break;
            }
            case "CIRCLE":
                v = new DxfEntity
                {
                    Type = "CIRCLE",
                    Layer = layer,
                    Color = color,
                    Points = new Point[] { new(DoubleValue(fields, 10), DoubleValue(fields, 20)) },
                    Radius = DoubleValue(fields, 40),
                };
                break;
            case "ARC":
                v = new DxfEntity
                {
                    Type = "ARC",
                    Layer = layer,
                    Color = color,
                    Points = new Point[] { new(DoubleValue(fields, 10), DoubleValue(fields, 20)) },
                    Radius = DoubleValue(fields, 40),
                    StartAngle = DoubleValue(fields, 50),
                    EndAngle = DoubleValue(fields, 51),
                };
                break;
            case "ELLIPSE":
                // Merkez ve büyük eksen dünya koordinatındadır; 41/42 parametre açısıdır (radyan).
                return Ellipse(layer, color, fields);
            case "SPLINE":
                // Kontrol ve uydurma noktaları dünya koordinatındadır (OCS dönüşümü uygulanmaz).
                return Spline(layer, color, fields);
            case "TEXT":
            case "MTEXT":
            case "ATTRIB":
            {
                if (type == "ATTRIB" && ((IntValueOrNull(fields, 70) ?? 0) & 1) != 0)
                {
                    return Ignored; // görünmez öznitelik
                }
                // MTEXT'in "101 Embedded Object" bölümü (sütun ve yerleşim verisi) kodları yineler: orada 10 yön, 11/21
                // konumdur. Okunursa konum yön sanılır ve yazı eğik çizilir; bu yüzden yalnız 101'den önceki kodlar okunur.
                var own =
                    type == "MTEXT" && fields.FindIndex(c => c.Code == 101) is > 0 and var cut
                        ? fields.GetRange(0, cut)
                        : fields;
                var text =
                    string.Concat(own.Where(c => c.Code == 3).Select(c => c.Value)) + (StringValue(own, 1) ?? "");
                // Açı derecedir (MTEXT'te başvuru belgesi radyan dese de AutoCAD derece yazar); MTEXT'in 11/21 yön
                // vektörü varsa önceliklidir ve konumu dünya koordinatındadır.
                double? angle =
                    type == "MTEXT" && DoubleValueOrNull(own, 11) is { } yx
                        ? Math.Atan2(DoubleValue(own, 21), yx) * 180 / Math.PI
                        : DoubleValueOrNull(own, 50);
                // TEXT/ATTRIB genişlik çarpanı kendi kaydındadır (oluşturulurken stilden kopyalanır); MTEXT stilinkini
                // kullanır, yazının başındaki biçim kodları onu, yüksekliği ve yazı tipini değiştirebilir.
                // Oluşturma bayrakları (71; MTEXT'te bağlantı noktasıdır): 2 ters, 4 baş aşağı. Baş aşağı yazı 180°
                // döndürülmüş ters yazıdır; ikisi birden 180° döndürülmüş düz yazıdır.
                var generation = type == "MTEXT" ? 0 : IntValueOrNull(own, 71) ?? 0;
                var backward = (generation & 2) != 0;
                if ((generation & 4) != 0)
                {
                    (angle, backward) = (((angle ?? 0) + 180) % 360, !backward);
                }

                var style = d.Styles.GetValueOrDefault(StringValue(own, 7) ?? "Standard");
                var (height, widthFactor, font) =
                    type == "MTEXT"
                        ? MTextFormat(text, DoubleValue(own, 40), style?.Width ?? 1, style?.Font)
                        : (DoubleValue(own, 40), DoubleValueOrNull(own, 41) ?? 1, style?.Font);
                var attachment = Math.Clamp(IntValueOrNull(own, 71) ?? 1, 1, 9);
                var (alignment, paragraphs) =
                    type == "MTEXT" ? ParagraphFormat(text, attachment, DoubleValue(own, 40)) : (null, null);
                var whole = RunFormat.Of(height, widthFactor, font, d);
                var (plain, spans) = RichText(
                    d.Decode(text),
                    type == "MTEXT" ? RunFormat.Of(DoubleValue(own, 40), style?.Width ?? 1, style?.Font, d) : whole,
                    whole,
                    color,
                    d
                );
                v = new DxfEntity
                {
                    Type = type == "MTEXT" ? "MTEXT" : "TEXT",
                    Layer = layer,
                    Color = color,
                    Points = new Point[] { new(DoubleValue(own, 10), DoubleValue(own, 20)) },
                    Text = plain,
                    Spans = spans,
                    Height = height,
                    Angle = angle == 0 ? null : angle,
                    Attachment = type == "MTEXT" ? attachment : null,
                    Alignment = d.Alignment(alignment),
                    Paragraphs = paragraphs,
                    Width = type == "MTEXT" && DoubleValue(own, 41) is > 0 and var width ? width : null,
                    WidthFactor = WidthFactor(widthFactor),
                    Font = d.FontName(font?.Family),
                    Bold = font?.Bold ?? false,
                    Italic = font?.Italic ?? false,
                    Backward = backward,
                };
                ocs = type != "MTEXT";
                break;
            }
            case "SOLID":
            case "TRACE":
            {
                // Köşe sırası 1-2-4-3'tür; üçgende 4. köşe 3. ile aynıdır.
                var p3 = new Point(DoubleValue(fields, 12), DoubleValue(fields, 22));
                var p4 = DoubleValueOrNull(fields, 13) is { } x4 ? new Point(x4, DoubleValue(fields, 23)) : p3;
                v = new DxfEntity
                {
                    Type = "SOLID",
                    Layer = layer,
                    Color = color,
                    Pattern = "SOLID",
                    Points = new Point[]
                    {
                        new(DoubleValue(fields, 10), DoubleValue(fields, 20)),
                        new(DoubleValue(fields, 11), DoubleValue(fields, 21)),
                        p4,
                        p3,
                    },
                };
                break;
            }
            case "HATCH":
                v = ParseHatch(layer, color, fields);
                if (v is null)
                {
                    return null;
                }

                break;
            case "WIPEOUT":
                // Konum ve u/v vektörleri dünya koordinatındadır (OCS dönüşümü uygulanmaz).
                return Wipeout(layer, color, fields) ?? Ignored;
            case "MULTILEADER":
            case "MLEADER":
                return MLeader(layer, color, fields, d) is { Items.Count: > 0 } leader ? leader : Ignored;
            case "INSERT":
            {
                var name = StringValue(fields, 2);
                if (string.IsNullOrEmpty(name))
                {
                    return null;
                }

                var r = new BlockReference(
                    name,
                    layer,
                    color,
                    new Point(DoubleValue(fields, 10), DoubleValue(fields, 20)),
                    DoubleValueOrNull(fields, 41) ?? 1,
                    DoubleValueOrNull(fields, 42) ?? 1,
                    DoubleValue(fields, 50),
                    Math.Max(1, IntValueOrNull(fields, 70) ?? 1),
                    Math.Max(1, IntValueOrNull(fields, 71) ?? 1),
                    DoubleValue(fields, 44),
                    DoubleValue(fields, 45),
                    DoubleValueOrNull(fields, 230) < 0,
                    IsDimension: false
                );
                // Öznitelikler (ATTRIB) referanstan sonra ayrı kayıtlar olarak gelir ve SEQEND ile biter; referansla aynı
                // koordinat sisteminde (dünya ya da üst blok) oldukları için çağıran döngü onları ayrı yazılar olarak okur.
                return r;
            }
            case "DIMENSION":
            case "ARC_DIMENSION":
            case "LARGE_RADIAL_DIMENSION":
            {
                // Ölçünün çizilmiş hâli adsız bir bloktadır (*D…, 2), dünya koordinatında. Yay uzunluğu (ARC_DIMENSION)
                // ve kırık yarıçap (LARGE_RADIAL_DIMENSION) ölçüleri de aynı biçimde yazılır.
                var name = StringValue(fields, 2);
                return string.IsNullOrEmpty(name)
                    ? null
                    : new BlockReference(
                        name,
                        layer,
                        color,
                        default,
                        1,
                        1,
                        0,
                        1,
                        1,
                        0,
                        0,
                        MirroredOcs: false,
                        IsDimension: true
                    );
            }
            case "ACAD_TABLE":
                return Table(layer, color, fields, d);
            case "REGION":
            case "3DSOLID":
            case "BODY":
            {
                // AutoCAD 2013 ve sonrası geometriyi ACDSDATA bölümüne (ikili SAB) yazar; daha eskileri kaydın içine, 1 ve
                // 3 kodlu satırlarda şifreli SAT metni olarak. İkisi de nesnenin tanıtıcısıyla eşlenip Build'de açılır.
                if (StringValue(fields, 5) is not { } handle)
                {
                    return null;
                }

                var key = HandleValue(handle);
                if (DxfAcis.SatText(d.RawText) is { } sat && DxfAcis.EdgesFromSat(sat) is { } edges)
                {
                    d.ModelerEdges[key] = edges;
                }

                return new ModelerRef(key, layer, color);
            }
            case "LEADER":
                return Leader(layer, color, fields, d);
            case "OLE2FRAME":
                return Ole(layer, color, fields, d);
            case "VIEWPORT":
            {
                // Görünüm merkezi (12/22) görüntü koordinat sistemindedir: başlangıcı hedef noktası (17/27), eksenleri
                // görünüm dönüşü (51) kadar ters döndürülmüş. Bayrak 0x20000 pencere kapalı, 0x10000 kırpma sınırı (340) var.
                var twist = DoubleValue(fields, 51);
                var radians = -twist * Math.PI / 180;
                var (vx, vy) = (DoubleValue(fields, 12), DoubleValue(fields, 22));
                var viewCenter = new Point(
                    DoubleValue(fields, 17) + vx * Math.Cos(radians) - vy * Math.Sin(radians),
                    DoubleValue(fields, 27) + vx * Math.Sin(radians) + vy * Math.Cos(radians)
                );
                var flags = IntValueOrNull(fields, 90) ?? 0;
                return new ViewportRef(
                    layer,
                    color,
                    IntValueOrNull(fields, 69) ?? 0,
                    new Point(DoubleValue(fields, 10), DoubleValue(fields, 20)),
                    DoubleValue(fields, 40),
                    DoubleValue(fields, 41),
                    viewCenter,
                    DoubleValue(fields, 45),
                    twist,
                    Off: (flags & 0x20000) != 0,
                    fields.Where(f => f.Code == 341).Select(f => f.Value).ToArray(),
                    (flags & 0x10000) != 0 ? HandleValue(StringValue(fields, 340)) : 0
                );
            }
            case "VERTEX":
            case "SEQEND":
            case "ATTDEF":
                return Ignored;
            default:
                return null;
        }
        return ocs && DoubleValueOrNull(fields, 230) < 0 ? Transform(v, DxfTransform.MirrorX) : v;
    }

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

    /// <summary>
    /// WIPEOUT: arkasında kalanı (çizim sırasında kendinden önce gelenleri) arka plan rengiyle örten çokgen. Bir görüntü
    /// gibi tanımlanır: konum (10) sol alt köşe, u/v (11, 12) bir pikselin kenarları, boyut (13/23) piksel sayısı
    /// (örtüde 1×1). Kırpma sınırı (14/24) piksel koordinatındadır: piksel merkezleri 0…n−1, y aşağı doğru; 71 = 1 ise
    /// iki karşı köşe, 2 ise çokgendir. Kırpma kapalıysa (280 = 0) görüntünün tamamı örtülür.
    /// </summary>
    private static DxfEntity? Wipeout(string layer, int? color, List<(int Code, string Value)> fields)
    {
        var origin = new Point(DoubleValue(fields, 10), DoubleValue(fields, 20));
        var u = new Point(DoubleValue(fields, 11), DoubleValue(fields, 21));
        var v = new Point(DoubleValue(fields, 12), DoubleValue(fields, 22));
        double columns = DoubleValueOrNull(fields, 13) ?? 1,
            rows = DoubleValueOrNull(fields, 23) ?? 1;

        var boundary = new List<Point>();
        double? x = null;
        foreach (var (code, value) in fields)
        {
            if (code == 14)
            {
                x = ParseDouble(value);
            }
            else if (code == 24 && x is { } bx)
            {
                boundary.Add(new Point(bx, ParseDouble(value)));
                x = null;
            }
        }
        if ((IntValueOrNull(fields, 280) ?? 1) == 0 || boundary.Count < 2)
        {
            boundary = [new(-0.5, -0.5), new(columns - 0.5, rows - 0.5)];
        }

        if (boundary.Count == 2)
        {
            var (a, b) = (boundary[0], boundary[1]);
            boundary = [a, new(b.X, a.Y), b, new(a.X, b.Y)];
        }
        if (boundary.Count > 3 && boundary[0] == boundary[^1])
        {
            boundary.RemoveAt(boundary.Count - 1);
        }

        if (boundary.Count < 3)
        {
            return null;
        }

        return new DxfEntity
        {
            Type = "WIPEOUT",
            Layer = layer,
            Color = color,
            IsClosed = true,
            Points = boundary
                .Select(p =>
                {
                    double s = p.X + 0.5,
                        t = rows - 0.5 - p.Y;
                    return new Point(origin.X + u.X * s + v.X * t, origin.Y + u.Y * s + v.Y * t);
                })
                .ToArray(),
        };
    }

    /// <summary>
    /// AutoCAD tablosu (ACAD_TABLE): çizilmiş hâli (hücre çizgileri, dolgular, yazılar) adsız bir bloktadır (*T…, 2),
    /// tablonun koordinatlarında; blok ekleme noktasına (10) taşınır. Tablonun yönü (11, yatay yön vektörü) döndürülmüş
    /// tabloda bloğun içine işlenmiş olabilir: bloktaki yazılar yatay duruyorsa blok yön kadar döndürülür, yön açısında
    /// duruyorsa (ya da yazı yoksa) yalnızca taşınır. Hücre verisi (yazılar, biçimler) okunmaz; blok yoksa tablo
    /// gösterilemeyen sayılır.
    /// </summary>
    private static BlockReference? Table(string layer, int? color, List<(int Code, string Value)> fields, ParserState d)
    {
        var name = StringValue(fields, 2);
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var direction = Math.Atan2(DoubleValue(fields, 21), DoubleValueOrNull(fields, 11) ?? 1) * 180 / Math.PI;
        static double Difference(double a, double b) => Math.Abs(Math.IEEERemainder(a - b, 360));
        var angle = 0.0;
        // BLOCKS bölümü ENTITIES'ten önce gelir; blok henüz okunmamışsa (iç içe tablo) yalnızca taşınır.
        if (Difference(direction, 0) > 1e-6 && d.Blocks.TryGetValue(name, out var block))
        {
            var texts = block
                .Items.OfType<DxfEntity>()
                .Where(v => v.Type is "TEXT" or "MTEXT")
                .Select(v => v.Angle ?? 0)
                .ToList();
            int level = texts.Count(a => Difference(a, 0) < 0.01),
                turned = texts.Count(a => Difference(a, direction) < 0.01);
            if (level > turned)
            {
                angle = direction;
            }
        }
        return new BlockReference(
            name,
            layer,
            color,
            new Point(DoubleValue(fields, 10), DoubleValue(fields, 20)),
            1,
            1,
            angle,
            1,
            1,
            0,
            0,
            MirroredOcs: false,
            IsDimension: false
        );
    }

    /// <summary>
    /// OLE nesnesi (OLE2FRAME): çerçevesi (10/20 sol üst, 11/21 sağ alt köşe) ve ikili verisi (310 satırları, onaltılık).
    /// Veri, dört köşeyi (sol üst, sağ üst, sağ alt, sol alt) taşıyan 128 baytlık bir başlıkla başlayan OLE bileşik
    /// belgesidir; önizleme resmi <see cref="DxfOle"/> ile varlıklara açılır. Resim okunamazsa çerçeve ve nesnenin türünü
    /// (3, ör. "Microsoft Excel Çalışma Sayfası") yazan bir etiket çizilir. Konumu olmayan (verisiz) kayıt çizilmez.
    /// </summary>
    private static object Ole(string layer, int? color, List<(int Code, string Value)> fields, ParserState d)
    {
        if (DoubleValueOrNull(fields, 10) is not { } left || DoubleValueOrNull(fields, 11) is not { } right)
        {
            return Ignored;
        }

        var upperLeft = new Point(left, DoubleValue(fields, 20));
        var lowerRight = new Point(right, DoubleValue(fields, 21));
        var (upperRight, lowerLeft) = (new Point(lowerRight.X, upperLeft.Y), new Point(upperLeft.X, lowerRight.Y));
        static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        byte[] data;
        try
        {
            data = Convert.FromHexString(string.Concat(fields.Where(f => f.Code == 310).Select(f => f.Value)));
        }
        catch (FormatException)
        {
            data = [];
        }
        // Başlıktaki köşeler (2 bayttan sonra x, y, z) döndürülmüş çerçeveyi de verir; kaydınkilerle uyuşmazsa kullanılmaz.
        if (data.Length >= 98)
        {
            Point Corner(int i) =>
                new(BitConverter.ToDouble(data, 2 + 24 * i), BitConverter.ToDouble(data, 10 + 24 * i));
            var tolerance = 1e-6 * Math.Max(Distance(upperLeft, lowerRight), 1);
            if (Distance(Corner(0), upperLeft) < tolerance && Distance(Corner(2), lowerRight) < tolerance)
            {
                (upperRight, lowerLeft) = (Corner(1), Corner(3));
            }
        }
        if (
            data.Length > 0
            && DxfOle.Picture(data, upperLeft, upperRight, lowerLeft, layer, f => d.FontName(f, decoded: true))
                is { } parts
        )
        {
            return new Compound(parts);
        }

        var description = StringValue(fields, 3) is { Length: > 0 } s ? d.Decode(s) : null;
        var label = description is null ? "OLE nesnesi" : $"OLE nesnesi: {description}";
        double width = Distance(upperLeft, upperRight),
            height = Distance(upperLeft, lowerLeft);
        var angle = Math.Atan2(upperRight.Y - upperLeft.Y, upperRight.X - upperLeft.X) * 180 / Math.PI;
        return new Compound([
            new DxfEntity
            {
                Type = "LWPOLYLINE",
                Layer = layer,
                Color = color,
                IsClosed = true,
                Points =
                [
                    upperLeft,
                    upperRight,
                    new Point(upperRight.X + lowerLeft.X - upperLeft.X, upperRight.Y + lowerLeft.Y - upperLeft.Y),
                    lowerLeft,
                ],
            },
            new DxfEntity
            {
                Type = "MTEXT",
                Layer = layer,
                Color = color,
                Text = label,
                Attachment = 5,
                Points = [new Point((upperRight.X + lowerLeft.X) / 2, (upperRight.Y + lowerLeft.Y) / 2)],
                Height = Math.Min(height * 0.08, 0.9 * width / (0.6 * label.Length)),
                Angle = Math.Abs(angle) < 1e-9 ? null : angle,
            },
        ]);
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
    /// MULTILEADER (çoklu öncü): "CONTEXT_DATA{ … }" içinde içerik (yazı ya da blok) ve "LEADER{ … LEADER_LINE{ … } … }"
    /// öncüleri; bölüm dışındaki alanlar stilin (ya da nesnenin) özellikleridir: 170 çizgi tipi (0 görünmez), 172 içerik
    /// türü (1 blok, 2 yazı), 291 kırık açık, 342 ok bloğu, 42 ok boyu, 91/92 çizgi/yazı rengi. Aynı kodlar bölümlere
    /// göre başka anlam taşıdığından alanlar sırayla, bulunulan bölüm izlenerek okunur. Bağlam verisindeki boyutlar
    /// (yazı yüksekliği 41, ok boyu 140) ölçeklenmiş hâliyledir.
    /// <para>
    /// Her öncü çizgisi: noktaları (ilki ok ucu) → son öncü noktası; ardından son noktadan kırık yönünde kırık uzunluğu
    /// kadar yatay bir çizgi. Ok varsayılan olarak dolu üçgendir (boy × boy/3); özel ok (ör. _Dot) bloğu ok boyu ölçeğinde,
    /// ucu öncü yönüne bakacak şekilde eklenir. Yazı, bağlantı noktasıyla birlikte MTEXT olarak çıkar.
    /// </para>
    /// </summary>
    private static Compound? MLeader(string layer, int? color, List<(int Code, string Value)> fields, ParserState d)
    {
        const int Top = 0,
            Context = 1,
            Leader = 2,
            Line = 3;
        var section = Top;
        var xs = new double[7]; // bekleyen X koordinatları (kod 10–16)
        string? text = null,
            textStyle = null,
            styleTextStyle = null,
            arrowHandle = null,
            blockHandle = null,
            styleBlockHandle = null;
        Point? textAt = null,
            blockAt = null;
        Point textDirection = default;
        double textHeight = 0,
            textRotation = 0,
            textWidth = 0,
            arrowSize = 0,
            styleArrowSize = 0,
            blockScaleX = 1,
            blockScaleY = double.NaN,
            blockRotation = 0;
        int attachment = 1,
            leaderType = 1,
            contentType = -1;
        int? textColor = null,
            styleTextColor = null,
            lineColor = null,
            blockColor = null;
        var dogleg = true;
        var leaders = new List<LeaderData>();
        LeaderData? leader = null;
        List<Point>? line = null;

        foreach (var (code, value) in fields)
        {
            if (code is >= 10 and <= 16)
            {
                xs[code - 10] = ParseDouble(value);
            }

            Point? p = code is >= 20 and <= 26 ? new Point(xs[code - 20], ParseDouble(value)) : null;
            switch (section)
            {
                case Top:
                    switch (code)
                    {
                        case 300:
                            section = Context;
                            break;
                        case 170:
                            leaderType = ParseInt(value);
                            break;
                        case 172:
                            contentType = ParseInt(value);
                            break;
                        case 291:
                            dogleg = ParseInt(value) != 0;
                            break;
                        case 342:
                            arrowHandle = value;
                            break;
                        case 42:
                            styleArrowSize = ParseDouble(value);
                            break;
                        case 91:
                            lineColor = ParseInt(value);
                            break;
                        case 92:
                            styleTextColor = ParseInt(value);
                            break;
                        case 344:
                            styleBlockHandle = value;
                            break;
                        case 343:
                            styleTextStyle = value;
                            break;
                    }
                    break;
                case Context:
                    switch (code)
                    {
                        case 301:
                            section = Top;
                            break;
                        case 302:
                            leaders.Add(leader = new LeaderData());
                            section = Leader;
                            break;
                        case 304:
                            text = value;
                            break;
                        case 340:
                            textStyle = value;
                            break;
                        case 41:
                            textHeight = ParseDouble(value);
                            break;
                        case 43:
                            textWidth = ParseDouble(value);
                            break;
                        case 140:
                            arrowSize = ParseDouble(value);
                            break;
                        case 42:
                            textRotation = ParseDouble(value);
                            break; // radyan
                        case 171:
                            attachment = ParseInt(value);
                            break;
                        case 90:
                            textColor = ParseInt(value);
                            break;
                        case 341:
                            blockHandle = value;
                            break;
                        case 16:
                            blockScaleX = ParseDouble(value);
                            break;
                        case 26:
                            blockScaleY = ParseDouble(value);
                            break;
                        case 46:
                            blockRotation = ParseDouble(value);
                            break; // radyan
                        case 93:
                            blockColor = ParseInt(value);
                            break;
                        case 22:
                            textAt = p;
                            break;
                        case 23:
                            textDirection = p!.Value;
                            break;
                        case 25:
                            blockAt = p;
                            break;
                    }
                    break;
                case Leader:
                    if (code == 303)
                    {
                        section = Context;
                    }
                    else if (code == 304 && value == "LEADER_LINE{")
                    {
                        leader!.Lines.Add(line = []);
                        section = Line;
                    }
                    else if (code == 20)
                    {
                        leader!.Last = p;
                    }
                    else if (code == 21)
                    {
                        leader!.Dogleg = p!.Value;
                    }
                    else if (code == 40)
                    {
                        leader!.DoglegLength = ParseDouble(value);
                    }

                    break;
                case Line:
                    if (code == 305)
                    {
                        section = Leader;
                    }
                    else if (code == 20)
                    {
                        line!.Add(p!.Value);
                    }

                    break;
            }
        }

        var items = new List<object>();
        if (leaderType != 0)
        {
            var size = arrowSize > 0 ? arrowSize : styleArrowSize;
            var stroke = ComponentColor(lineColor, color);
            var arrowBlock =
                arrowHandle is not null && d.BlockNames.TryGetValue(arrowHandle, out var arrowName) ? arrowName : null;
            foreach (var l in leaders)
            {
                foreach (var vertices in l.Lines)
                {
                    var n = new List<Point>(vertices);
                    if (l.Last is { } last)
                    {
                        n.Add(last);
                    }

                    n = n.Where((k, i) => i == 0 || k != n[i - 1]).ToList();
                    if (n.Count < 2)
                    {
                        continue;
                    }

                    items.Add(
                        new DxfEntity
                        {
                            Type = "LEADER",
                            Layer = layer,
                            Color = stroke,
                            Points = n.ToArray(),
                        }
                    );
                    if (size > 0)
                    {
                        items.Add(Arrowhead(n[0], n[1], size, arrowBlock, layer, stroke));
                    }
                }
                var length = Math.Sqrt(l.Dogleg.X * l.Dogleg.X + l.Dogleg.Y * l.Dogleg.Y);
                if (dogleg && l.Last is { } start && l.DoglegLength > 0 && length > 0)
                {
                    var end = new Point(
                        start.X + l.Dogleg.X / length * l.DoglegLength,
                        start.Y + l.Dogleg.Y / length * l.DoglegLength
                    );
                    items.Add(
                        new DxfEntity
                        {
                            Type = "LEADER",
                            Layer = layer,
                            Color = stroke,
                            Points = new[] { start, end },
                        }
                    );
                }
            }
        }

        var block = blockHandle ?? styleBlockHandle;
        if (
            contentType == 1
            && blockAt is { } at
            && block is not null
            && d.BlockNames.TryGetValue(block, out var blockName)
        )
        {
            items.Add(
                new BlockReference(
                    blockName,
                    layer,
                    ComponentColor(blockColor, color),
                    at,
                    blockScaleX,
                    double.IsNaN(blockScaleY) ? blockScaleX : blockScaleY,
                    blockRotation * 180 / Math.PI,
                    1,
                    1,
                    0,
                    0,
                    MirroredOcs: false,
                    IsDimension: false
                )
            );
        }
        else if (
            contentType is not (0 or 1)
            && !string.IsNullOrWhiteSpace(text)
            && textAt is { } position
            && textHeight > 0
        )
        {
            var angle =
                textDirection != default
                    ? Math.Atan2(textDirection.Y, textDirection.X) * 180 / Math.PI
                    : textRotation * 180 / Math.PI;
            var style = d.StylesByHandle.GetValueOrDefault(textStyle ?? styleTextStyle ?? "");
            var (height, widthFactor, font) = MTextFormat(text, textHeight, style?.Width ?? 1, style?.Font);
            var (alignment, paragraphs) = ParagraphFormat(text, Math.Clamp(attachment, 1, 9), textHeight);
            var textColorIndex = ComponentColor(textColor ?? styleTextColor, color);
            var (plain, spans) = RichText(
                d.Decode(text),
                RunFormat.Of(textHeight, style?.Width ?? 1, style?.Font, d),
                RunFormat.Of(height, widthFactor, font, d),
                textColorIndex,
                d
            );
            items.Add(
                new DxfEntity
                {
                    Type = "MTEXT",
                    Layer = layer,
                    Color = textColorIndex,
                    Points = new[] { position },
                    Text = plain,
                    Spans = spans,
                    Height = height,
                    Angle = Math.Abs(angle) < 1e-9 ? null : angle,
                    Attachment = Math.Clamp(attachment, 1, 9),
                    Width = textWidth > 0 ? textWidth : null,
                    Alignment = d.Alignment(alignment),
                    Paragraphs = paragraphs,
                    WidthFactor = WidthFactor(widthFactor),
                    Font = d.FontName(font?.Family),
                    Bold = font?.Bold ?? false,
                    Italic = font?.Italic ?? false,
                }
            );
        }
        return new Compound(items);
    }

    /// <summary>
    /// Eski öncü (LEADER; QLEADER da bunu çizer): köşeler (10/20, dünya koordinatında) arasında çizgi ve ilk köşede ok
    /// başı. Ok boyu ölçü stilinin DIMASZ × DIMSCALE'idir (DIMSCALE 0 ise 1); kaydın genişletilmiş verisindeki DSTYLE
    /// geçersiz kılmaları (1070 değişken kodu, ardından değeri) önceliklidir. Ok bloğu DIMLDRBLK'tır, yoksa dolu üçgen.
    /// AutoCAD ilk parça ok boyunun iki katından kısaysa oku çizmez. Eğri yol (72 = 1) köşeler arasında düz çizilir.
    /// </summary>
    private static object Leader(string layer, int? color, List<(int Code, string Value)> fields, ParserState d)
    {
        var points = new List<Point>();
        double? x = null;
        foreach (var (code, value) in fields)
        {
            if (code == 10)
            {
                x = ParseDouble(value);
            }
            else if (code == 20 && x is { } px)
            {
                points.Add(new Point(px, ParseDouble(value)));
                x = null;
            }
        }
        if (points.Count < 2)
        {
            return Ignored;
        }

        var style = d.DimStyles.GetValueOrDefault(StringValue(fields, 3) ?? "Standard");
        var (arrowSize, scale, arrow) = (style?.ArrowSize ?? 2.5, style?.Scale ?? 1, style?.LeaderArrow);
        var overrides = false;
        int? variable = null;
        foreach (var (code, value) in fields)
        {
            if (code == 1001)
            {
                overrides = false;
            }
            else if (code == 1000)
            {
                overrides = value == "DSTYLE";
            }
            else if (!overrides || code == 1002)
            {
                continue;
            }
            else if (variable is null)
            {
                variable = code == 1070 ? ParseInt(value) : null;
            }
            else
            {
                if (variable == 41)
                {
                    arrowSize = ParseDouble(value);
                }
                else if (variable == 40)
                {
                    scale = ParseDouble(value);
                }
                else if (variable == 341)
                {
                    arrow = value;
                }

                variable = null;
            }
        }

        var items = new List<object>
        {
            new DxfEntity
            {
                Type = "LEADER",
                Layer = layer,
                Color = color,
                Points = points.ToArray(),
            },
        };
        var size = arrowSize * (scale > 0 ? scale : 1);
        double dx = points[1].X - points[0].X,
            dy = points[1].Y - points[0].Y;
        if ((IntValueOrNull(fields, 71) ?? 1) != 0 && size > 0 && Math.Sqrt(dx * dx + dy * dy) >= 2 * size)
        {
            items.Add(
                Arrowhead(
                    points[0],
                    points[1],
                    size,
                    arrow is null ? null : d.BlockNames.GetValueOrDefault(arrow),
                    layer,
                    color
                )
            );
        }

        return new Compound(items);
    }

    /// <summary>
    /// Öncü ok başı: <paramref name="tip"/> ok ucu, <paramref name="next"/> öncünün sonraki noktası. Özel ok bloğu (ucu
    /// orijinde, gövdesi -X yönünde birim boyda çizilmiş) ok boyu ölçeğinde döndürülerek eklenir; yoksa dolu üçgen.
    /// </summary>
    private static object Arrowhead(Point tip, Point next, double size, string? block, string layer, int? color)
    {
        double dx = tip.X - next.X,
            dy = tip.Y - next.Y,
            length = Math.Sqrt(dx * dx + dy * dy);
        var (ux, uy) = (dx / length, dy / length);
        if (block is not null && !block.Equals("_ClosedFilled", StringComparison.OrdinalIgnoreCase))
        {
            return new BlockReference(
                block,
                layer,
                color,
                tip,
                size,
                size,
                Math.Atan2(uy, ux) * 180 / Math.PI,
                1,
                1,
                0,
                0,
                MirroredOcs: false,
                IsDimension: false
            );
        }

        Point baseCenter = new(tip.X - ux * size, tip.Y - uy * size);
        var half = size / 6;
        return new DxfEntity
        {
            Type = "SOLID",
            Layer = layer,
            Color = color,
            Pattern = "SOLID",
            Points = new[]
            {
                tip,
                new Point(baseCenter.X - uy * half, baseCenter.Y + ux * half),
                new Point(baseCenter.X + uy * half, baseCenter.Y - ux * half),
            },
        };
    }

    /// <summary>
    /// MULTILEADER parça rengi (AcCmColor ham değeri, üst bayt yöntemi): 0xC0 katmanın rengi, 0xC1 nesnenin rengi
    /// (BYBLOCK), 0xC2 gerçek renk (alt 24 bit 0xRRGGBB), 0xC3 ACI dizini.
    /// </summary>
    private static int? ComponentColor(int? raw, int? entityColor) =>
        raw is not { } c
            ? entityColor
            : ((uint)c >> 24) switch
            {
                0xC0 => null,
                0xC2 => DxfColor.FromRgb(c),
                0xC3 when (c & 0xFF) is > 0 and < 256 => c & 0xFF,
                _ => entityColor,
            };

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

    /// <summary>
    /// Varlığı afin dönüşümle taşır. Çember ve yaylar dönüşüm benzerlik ise korunur (aynada yay yönü ters döner),
    /// değilse elips olarak parçalanır. Yazının konumu, açısı ve yüksekliği dönüştürülür.
    /// </summary>
    private static DxfEntity Transform(DxfEntity v, DxfTransform t)
    {
        switch (v.Type)
        {
            case "CIRCLE" or "ARC" when v.Radius is { } r && v.Points.Count > 0:
            {
                var m = v.Points[0];
                double a1 = v.Type == "CIRCLE" ? 0 : v.StartAngle ?? 0,
                    a2 = v.Type == "CIRCLE" ? 360 : v.EndAngle ?? 360;
                if (t.IsSimilarity)
                {
                    if (v.Type == "CIRCLE")
                    {
                        return v with
                        {
                            Points = new[] { t.Apply(m) },
                            Radius = r * Math.Sqrt(Math.Abs(t.Determinant)),
                        };
                    }

                    double y1 = DirectionAngle(t, a1),
                        y2 = DirectionAngle(t, a2);
                    return v with
                    {
                        Points = new[] { t.Apply(m) },
                        Radius = r * Math.Sqrt(Math.Abs(t.Determinant)),
                        StartAngle = t.Determinant < 0 ? y2 : y1,
                        EndAngle = t.Determinant < 0 ? y1 : y2,
                    };
                }
                var sweep = a2 - a1;
                while (sweep <= 0)
                {
                    sweep += 360;
                }

                var n = new List<Point>();
                var full = v.Type == "CIRCLE";
                DxfGeometry.AddArc(
                    n,
                    m,
                    new Point(r, 0),
                    new Point(0, r),
                    a1 * Math.PI / 180,
                    sweep * Math.PI / 180,
                    includeEnd: !full
                );
                return v with
                {
                    Type = "ELLIPSE",
                    Points = n.Select(t.Apply).ToArray(),
                    IsClosed = full,
                    Radius = null,
                    StartAngle = null,
                    EndAngle = null,
                };
            }
            case "TEXT" or "MTEXT" when v.Points.Count > 0:
            {
                var radians = (v.Angle ?? 0) * Math.PI / 180;
                var up = t.Direction(-Math.Sin(radians), Math.Cos(radians));
                var along = t.Direction(Math.Cos(radians), Math.Sin(radians));
                var angle = DirectionAngle(t, v.Angle ?? 0);
                // Aynalayan dönüşüm (negatif ölçek, -Z uzama yönü) harfleri de aynalar: yazı ters çevrilir. Ters yazının
                // harfleri açının tersine dizildiğinden açı 180° döner; harfler yine dönüşmüş yönde akar.
                var mirrored = t.Determinant < 0;
                if (mirrored)
                {
                    angle = (angle + 180) % 360;
                }

                double upScale = Math.Sqrt(up.X * up.X + up.Y * up.Y),
                    alongScale = Math.Sqrt(along.X * along.X + along.Y * along.Y);
                return v with
                {
                    Points = new[] { t.Apply(v.Points[0]) },
                    Height = v.Height * upScale,
                    Width = v.Width * alongScale,
                    Paragraphs = ScaleParagraphs(v.Paragraphs, alongScale),
                    Spans = ScaleSpans(v.Spans, upScale, upScale > 0 ? alongScale / upScale : 1),
                    // Eşit olmayan ölçek (ör. X 2, Y 1) harfleri yazı yönünde genişletir ya da daraltır.
                    WidthFactor =
                        upScale > 0 ? WidthFactor((v.WidthFactor ?? 1) * alongScale / upScale) : v.WidthFactor,
                    Angle = Math.Abs(angle) < 1e-9 ? null : angle,
                    Backward = v.Backward != mirrored,
                };
            }
            default:
            {
                // Genişlik dönüşümün ortalama ölçeğiyle büyür (eşit olmayan ölçekte yaklaşık).
                var k = Math.Sqrt(Math.Abs(t.Determinant));
                return v with
                {
                    Points = v.Points.Select(t.Apply).ToArray(),
                    Widths =
                        v.Widths is null || Math.Abs(k - 1) < 1e-12 ? v.Widths : v.Widths.Select(w => w * k).ToArray(),
                    PatternLines = v.PatternLines?.Select(l => TransformHatchLine(l, t)).ToArray(),
                    // Degradenin yönü vektör olarak döner; aynalayan dönüşüm "yukarı" yönünü de aynalar.
                    Gradient = v.Gradient is { } g
                        ? g with
                        {
                            Angle = DirectionAngle(t, g.Angle),
                            Mirrored = g.Mirrored != t.Determinant < 0,
                        }
                        : null,
                };
            }
        }
    }

    /// <summary>
    /// Desen çizgi ailesinin dönüşümü: başlangıç noktası nokta, yön ve kaydırma vektör olarak dönüşür; kesikler yönün
    /// uzama oranıyla büyür (eşit olmayan ölçek ve aynalamada da aile paralel çizgiler olarak kalır).
    /// </summary>
    private static DxfHatchLine TransformHatchLine(DxfHatchLine l, DxfTransform t)
    {
        var radians = l.Angle * Math.PI / 180;
        var d = t.Direction(Math.Cos(radians), Math.Sin(radians));
        var k = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        return new DxfHatchLine(
            Math.Atan2(d.Y, d.X) * 180 / Math.PI,
            t.Apply(l.Base),
            t.Direction(l.Offset.X, l.Offset.Y),
            Math.Abs(k - 1) < 1e-12 ? l.Dashes : l.Dashes.Select(x => x * k).ToArray()
        );
    }

    /// <summary>Paragraf girinti ve durakları yazı yönündeki ölçekle; aynı biçimi paylaşan paragraflar paylaşmaya devam eder.</summary>
    private static IReadOnlyList<DxfParagraph>? ScaleParagraphs(IReadOnlyList<DxfParagraph>? paragraphs, double k)
    {
        if (paragraphs is null || Math.Abs(k - 1) < 1e-12)
        {
            return paragraphs;
        }

        var result = new DxfParagraph[paragraphs.Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] =
                i > 0 && ReferenceEquals(paragraphs[i], paragraphs[i - 1]) ? result[i - 1] : paragraphs[i].Scale(k);
        }

        return result;
    }

    /// <summary>Bölüm yükseklikleri yazının yukarı yönündeki ölçekle, genişlik çarpanları iki yönün oranıyla.</summary>
    private static IReadOnlyList<DxfTextSpan>? ScaleSpans(
        IReadOnlyList<DxfTextSpan>? spans,
        double height,
        double width
    )
    {
        if (spans is null || Math.Abs(height - 1) < 1e-12 && Math.Abs(width - 1) < 1e-12)
        {
            return spans;
        }

        return spans.Select(s => s with { Height = s.Height * height, WidthFactor = s.WidthFactor * width }).ToArray();
    }

    /// <summary>Derece cinsinden yönün dönüşümden sonraki açısı (0–360).</summary>
    private static double DirectionAngle(DxfTransform t, double degrees)
    {
        var radians = degrees * Math.PI / 180;
        var y = t.Direction(Math.Cos(radians), Math.Sin(radians));
        var result = Math.Atan2(y.Y, y.X) * 180 / Math.PI;
        return result < 0 ? result + 360 : result;
    }

    /// <summary>1'den farklı, pozitif genişlik çarpanı; değilse boş (varsayılan 1).</summary>
    private static double? WidthFactor(double? value) => value is > 0 and var w && Math.Abs(w - 1) > 1e-9 ? w : null;

    /// <summary>Yazı stili: genişlik çarpanı, yazı tipi ve sabit yükseklik (0: yazının kendi yüksekliği).</summary>
    private sealed record TextStyle(double Width, TextFont? Font, double Height = 0);

    /// <summary>Yazı tipi; ailesi boşsa (bilinmeyen) görüntüleyicinin varsayılanı kullanılır. Aile adı ham (çözülmemiş); SHX'te dosya adı.</summary>
    private readonly record struct TextFont(string? Family, bool Bold, bool Italic);

    /// <summary>Windows'un eski dil takma adları: "Arial Tur" = Arial'in Türkçe karakter kümesi.</summary>
    private static readonly System.Text.RegularExpressions.Regex CharsetSuffix = new(
        @"\s+(Tur|CE|Cyr|Greek|Baltic)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase
    );

    /// <summary>Stilde aile adı yoksa yazı tipi dosyasından tanınan aileler (dosya adı → aile, kalın, italik).</summary>
    private static readonly Dictionary<string, TextFont> FontFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["arial"] = new("Arial", false, false),
        ["arialbd"] = new("Arial", true, false),
        ["ariali"] = new("Arial", false, true),
        ["arialbi"] = new("Arial", true, true),
        ["arialn"] = new("Arial Narrow", false, false),
        ["arialnb"] = new("Arial Narrow", true, false),
        ["times"] = new("Times New Roman", false, false),
        ["timesbd"] = new("Times New Roman", true, false),
        ["timesi"] = new("Times New Roman", false, true),
        ["timesbi"] = new("Times New Roman", true, true),
        ["calibri"] = new("Calibri", false, false),
        ["calibrib"] = new("Calibri", true, false),
        ["verdana"] = new("Verdana", false, false),
        ["tahoma"] = new("Tahoma", false, false),
        ["cour"] = new("Courier New", false, false),
        ["gothic"] = new("Century Gothic", false, false),
        ["segoeui"] = new("Segoe UI", false, false),
        ["segoeuil"] = new("Segoe UI Light", false, false),
        ["swiss"] = new("Swis721 BT", false, false),
        ["swissb"] = new("Swis721 BT", true, false),
        ["swissc"] = new("Swis721 Cn BT", false, false),
        ["swisscb"] = new("Swis721 Cn BT", true, false),
        ["swisscl"] = new("Swis721 LtCn BT", false, false),
    };

    /// <summary>
    /// Yazı stilinin yazı tipi: AutoCAD TrueType stillerinde aile adını ve kalın/italik bayraklarını ACAD genişletilmiş
    /// verisine yazar (1000, 1071: 0x2000000 kalın, 0x1000000 italik); yoksa yazı tipi dosyasından (3) tanınır.
    /// </summary>
    private static TextFont? StyleFont(List<(int Code, string Value)> fields)
    {
        var acad = false;
        string? family = null;
        var flags = 0L;
        foreach (var (code, value) in fields)
        {
            if (code == 1001)
            {
                acad = value == "ACAD";
            }
            else if (acad && code == 1000 && family is null)
            {
                family = value;
            }
            else if (acad && code == 1071)
            {
                long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out flags);
            }
        }
        return !string.IsNullOrWhiteSpace(family)
            ? new TextFont(family, (flags & 0x2000000) != 0, (flags & 0x1000000) != 0)
            : FontFile(StringValue(fields, 3));
    }

    /// <summary>
    /// Yazı tipi dosyasının ailesi. AutoCAD'in çizgi yazı tiplerinde (SHX; uzantısız adlar da öyle aranır) aile,
    /// dosyanın küçük harfli adıdır ("romans.shx"): görüntüleyici yazı tipini sunucudan ister. Tanınmayanlarda boş.
    /// </summary>
    private static TextFont FontFile(string? file)
    {
        var name = Path.GetFileNameWithoutExtension(file?.Trim() ?? "");
        if (FontFiles.TryGetValue(name, out var known))
        {
            return known;
        }

        if (name.Length == 0)
        {
            return default;
        }
        // Bilinmeyen TrueType dosyalarının adı çoğunlukla ailenin adıdır ("MS PGothic.ttf").
        return Path.GetExtension(file!.Trim()).ToLowerInvariant() switch
        {
            ".ttf" or ".ttc" or ".otf" => new TextFont(name, false, false),
            ".shx" or "" => new TextFont(name.ToLowerInvariant() + ".shx", false, false),
            _ => default,
        };
    }

    /// <summary>Yazı tipi adı AutoCAD çizgi yazı tipi (SHX) mi.</summary>
    public static bool IsShxFont(string? font) => font?.EndsWith(".shx", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Çizimin kod sayfası ($DWGCODEPAGE): eski SHX yazı tiplerinde harfler bu kodlamadaki bayt değeriyle aranır.</summary>
    public static Encoding CodePageOf(DxfDrawing drawing) =>
        FindCodePage(drawing.Header.TryGetValue("$DWGCODEPAGE", out var k) && k.Count > 0 ? k[0].Value : null);

    /// <summary>
    /// MTEXT'in yüksekliği, genişlik çarpanı ve yazı tipi: yazının başındaki biçim kodlarında (ilk görünür karakterden
    /// önce) \H ("\H2.5;" mutlak, "\H0.9x;" kayıttakine göre), \W ("\W0.8;" mutlak, "\W0.8x;" stile göre) ve \f
    /// ("\fArial|b1|i0|c162|p34;": aile, kalın, italik) ya da \F (yazı tipi dosyası) varsa onlar, yoksa kaydın ve yazı
    /// stilininkiler. Bu, yazının bütününün biçimidir; yazının ortasındaki kodlar yalnızca bir bölümü etkiler ve
    /// bölüm biçimlerine (<see cref="RichText"/>) gider. Boyut kodları (\H, \W) yalnızca bulundukları grup yazının
    /// tamamını kapsıyorsa uygulanır: "{\H1.05x;BAŞLIK}\Pmetin" gibi başlık büyütmeleri bütünü büyütmez. Yazı tipi
    /// gövdede de çoğunlukla aynıdır; ondan bu koşul aranmaz.
    /// </summary>
    private static (double Height, double WidthFactor, TextFont? Font) MTextFormat(
        string raw,
        double height,
        double styleWidth,
        TextFont? styleFont
    )
    {
        var factor = styleWidth;
        var font = styleFont;
        var depth = 0;
        var i = 0;
        while (i < raw.Length)
        {
            if (raw[i] == '{')
            {
                depth++;
                i++;
                continue;
            }
            if (raw[i] == '}')
            {
                depth = Math.Max(0, depth - 1);
                i++;
                continue;
            }
            if (raw[i] != '\\' || i + 1 >= raw.Length)
            {
                break;
            }

            var code = raw[i + 1];
            if (code is 'L' or 'l' or 'O' or 'o' or 'K' or 'k')
            {
                i += 2;
                continue;
            }
            if ("fFHWQTACcp".IndexOf(code) < 0)
            {
                break;
            }

            var end = raw.IndexOf(';', i + 2);
            if (end < 0)
            {
                break;
            }

            var value = raw.AsSpan(i + 2, end - i - 2).Trim();
            if (code is 'H' or 'W' && (depth == 0 || GroupReachesEnd(raw, end + 1)))
            {
                var relative = value.EndsWith("x", StringComparison.OrdinalIgnoreCase);
                if (
                    double.TryParse(
                        relative ? value[..^1] : value,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out var n
                    )
                    && n > 0
                )
                {
                    if (code == 'H')
                    {
                        height = relative ? height * n : n;
                    }
                    else
                    {
                        factor = relative ? factor * n : n;
                    }
                }
            }
            else if (code is 'f' or 'F')
            {
                var parts = value.ToString().Split('|');
                if (code == 'F')
                {
                    font = FontFile(parts[0]);
                }
                else if (parts[0].Trim().Length > 0)
                {
                    font = new TextFont(parts[0].Trim(), parts.Contains("b1"), parts.Contains("i1"));
                }
            }
            i = end + 1;
        }
        return (height, factor, font);
    }

    /// <summary>
    /// <paramref name="from"/> konumunda açık olan en içteki grup yazının sonuna kadar sürüyor mu: kapandıktan sonra
    /// yalnızca kapanış ayraçları ve boşluk kalmalı. Kapanmıyorsa (eksik ayraç) sona kadar sürmüş sayılır.
    /// </summary>
    private static bool GroupReachesEnd(string raw, int from)
    {
        var open = 0;
        for (var k = from; k < raw.Length; k++)
        {
            if (raw[k] == '\\')
            {
                k++; // kaçışlı karakter (\{, \}, \\) ve kodların harfi
            }
            else if (raw[k] == '{')
            {
                open++;
            }
            else if (raw[k] == '}' && --open < 0)
            {
                foreach (var c in raw.AsSpan(k + 1))
                {
                    if (c != '}' && !char.IsWhiteSpace(c))
                    {
                        return false;
                    }
                }

                return true;
            }
        }
        return true;
    }

    /// <summary>
    /// MTEXT paragraf biçimi: hizalar (<see cref="DxfEntity.Alignment"/>) ile girinti ve sekme durakları
    /// (<see cref="DxfEntity.Paragraphs"/>). Paragraflar \P ile ayrılır; \p kodu ("\pxqc;", "\pxi-5,l5,qj;") o
    /// paragraftan başlayarak sonrakilere de geçer ve yalnız yazdığı seçenekleri değiştirir. İki yana (j) ve dağıtılmış
    /// (d) hiza sola sayılır (iki yana yaslanmış paragrafın son satırı da soldadır). Kod yoksa ya da "q*" (varsayılana
    /// dön) ise hiza bağlantı noktasının sütunudur; her paragraf öyleyse hiza null. Girinti ve durakların birimi kodun
    /// biçimine bağlıdır. Genişletilmiş biçimde ("\px…") değerler yazı yüksekliğinin (<paramref name="height"/>,
    /// MTEXT'in 40 kodu; satır içi \H değil) katıdır ve yazıdaki ilk "\px" kodundan sonra "x"siz kodlar da öyle okunur:
    /// gerçek dosyada aynı ortalanmış etiket 750 yükseklikte "\pxi4.78113" ve hiç "\px" olmayan kopyasında
    /// "\pi3585.8475" yazar (4,78113 × 750 = 3585,85); "\pxi17" 30 yükseklikte satırı 510'a kaydırır ve AutoCAD'in
    /// hesapladığı yazı genişliği (42) ancak öyle tutar. Hiç "\px" kodu olmayan eski biçimde değerler çizim birimidir:
    /// aynı etiketin 50 ve 0,5 yükseklikteki kopyalarında girintiler de yükseklikle orantılıdır. Kendi durağı olmayan
    /// sekmeler, sütunun sol kenarından ölçülen ve yazı yüksekliğinin 4 katı aralıklı varsayılan duraklara gider
    /// (girinti bu ızgarayı kaydırmaz). Girinti de sekme de yoksa paragraflar null.
    /// </summary>
    private static (string? Alignment, IReadOnlyList<DxfParagraph>? Paragraphs) ParagraphFormat(
        string raw,
        int attachment,
        double height
    )
    {
        // Paragraflar yazının satırlarıyla aynı yerlerde ayrılır: \P paragraf, \N sütun sonu.
        var coded = raw.Contains("\\p", StringComparison.Ordinal);
        var tabbed = raw.Contains("^I", StringComparison.Ordinal);
        if (!coded && !tabbed)
        {
            return (null, null);
        }

        var column = "lcr"[(attachment - 1) % 3];
        var align = column;
        var format = new DxfParagraph(0, 0, 0, [], 4 * Math.Abs(height));
        var alignments = new StringBuilder();
        var formats = new List<DxfParagraph>();
        var unit = 1.0;
        foreach (var paragraph in ParagraphBreak.Split(raw))
        {
            if (coded)
            {
                foreach (System.Text.RegularExpressions.Match m in ParagraphCode.Matches(paragraph))
                {
                    if (m.Groups[1].Value.StartsWith('x') && height != 0)
                    {
                        unit = Math.Abs(height);
                    }

                    (align, format) = ParagraphOptions(m.Groups[1].Value, align, format, column, unit);
                }
            }

            alignments.Append(align);
            formats.Add(format);
        }
        var value = alignments.ToString();
        return (value.All(c => c == column) ? null : value, tabbed || formats.Any(f => !f.IsPlain) ? formats : null);
    }

    /// <summary>
    /// Tek bir \p kodunun seçenekleri (baştaki x genişletilmiş biçim demektir): i ilk satır girintisi, l sol, r sağ
    /// girinti, q hiza, t sekme durakları (sonda, virgülle; ortalı "c", sağa "r" ve ondalık "d" duraklar sol durak
    /// sayılır). "*" seçeneği varsayılana döndürür. Satır aralığı (s) ve paragraf boşlukları (b, a) okunmaz. Uzunluklar
    /// <paramref name="unit"/> ile çarpılıp çizim birimine çevrilir. Değişmeyen biçim aynı örnek kalır.
    /// </summary>
    private static (char Align, DxfParagraph Format) ParagraphOptions(
        string s,
        char align,
        DxfParagraph format,
        char column,
        double unit
    )
    {
        double indent = format.Indent,
            left = format.Left,
            right = format.Right;
        var tabs = format.Tabs;
        var i = s.StartsWith('x') ? 1 : 0;
        while (i < s.Length)
        {
            switch (s[i++])
            {
                case 'i':
                    indent = Number(s, ref i) * unit ?? 0;
                    break;
                case 'l':
                    left = Number(s, ref i) * unit ?? 0;
                    break;
                case 'r':
                    right = Number(s, ref i) * unit ?? 0;
                    break;
                case 'q' when i < s.Length:
                    align = s[i++] switch
                    {
                        'c' => 'c',
                        'r' => 'r',
                        '*' => column,
                        _ => 'l',
                    };
                    break;
                case 't':
                    var stops = new List<double>();
                    while (i < s.Length)
                    {
                        var at = i;
                        if (Number(s, ref i) is { } stop)
                        {
                            stops.Add(stop * unit);
                        }
                        else if (i == at)
                        {
                            i++;
                        }
                    }
                    tabs = stops.Where(t => t > 0).Order().ToArray();
                    break;
            }
        }
        return (
            align,
            indent == format.Indent && left == format.Left && right == format.Right && tabs.SequenceEqual(format.Tabs)
                ? format
                : format with
                {
                    Indent = indent,
                    Left = left,
                    Right = right,
                    Tabs = tabs,
                }
        );

        // Ondalık sayı; "*" (varsayılan) ya da sayı yoksa null. "*" okunmuş sayılır, sayı olmayan karakter okunmaz.
        static double? Number(string s, ref int i)
        {
            if (i < s.Length && s[i] == '*')
            {
                i++;
                return null;
            }
            var start = i;
            if (i < s.Length && s[i] is '-' or '+')
            {
                i++;
            }

            while (i < s.Length && (char.IsAsciiDigit(s[i]) || s[i] == '.'))
            {
                i++;
            }

            if (
                double.TryParse(
                    s.AsSpan(start, i - start),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var value
                )
            )
            {
                return value;
            }

            i = start;
            return null;
        }
    }

    /// <summary>\p paragraf kodu ve seçenekleri: "\pxqc;", "\pxi-5,l5,qj;", "\pxsm1,qd;", "\pi*,l*,r*,q*,t;".</summary>
    private static readonly System.Text.RegularExpressions.Regex ParagraphCode = new(
        @"\\p([^;\\]*);",
        System.Text.RegularExpressions.RegexOptions.Compiled
    );

    /// <summary>Paragraf ayıracı: \P paragraf sonu, \N sütun sonu.</summary>
    private static readonly System.Text.RegularExpressions.Regex ParagraphBreak = new(
        @"\\[PN]",
        System.Text.RegularExpressions.RegexOptions.Compiled
    );

    /// <summary>
    /// Yazı okunurken geçerli biçim. Biçim kodları değiştirir; ayraçla açılan grup kapanınca önceki biçime dönülür.
    /// Renk boşsa yazının kendi rengidir.
    /// </summary>
    private record struct RunFormat(
        double Height,
        double WidthFactor,
        string? Font,
        bool Bold,
        bool Italic,
        int? Color = null,
        bool Underline = false,
        bool Overline = false,
        bool Strike = false,
        double Oblique = 0,
        double Tracking = 1,
        int VerticalAlign = 0
    )
    {
        public static RunFormat Of(double height, double widthFactor, TextFont? font, ParserState d) =>
            new(height, widthFactor, d.FontName(font?.Family), font?.Bold ?? false, font?.Italic ?? false);

        /// <summary>Aynı görünüm. Dikey hiza tek başına fark değildir: yalnızca boyları farklı bölümler yan yana gelince görünür.</summary>
        public readonly bool Looks(RunFormat o) =>
            Math.Abs(Height - o.Height) <= 1e-9 * Math.Max(1, Math.Abs(o.Height))
            && Math.Abs(WidthFactor - o.WidthFactor) <= 1e-9
            && Font == o.Font
            && Bold == o.Bold
            && Italic == o.Italic
            && Color == o.Color
            && Underline == o.Underline
            && Overline == o.Overline
            && Strike == o.Strike
            && Oblique == o.Oblique
            && Tracking == o.Tracking;
    }

    /// <summary>
    /// Yazının düz metni ve bölüm biçimleri. Biçim kodları okunur ve metinden çıkarılır: \H yükseklik ("\H2.5;" mutlak,
    /// "\H0.9x;" o anki yüksekliğe göre), \W genişlik çarpanı (aynı biçimde), \f ("\fArial|b1|i0|c162|p34;": aile,
    /// kalın, italik) ve \F (yazı tipi dosyası), \C renk (ACI; 256 katmanın, 0 bloğun rengi), \L/\l alt çizgi, \O/\o
    /// üst çizgi, \K/\k üstü çizili, \Q eğiklik açısı, \T harf aralığı, \A dikey hiza (0 taban, 1 orta, 2 üst) ve \S
    /// yığılmış yazı ("\S1/2;" kesir, "\S1#2;" eğik kesir, "\S+0.1^-0.2;" tolerans). Ayraçlar ({ }) biçimi gruplar:
    /// grup kapanınca önceki biçime dönülür. \P (paragraf) ve \N (sütun sonu) satır sonu, \~ bölünmez boşluk; \\, \{
    /// ve \} karakterin kendisidir. Paragraf biçimi (\p) <see cref="ParagraphFormat"/>'ta okunur. AutoCAD'in yazı
    /// kısaltmaları da çevrilir: %%c çap (Ø), %%d derece (°), %%p artı-eksi (±), %%% yüzde; %%u ve %%o alt ve üst
    /// çizgiyi açıp kapatır (TEXT'te de). DXF'in şapka kaçışları: ^I sekme, "^ " şapkanın kendisi. Gerçek renk (\c)
    /// ACI'ye çevrilmez, yok sayılır. Kod sanılan ama noktalı virgülü olmayan ters bölü metinde kalır.
    /// <para>
    /// <paramref name="start"/> kodlardan önceki biçimdir (kaydın yüksekliği, stilin genişlik çarpanı ve yazı tipi),
    /// <paramref name="whole"/> yazının bütününün biçimi (<see cref="DxfEntity"/>'nin kendi alanları): görünen her
    /// karakter o görünümdeyse ve yığın yoksa bölümler boştur. <paramref name="color"/> yazının kendi rengidir: ona
    /// dönen \C kodu fark sayılmaz.
    /// </para>
    /// </summary>
    private static (string Text, IReadOnlyList<DxfTextSpan>? Spans) RichText(
        string s,
        RunFormat start,
        RunFormat whole,
        int? color,
        ParserState d
    )
    {
        if (s.AsSpan().IndexOfAny("\\{}^%") < 0)
        {
            return (s, null);
        }

        var text = new StringBuilder(s.Length);
        var spans = new List<DxfTextSpan>();
        var groups = new Stack<RunFormat>();
        var f = start;
        RunFormat? open = null; // son bölümün biçimi; yığından sonra yeni bölüm başlar
        var looked = false; // son bölümün görünen bir karakteri yazının bütünüyle karşılaştırıldı mı
        var plain = true;

        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            switch (c)
            {
                case '{':
                    groups.Push(f);
                    continue;
                case '}':
                    if (groups.Count > 0)
                    {
                        f = groups.Pop();
                    }
                    continue;
                case '^' when i + 1 < s.Length && s[i + 1] is 'I' or ' ':
                    Add(s[++i] == 'I' ? '\t' : '^');
                    continue;
                case '%' when i + 2 < s.Length && s[i + 1] == '%' && "cdpuoCDPUO%".Contains(s[i + 2]):
                    i += 2;
                    switch (char.ToLowerInvariant(s[i]))
                    {
                        case 'u':
                            f.Underline = !f.Underline;
                            break;
                        case 'o':
                            f.Overline = !f.Overline;
                            break;
                        case var k:
                            Add(
                                k switch
                                {
                                    'c' => 'Ø',
                                    'd' => '°',
                                    'p' => '±',
                                    _ => '%',
                                }
                            );
                            break;
                    }
                    continue;
                case '\\' when i + 1 < s.Length && Code(ref i):
                    continue;
            }
            Add(c);
        }
        return (text.ToString(), plain ? null : spans);

        void Add(char ch)
        {
            if (open != f)
            {
                open = f;
                looked = false;
                spans.Add(Span(null, 0));
            }
            // Boşluklar görünmez: yalnızca biçimleri farklı boşluklar için bölüm tutulmaz.
            if (!looked && !char.IsWhiteSpace(ch))
            {
                (looked, plain) = (true, plain && f.Looks(whole));
            }

            text.Append(ch);
        }

        DxfTextSpan Span(char? stack, int split) =>
            new()
            {
                Start = text.Length,
                Height = f.Height,
                WidthFactor = f.WidthFactor,
                Font = f.Font,
                Bold = f.Bold,
                Italic = f.Italic,
                Color = f.Color,
                Underline = f.Underline,
                Overline = f.Overline,
                Strike = f.Strike,
                Oblique = f.Oblique,
                Tracking = f.Tracking,
                VerticalAlign = f.VerticalAlign,
                Stack = stack,
                Split = split,
            };

        // Ters bölüyle başlayan kod ya da kaçış; değilse (false) ters bölü metindir.
        bool Code(ref int i)
        {
            var code = s[i + 1];
            switch (code)
            {
                case 'P' or 'N':
                    i++;
                    Add('\n');
                    return true;
                case '~':
                    i++;
                    Add(' ');
                    return true;
                case '\\' or '{' or '}':
                    i++;
                    Add(code);
                    return true;
                case 'L' or 'l':
                    i++;
                    f.Underline = code == 'L';
                    return true;
                case 'O' or 'o':
                    i++;
                    f.Overline = code == 'O';
                    return true;
                case 'K' or 'k':
                    i++;
                    f.Strike = code == 'K';
                    return true;
            }
            var end = s.IndexOf(';', i + 2);
            if (!char.IsAsciiLetter(code) || end < 0 || s.AsSpan(i + 2, end - i - 2).Contains('\\'))
            {
                return false;
            }

            var value = s.AsSpan(i + 2, end - i - 2);
            i = end;
            switch (code)
            {
                case 'H':
                    f.Height = Size(value, f.Height);
                    break;
                case 'W':
                    f.WidthFactor = Size(value, f.WidthFactor);
                    break;
                case 'T':
                    f.Tracking = Math.Clamp(Size(value, f.Tracking), 0.75, 4);
                    break;
                case 'Q' when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var oblique):
                    f.Oblique = Math.Clamp(oblique, -85, 85);
                    break;
                case 'A' when value is ['0' or '1' or '2']:
                    f.VerticalAlign = value[0] - '0';
                    break;
                case 'C' when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var aci):
                    f.Color =
                        aci is > 0 and < 256 && aci != color ? aci
                        : aci == 256 && color is not (null or 256) ? 256
                        : null;
                    break;
                case 'c' when long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bgr):
                {
                    // Gerçek renk, 420 grubunun tersine bayt sırasıyla (0xBBGGRR): kırmızı en alttadır.
                    var rgb = DxfColor.FromRgb((int)((bgr & 0xFF) << 16 | (bgr & 0xFF00) | (bgr >> 16 & 0xFF)));
                    f.Color = rgb != color ? rgb : null;
                    break;
                }
                case 'f' or 'F':
                {
                    var parts = value.ToString().Split('|');
                    if (code == 'F')
                    {
                        var file = FontFile(parts[0]);
                        (f.Font, f.Bold, f.Italic) = (d.FontName(file.Family, decoded: true), file.Bold, file.Italic);
                    }
                    else if (parts[0].Trim().Length > 0)
                    {
                        (f.Font, f.Bold, f.Italic) = (
                            d.FontName(parts[0], decoded: true),
                            parts.Contains("b1"),
                            parts.Contains("i1")
                        );
                    }

                    break;
                }
                case 'S':
                    Stack(value);
                    break;
            }
            return true;
        }

        // Yığın tek bölümdür; kısımlardaki boşluklar satır bölünmesin diye bölünmez boşluk olur.
        void Stack(ReadOnlySpan<char> value)
        {
            var at = value.IndexOfAny("/#^");
            if (at < 0)
            {
                foreach (var ch in value)
                {
                    Add(ch);
                }

                return;
            }
            var kind = value[at];
            ReadOnlySpan<char> top = value[..at],
                bottom = value[(at + 1)..];
            if (kind == '^' && bottom is [' ', ..])
            {
                bottom = bottom[1..]; // DXF şapkayı "^ " diye yazar
            }

            if (top.IsEmpty && bottom.IsEmpty)
            {
                return;
            }

            spans.Add(Span(kind, top.Length));
            (open, plain) = (null, false);
            foreach (var ch in top)
            {
                text.Append(ch == ' ' ? ' ' : ch);
            }

            if (!top.IsEmpty && !bottom.IsEmpty)
            {
                text.Append(kind == '^' ? ' ' : '/');
            }

            foreach (var ch in bottom)
            {
                text.Append(ch == ' ' ? ' ' : ch);
            }
        }

        static double Size(ReadOnlySpan<char> value, double current)
        {
            value = value.Trim();
            var relative = value.EndsWith("x", StringComparison.OrdinalIgnoreCase);
            return
                double.TryParse(
                    relative ? value[..^1] : value,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var n
                )
                && n > 0
                ? relative
                    ? current * n
                    : n
                : current;
        }
    }

    /// <summary>AutoCAD'in \U+XXXX kaçışı: tam 4 onaltılık hane (ardından gelen harf metne aittir).</summary>
    private static readonly System.Text.RegularExpressions.Regex UnicodeEscape = new(
        @"\\U\+([0-9A-Fa-f]{4})",
        System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase
    );

    /// <summary>Geçersiz baytta hata veren UTF-8: metnin gerçekten UTF-8 olup olmadığını anlamak için.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true
    );

    static DxfParser() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>
    /// AutoCAD kod sayfası adı → kodlama: ANSI_1254 (Türkçe Windows), DOS857 (Türkçe DOS), ANSI_1252 vb.
    /// Tanınmayan ya da bildirilmemiş kod sayfasında Türkçe Windows (1254) varsayılır.
    /// </summary>
    private static Encoding FindCodePage(string? name)
    {
        var m = name is null
            ? null
            : System.Text.RegularExpressions.Regex.Match(
                name.Trim(),
                @"^(?:ANSI|DOS)_?(\d+)$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            );
        if (m is { Success: true } && int.TryParse(m.Groups[1].Value, out var no))
        {
            try
            {
                return Encoding.GetEncoding(no);
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException) { }
        }

        return Encoding.GetEncoding(1254);
    }

    private static string? StringValue(List<(int Code, string Value)> fields, int code)
    {
        foreach (var c in fields)
        {
            if (c.Code == code)
            {
                return c.Value;
            }
        }

        return null;
    }

    private static double DoubleValue(List<(int Code, string Value)> fields, int code) =>
        StringValue(fields, code) is { } s ? ParseDouble(s) : 0;

    private static double? DoubleValueOrNull(List<(int Code, string Value)> fields, int code) =>
        StringValue(fields, code) is { } s ? ParseDouble(s) : null;

    private static int? IntValueOrNull(List<(int Code, string Value)> fields, int code) =>
        StringValue(fields, code) is { } s ? ParseInt(s) : null;

    /// <summary>Kaydın gerçek rengi (420, 0xRRGGBB; üst baytı yok sayılır) renk değeri olarak; yoksa null.</summary>
    private static int? TrueColorOrNull(List<(int Code, string Value)> fields) =>
        StringValue(fields, 420) is { } s
        && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rgb)
            ? DxfColor.FromRgb((int)(rgb & 0xFFFFFF))
            : null;

    private static double ParseDouble(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private static int ParseInt(string s) =>
        int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
}
