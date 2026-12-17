namespace DxfViewer.Api.Dxf;

/// <summary>Örnek paftadaki bir pano: başlığı ve çizimdeki kutusu (PAFTA katmanındaki çerçeve).</summary>
public sealed record SamplePanel(string Title, double MinX, double MinY, double MaxX, double MaxY);

/// <summary>Üretilmiş örnek çizim: DXF baytları ve panoları.</summary>
public sealed record SampleDrawing(byte[] Dxf, IReadOnlyList<SamplePanel> Panels);

/// <summary>Görüntüleyici örneği: proje dosyasının adı (ör. "MIM-02.pdf"), başlığı, ne gösterdiği ve çizimi üreten yöntem.</summary>
public sealed record ViewerSample(string FileName, string Title, string Description, Func<SampleDrawing> Build)
{
    /// <summary>Gömülü DXF'in adı: proje dosyasının adı, .dxf uzantısıyla.</summary>
    public string DxfName => Path.ChangeExtension(FileName, ".dxf");

    /// <summary>Proje dosyası: içine DXF gömülü PDF/A-3; sayfasında paftanın pano dizini.</summary>
    public byte[] ProjectPdf(string project)
    {
        var drawing = Build();
        return SampleFiles.ProjectPdf(project, "Mimari Proje - " + Title, drawing.Dxf, DxfName, drawing.Panels);
    }
}

/// <summary>
/// Görüntüleyicinin özelliklerini tek tek gösteren örnek çizimler. Her pafta, AutoCAD 2010 (AC1024) biçiminde,
/// <see cref="DxfWriter"/> ile sıfırdan üretilir: gerçek bir projeden veri içermez. Pafta panolara bölünmüştür; her
/// pano bir özelliği gösterir ve PAFTA katmanındaki çerçevesi ile başlığı sayesinde görüntüleyicinin pafta listesinde
/// görünür. Panoların altındaki açıklama neye bakılacağını yazar. Birim metredir.
/// <para>
/// Çizimler mimari proje (MIM) olarak, içine DXF gömülü PDF/A-3 hâlinde yüklenir (<see cref="ViewerSample.ProjectPdf"/>);
/// görüntüleyicinin testlerinde (ViewerSampleTests) kullanılır.
/// </para>
/// </summary>
public static partial class ViewerSamples
{
    public static IReadOnlyList<ViewerSample> All { get; } =
    [
        new(
            "MIM-02.pdf",
            "Yazılar",
            "Yazı tipleri ve yanlış yazılmış adların düzeltilmesi, genişlik çarpanı, ters ve baş aşağı yazılar, MTEXT bağlantı "
                + "noktaları, yazının ortasındaki biçim kodları, paragraf hizası, girinti ve sekmeler.",
            Texts
        ),
        new(
            "MIM-03.pdf",
            "Çizgiler ve renkler",
            "Çizgi tipleri (karmaşık tipler dahil) ve ölçekleri, çizgi kalınlıkları, çoklu çizgi genişliği, 255 renkli ACI "
                + "paleti, gerçek renk ve saydamlık.",
            Lines
        ),
        new(
            "MIM-04.pdf",
            "Taramalar ve dolgular",
            "Desenli taramalar, adalar ve eğri sınırlar, dokuz degrade dolgu, SOLID ve örtü (WIPEOUT), çizim sırası.",
            Fills
        ),
        new(
            "MIM-05.pdf",
            "Bloklar, ölçüler ve tablolar",
            "Döndürülmüş, aynalanmış, iç içe ve dizi bloklar, öznitelikler; doğrusal, hizalı, açı, yarıçap, çap, yay uzunluğu "
                + "ve kırık yarıçap ölçüleri; öncüler; AutoCAD tablosu ve yapıştırılmış Excel tablosu (OLE).",
            Blocks
        ),
        new(
            "MIM-06.pdf",
            "Eğriler, katılar ve kâğıt alanı",
            "Spline, elips ve bombeli kenarlar; bölge ve katıların SAT kenarları; kâğıt alanında ölçekli ve kırpılmış "
                + "görünüm pencereleri (\"A3 PAFTA\" düzeni).",
            Curves
        ),
        new("MIM-07.pdf", "Daire planı (1. sürüm)", "Sürüm karşılaştırması için bir daire planının ilk sürümü.", () =>
            Flat(revised: false)
        ),
        new(
            "MIM-07-R1.pdf",
            "Daire planı (2. sürüm)",
            "Aynı paftanın ikinci sürümü: bölme duvarı kaydırıldı, oda adı değişti, dolap silindi, balkon ve balkon kapısı "
                + "eklendi, banyo döşeme taraması değişti. Önceki sürümle karşılaştırın.",
            () => Flat(revised: true)
        ),
    ];

    /// <summary>
    /// Panolara bölünmüş pafta. Panolar soldan sağa üçer üçer, yukarıdan aşağı dizilir; her pano 40 × 28 m'dir. Pano
    /// çerçevesi ve başlığı PAFTA, açıklaması ACIKLAMA katmanındadır.
    /// </summary>
    private sealed class Sheet
    {
        public const double Width = 40,
            Height = 28,
            Gap = 6;

        public Sheet()
        {
            W.Layer("PAFTA", 7);
            W.Layer("ACIKLAMA", 7);
            StandardStyle = W.Style("Standard", "arial.ttf", "Arial");
        }

        public DxfWriter W { get; } = new();

        public EntityList M => W.Model;

        /// <summary>Standard yazı stilinin tanıtıcısı (çoklu öncü yazıları stili tanıtıcıyla anar).</summary>
        public string StandardStyle { get; }

        public List<SamplePanel> Panels { get; } = [];

        /// <summary>Yeni pano: çerçeve, başlık ve açıklama. Dönen: panonun sol alt köşesi; içerik alanı y + 4 … y + 25,5.</summary>
        public (double X, double Y) Panel(string title, string note)
        {
            var i = Panels.Count;
            double x = i % 3 * (Width + Gap),
                y = -(i / 3) * (Height + Gap);
            M.Rectangle("PAFTA", x, y, x + Width, y + Height);
            M.Text("PAFTA", x + 1, y + Height - 1.7, 1.0, title);
            M.MText("ACIKLAMA", x + 1, y + 3.2, 0.45, note, width: Width - 2);
            Panels.Add(new SamplePanel(title, x, y, x + Width, y + Height));
            return (x, y);
        }

        /// <summary>Kısa açıklama yazısı (ACIKLAMA katmanında).</summary>
        public void Label(double x, double y, string text, double height = 0.5) =>
            M.Text("ACIKLAMA", x, y, height, text);

        public SampleDrawing Finish() => new(W.ToArray(), Panels);
    }
}
