namespace DxfViewer.Api.Dxf;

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
