using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace DxfViewer.Api.Dxf;

/// <summary>Örnek DXF çizimin ölçüleri (metre) ve kasıtlı hataları.</summary>
public sealed record DxfSampleOptions
{
    /// <summary>Parselin sol alt köşesi (TM30 / ITRF96 benzeri sağa, yukarı değer).</summary>
    public double X0 { get; init; } = 485_120;
    public double Y0 { get; init; } = 4_421_350;
    public double ParcelWidth { get; init; } = 30;
    public double ParcelDepth { get; init; } = 40;
    public double BuildingWidth { get; init; } = 18;
    public double BuildingDepth { get; init; } = 20;
    public double FrontYard { get; init; } = 5;
    public double SideYard { get; init; } = 6;
    public string BlockParcel { get; init; } = "101 ADA 5 PARSEL";

    /// <summary>6 = metre. Hatalı örnekte 4 (mm) yazılır.</summary>
    public int Unit { get; init; } = 6;
    public bool SetbackLayerMissing { get; init; }

    /// <summary>HEADER'daki DXF sürümü ($ACADVER); R12 biçiminde yazılır, sürüm denetimini denemek için değiştirilebilir.</summary>
    public string Version { get; init; } = "AC1009";
}

/// <summary>PDF'e gömülecek dosya (PDF/A-3 ilişkili dosyası).</summary>
public sealed record SampleAttachment(string Name, string MimeType, byte[] Content, string Relationship = "Source");

/// <summary>Demo ve test amaçlı geçerli/hatalı örnek DXF ve PDF/A pafta üretir.</summary>
public static class SampleFiles
{
    private static string F(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);

    public static byte[] Dxf(DxfSampleOptions s)
    {
        var sb = new StringBuilder();
        void C(int code, string value) => sb.Append(code).Append("\r\n").Append(value).Append("\r\n");

        double px = s.X0,
            py = s.Y0,
            pw = s.ParcelWidth,
            pd = s.ParcelDepth;
        double yx = px + s.SideYard,
            yy = py + s.FrontYard,
            yw = s.BuildingWidth,
            yd = s.BuildingDepth;

        C(0, "SECTION");
        C(2, "HEADER");
        C(9, "$ACADVER");
        C(1, s.Version);
        C(9, "$INSUNITS");
        C(70, s.Unit.ToString(CultureInfo.InvariantCulture));
        C(9, "$EXTMIN");
        C(10, F(px));
        C(20, F(py));
        C(30, "0");
        C(9, "$EXTMAX");
        C(10, F(px + pw));
        C(20, F(py + pd));
        C(30, "0");
        C(0, "ENDSEC");

        var layers = new List<(string Name, int Color)>
        {
            ("PARSEL", 1),
            ("YAPI", 5),
            ("MIMARI", 8),
            ("OLCU", 2),
            ("YAZI", 7),
        };
        if (!s.SetbackLayerMissing)
        {
            layers.Insert(2, ("CEKME", 3));
        }

        C(0, "SECTION");
        C(2, "TABLES");
        C(0, "TABLE");
        C(2, "LAYER");
        C(70, layers.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var (name, color) in layers)
        {
            C(0, "LAYER");
            C(2, name);
            C(70, "0");
            C(62, color.ToString(CultureInfo.InvariantCulture));
            C(6, "CONTINUOUS");
        }
        C(0, "ENDTAB");
        C(0, "ENDSEC");

        C(0, "SECTION");
        C(2, "ENTITIES");

        void Polygon(string layer, params (double X, double Y)[] n)
        {
            C(0, "POLYLINE");
            C(8, layer);
            C(66, "1");
            C(10, "0");
            C(20, "0");
            C(30, "0");
            C(70, "1");
            foreach (var (x, y) in n)
            {
                C(0, "VERTEX");
                C(8, layer);
                C(10, F(x));
                C(20, F(y));
                C(30, "0");
            }
            C(0, "SEQEND");
            C(8, layer);
        }
        void Line(string layer, double x1, double y1, double x2, double y2)
        {
            C(0, "LINE");
            C(8, layer);
            C(10, F(x1));
            C(20, F(y1));
            C(30, "0");
            C(11, F(x2));
            C(21, F(y2));
            C(31, "0");
        }
        void Arc(string layer, double x, double y, double r, double a1, double a2)
        {
            C(0, "ARC");
            C(8, layer);
            C(10, F(x));
            C(20, F(y));
            C(30, "0");
            C(40, F(r));
            C(50, F(a1));
            C(51, F(a2));
        }
        void Text(string layer, double x, double y, double h, string text)
        {
            C(0, "TEXT");
            C(8, layer);
            C(10, F(x));
            C(20, F(y));
            C(30, "0");
            C(40, F(h));
            C(1, text);
        }

        Polygon("PARSEL", (px, py), (px + pw, py), (px + pw, py + pd), (px, py + pd));
        Polygon("YAPI", (yx, yy), (yx + yw, yy), (yx + yw, yy + yd), (yx, yy + yd));

        if (!s.SetbackLayerMissing)
        {
            Line("CEKME", px, py + s.FrontYard, px + pw, py + s.FrontYard);
            Line("CEKME", px + s.SideYard, py, px + s.SideYard, py + pd);
            Line("CEKME", px + pw - s.SideYard, py, px + pw - s.SideYard, py + pd);
            Line("CEKME", px, py + pd - 5, px + pw, py + pd - 5);
        }

        // Basit iç mekân bölümlemesi ve kapı açılımları.
        Line("MIMARI", yx + yw * 0.45, yy, yx + yw * 0.45, yy + yd);
        Line("MIMARI", yx, yy + yd * 0.55, yx + yw * 0.45, yy + yd * 0.55);
        Line("MIMARI", yx + yw * 0.45, yy + yd * 0.35, yx + yw, yy + yd * 0.35);
        Arc("MIMARI", yx + yw * 0.45, yy + yd * 0.2, 0.9, 0, 90);
        Arc("MIMARI", yx + yw * 0.2, yy + yd * 0.55, 0.9, 270, 360);
        Arc("MIMARI", yx + yw * 0.7, yy, 1.0, 0, 90);

        Line("OLCU", px, py - 2, px + pw, py - 2);
        Text("OLCU", px + pw / 2 - 1, py - 3.2, 0.8, F(pw) + " m");
        Line("OLCU", px - 2, py, px - 2, py + pd);
        Text("OLCU", px - 5.5, py + pd / 2, 0.8, F(pd) + " m");
        Text("OLCU", px + 0.5, py + s.FrontYard / 2, 0.6, "On bahce " + F(s.FrontYard) + " m");

        Text("YAZI", px + 1, py + pd + 2.5, 1.2, s.BlockParcel);
        Text(
            "YAZI",
            yx + 1,
            yy + yd - 2,
            0.7,
            "TABAN ALANI: " + (yw * yd).ToString("0.00", CultureInfo.InvariantCulture) + " m2"
        );
        Text("YAZI", yx + 1, yy + 2, 0.6, "SALON");
        Text("YAZI", yx + yw * 0.5, yy + yd * 0.6, 0.6, "YATAK ODASI");

        C(0, "ENDSEC");
        C(0, "EOF");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    /// <summary>Tek sayfalık A3 yatay pafta. <paramref name="pdfA"/> true ise XMP içinde PDF/A-2B tanımlayıcısı bulunur.</summary>
    public static byte[] Pdf(string title, string subtitle, bool pdfA = true) => Pdf(title, subtitle, pdfA ? 2 : null);

    /// <summary>
    /// Proje paftası: PDF/A-3B olarak işaretli, içine projenin DXF çizimi gömülü (ilişkili dosya, /AFRelationship /Source).
    /// Proje dosyası olarak yüklemenin beklediği biçimdir.
    /// </summary>
    public static byte[] ProjectPdf(string title, string subtitle, byte[] dxf, string dxfName = "proje.dxf") =>
        Pdf(title, subtitle, 3, new SampleAttachment(dxfName, "image/vnd.dxf", dxf));

    /// <summary>
    /// Görüntüleyici örneklerinin proje paftası: sayfada çizimin yerine pano dizini (her panonun çizimdeki yerinde
    /// çerçevesi ve başlığı) vardır; çizimin kendisi gömülü DXF'tir ve görüntüleyicide açılır.
    /// </summary>
    public static byte[] ProjectPdf(
        string title,
        string subtitle,
        byte[] dxf,
        string dxfName,
        IReadOnlyList<SamplePanel> panels
    ) => PdfPage(title, subtitle, 3, PanelIndex(panels), [new SampleAttachment(dxfName, "image/vnd.dxf", dxf)]);

    /// <summary>
    /// Tek sayfalık A3 yatay pafta. <paramref name="pdfAPart"/> verilirse XMP içinde PDF/A tanımlayıcısı (conformance B)
    /// bulunur; <paramref name="attachments"/> FlateDecode ile sıkıştırılıp hem ad ağacına (/Names /EmbeddedFiles) hem de
    /// kataloğun ilişkili dosyalarına (/AF) eklenir.
    /// </summary>
    public static byte[] Pdf(string title, string subtitle, int? pdfAPart, params SampleAttachment[] attachments) =>
        PdfPage(title, subtitle, pdfAPart, FloorPlan, attachments);

    /// <summary>Örnek paftanın çizim alanı: basit bir kat planı (PDF içerik akışı komutları).</summary>
    private const string FloorPlan =
        "2 w 120 200 540 480 re S\n"
        + "1 w 363 200 m 363 680 l S 120 464 m 363 464 l S 363 368 m 660 368 l S\n"
        + "0.5 w 363 296 m 393 296 l S 230 464 m 230 494 l S\n"
        + "BT /F1 14 Tf 200 560 Td (YATAK ODASI) Tj ET\n"
        + "BT /F1 14 Tf 470 520 Td (SALON) Tj ET\n"
        + "BT /F1 14 Tf 200 320 Td (MUTFAK) Tj ET\n"
        + "BT /F1 14 Tf 480 280 Td (ANTRE) Tj ET\n"
        + "BT /F1 12 Tf 120 700 Td (ZEMIN KAT PLANI) Tj ET\n"
        + "0.5 w 120 180 m 660 180 l S BT /F1 10 Tf 375 166 Td (18.00) Tj ET\n";

    /// <summary>
    /// Pano dizini: panoların çizimdeki kutuları, oranları korunarak sayfanın antet üstündeki çizim alanına (40…1150,
    /// 160…780) sol üste yaslı sığdırılır.
    /// </summary>
    private static string PanelIndex(IReadOnlyList<SamplePanel> panels)
    {
        var sb = new StringBuilder(
            "BT /F1 14 Tf 40 800 Td (PAFTA DIZINI - cizim, gomulu DXF olarak goruntuleyicide acilir) Tj ET\n"
        );
        if (panels.Count == 0)
        {
            return sb.ToString();
        }

        double minX = panels.Min(p => p.MinX),
            minY = panels.Min(p => p.MinY);
        double maxX = panels.Max(p => p.MaxX),
            maxY = panels.Max(p => p.MaxY);
        var scale = Math.Min(1110 / (maxX - minX), 620 / (maxY - minY));
        var top = 780 - (maxY - minY) * scale;
        sb.Append("0.8 w\n");
        foreach (var p in panels)
        {
            double x = 40 + (p.MinX - minX) * scale,
                y = top + (p.MinY - minY) * scale;
            double w = (p.MaxX - p.MinX) * scale,
                h = (p.MaxY - p.MinY) * scale;
            // Başlık kutuya sığar (Helvetica'da ortalama harf genişliği yaklaşık 0,62 em).
            var size = Math.Clamp(Math.Min(w / 24, (w - 12) / (0.62 * p.Title.Length)), 6, 14);
            sb.Append(CultureInfo.InvariantCulture, $"{F(x)} {F(y)} {F(w)} {F(h)} re S\n")
                .Append(CultureInfo.InvariantCulture, $"BT /F1 {F(size)} Tf {F(x + 6)} {F(y + h - size - 6)} Td (")
                .Append(Escape(Ascii(p.Title)))
                .Append(") Tj ET\n");
        }
        return sb.ToString();
    }

    private static byte[] PdfPage(
        string title,
        string subtitle,
        int? pdfAPart,
        string drawing,
        SampleAttachment[] attachments
    )
    {
        title = Ascii(title);
        subtitle = Ascii(subtitle);

        var content = new StringBuilder()
            .Append("1 w 20 20 1150 802 re S\n")
            .Append("0.6 w 820 20 350 120 re S 820 80 m 1170 80 l S 820 110 m 1170 110 l S\n")
            .Append("BT /F1 16 Tf 830 117 Td (")
            .Append(Escape(title))
            .Append(") Tj ET\n")
            .Append("BT /F1 10 Tf 830 90 Td (")
            .Append(Escape(subtitle))
            .Append(") Tj ET\n")
            .Append("BT /F1 9 Tf 830 60 Td (Olcek 1/100   Pafta: 01   DXF Goruntuleyici ornek pafta) Tj ET\n")
            .Append("BT /F1 9 Tf 830 40 Td (Muellif imza alani) Tj ET\n")
            .Append(drawing)
            .ToString();

        var description = pdfAPart is { } part
            ? $"""<rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="{part}" pdfaid:conformance="B"/>"""
            : """<rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/"/>""";
        var xmp = $"""
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            {description}
            </rdf:RDF></x:xmpmeta>
            <?xpacket end="w"?>
            """;

        // Nesneler 1'den numaralanır: 1 katalog, 2 sayfalar, 3 sayfa, 4 içerik, 5 üst veri, 6 yazı tipi, sonra her ek
        // için dosya belirtimi ve gömülü dosya akışı.
        var specs = attachments.Select((_, i) => $"{7 + 2 * i} 0 R").ToList();
        var catalog = "<< /Type /Catalog /Pages 2 0 R /Metadata 5 0 R";
        if (attachments.Length > 0)
        {
            var names = string.Join(" ", attachments.Select((a, i) => $"{TextString(a.Name)} {specs[i]}"));
            catalog += $" /Names << /EmbeddedFiles << /Names [{names}] >> >> /AF [{string.Join(" ", specs)}]";
        }
        var objects = new List<byte[]>
        {
            Latin1(catalog + " >>"),
            Latin1("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Latin1(
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1190 842] /Contents 4 0 R /Resources << /Font << /F1 6 0 R >> >> >>"
            ),
            StreamObject($"<< /Length {content.Length} >>", Latin1(content)),
            StreamObject(
                $"<< /Type /Metadata /Subtype /XML /Length {Encoding.UTF8.GetByteCount(xmp)} >>",
                Encoding.UTF8.GetBytes(xmp)
            ),
            Latin1("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
        };
        foreach (var (a, i) in attachments.Select((a, i) => (a, i)))
        {
            objects.Add(
                Latin1(
                    $"<< /Type /Filespec /F {TextString(a.Name)} /UF {TextString(a.Name)} /EF << /F {8 + 2 * i} 0 R /UF {8 + 2 * i} 0 R >> "
                        + $"/AFRelationship /{a.Relationship} /Desc (Projenin DXF cizimi) >>"
                )
            );
            var packed = new MemoryStream();
            using (var z = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            {
                z.Write(a.Content);
            }

            objects.Add(
                StreamObject(
                    $"<< /Type /EmbeddedFile /Subtype /{a.MimeType.Replace("/", "#2F")} /Filter /FlateDecode "
                        + $"/Params << /Size {a.Content.Length} >> /Length {packed.Length} >>",
                    packed.ToArray()
                )
            );
        }

        var pdf = new MemoryStream();
        pdf.Write(Latin1("%PDF-1.7\n%\u00e2\u00e3\u00cf\u00d3\n"));
        var positions = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            positions.Add(pdf.Position);
            pdf.Write(Latin1($"{i + 1} 0 obj\n"));
            pdf.Write(objects[i]);
            pdf.Write(Latin1("\nendobj\n"));
        }
        var xref = pdf.Position;
        var table = new StringBuilder($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var k in positions)
        {
            table.Append(k.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        }

        table.Append(
            CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"
        );
        pdf.Write(Latin1(table.ToString()));
        return pdf.ToArray();

        static byte[] Latin1(string text) => Encoding.Latin1.GetBytes(text);
        static byte[] StreamObject(string dictionary, byte[] data) =>
            [.. Latin1(dictionary + "\nstream\n"), .. data, .. Latin1("\nendstream")];
    }

    /// <summary>PDF metin dizgesi: ASCII ise (…) içinde, değilse UTF-16BE (FE FF ile başlayan onaltılık dizge).</summary>
    private static string TextString(string text) =>
        text.All(c => c is >= ' ' and < (char)127)
            ? "(" + Escape(text) + ")"
            : "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text)) + ">";

    /// <summary>
    /// Örnek statik proje (kolon aplikasyon planı): <see cref="Dxf"/> vaziyet planındaki yapının üzerine akslar (numara ve
    /// harf balonlarıyla), aks kesişimlerinde 50 × 50 cm kolonlar ve kolonlar arasında kirişler. Aynı koordinat sisteminde
    /// olduğundan mimari projeyle üst üste açıldığında yapının üzerine oturur.
    /// </summary>
    public static byte[] StructuralDxf(DxfSampleOptions s)
    {
        var w = new SampleWriter(s, [("AKS", 1), ("KOLON", 4), ("KIRIS", 3), ("YAZI", 7)]);
        double x0 = s.X0 + s.SideYard,
            y0 = s.Y0 + s.FrontYard,
            bw = s.BuildingWidth,
            bd = s.BuildingDepth;
        var xs = Enumerable.Range(0, 4).Select(i => x0 + bw * i / 3).ToArray();
        var ys = Enumerable.Range(0, 5).Select(j => y0 + bd * j / 4).ToArray();
        const double Half = 0.25,
            Bubble = 0.6;
        for (var i = 0; i < xs.Length; i++)
        {
            w.Line("AKS", xs[i], y0 - 2, xs[i], y0 + bd + 2);
            w.Circle("AKS", xs[i], y0 - 2 - Bubble, Bubble);
            w.Text("YAZI", xs[i] - 0.2, y0 - 2 - Bubble - 0.25, 0.5, (i + 1).ToString(CultureInfo.InvariantCulture));
        }
        for (var j = 0; j < ys.Length; j++)
        {
            w.Line("AKS", x0 - 2, ys[j], x0 + bw + 2, ys[j]);
            w.Circle("AKS", x0 - 2 - Bubble, ys[j], Bubble);
            w.Text("YAZI", x0 - 2 - Bubble - 0.2, ys[j] - 0.25, 0.5, ((char)('A' + j)).ToString());
        }
        foreach (var x in xs)
        {
            foreach (var y in ys)
            {
                w.Polygon(
                    "KOLON",
                    (x - Half, y - Half),
                    (x + Half, y - Half),
                    (x + Half, y + Half),
                    (x - Half, y + Half)
                );
            }
        }
        // Kirişler kolon yüzleri arasında, akslar boyunca.
        foreach (var y in ys)
        {
            for (var i = 0; i + 1 < xs.Length; i++)
            {
                w.Line("KIRIS", xs[i] + Half, y, xs[i + 1] - Half, y);
            }
        }

        foreach (var x in xs)
        {
            for (var j = 0; j + 1 < ys.Length; j++)
            {
                w.Line("KIRIS", x, ys[j] + Half, x, ys[j + 1] - Half);
            }
        }
        // Başlıklar disipline göre farklı yükseklikte: üst üste açıldığında birbirinin üstüne binmez.
        w.Text("YAZI", x0, y0 + bd + 5, 0.9, "KOLON APLIKASYON PLANI");
        return w.Finish();
    }

    /// <summary>
    /// Örnek elektrik projesi (aydınlatma ve priz tesisatı): <see cref="Dxf"/> kat planının odalarına armatürler, duvarlara
    /// prizler, köşedeki panodan armatürlere tesisat hatları. Mimari projeyle aynı koordinat sistemindedir.
    /// </summary>
    public static byte[] ElectricalDxf(DxfSampleOptions s)
    {
        var w = new SampleWriter(s, [("ARMATUR", 2), ("PRIZ", 6), ("TESISAT", 1), ("PANO", 5), ("YAZI", 7)]);
        double x0 = s.X0 + s.SideYard,
            y0 = s.Y0 + s.FrontYard,
            bw = s.BuildingWidth,
            bd = s.BuildingDepth;
        // Kat planındaki bölmelerin (Dxf) oda ortaları: sol alt, sol üst, sağ üst, sağ alt.
        var rooms = new (double X, double Y)[]
        {
            (x0 + bw * 0.225, y0 + bd * 0.275),
            (x0 + bw * 0.225, y0 + bd * 0.775),
            (x0 + bw * 0.725, y0 + bd * 0.675),
            (x0 + bw * 0.725, y0 + bd * 0.175),
        };
        var (px, py) = (x0 + 0.6, y0 + 0.4);
        w.Polygon("PANO", (px - 0.4, py - 0.2), (px + 0.4, py - 0.2), (px + 0.4, py + 0.2), (px - 0.4, py + 0.2));
        w.Text("YAZI", px - 0.4, py + 0.4, 0.35, "PANO");
        for (var i = 0; i < rooms.Length; i++)
        {
            var (x, y) = rooms[i];
            w.Circle("ARMATUR", x, y, 0.3);
            w.Line("ARMATUR", x - 0.21, y - 0.21, x + 0.21, y + 0.21);
            w.Line("ARMATUR", x - 0.21, y + 0.21, x + 0.21, y - 0.21);
            w.Text("YAZI", x + 0.4, y + 0.3, 0.35, $"L{i + 1}");
            // Panodan önce yatay, sonra düşey giden tesisat hattı.
            w.Line("TESISAT", px + 0.4, py, x, py + 0.3 * (i + 1));
            w.Line("TESISAT", x, py + 0.3 * (i + 1), x, y - 0.3);
        }
        // Prizler: duvara yaslanmış yarım daireler.
        foreach (
            var (x, y, angle) in new (double, double, double)[]
            {
                (x0 + bw * 0.1, y0, 0),
                (x0 + bw * 0.35, y0, 0),
                (x0, y0 + bd * 0.4, 270),
                (x0, y0 + bd * 0.8, 270),
                (x0 + bw, y0 + bd * 0.6, 90),
                (x0 + bw, y0 + bd * 0.15, 90),
                (x0 + bw * 0.6, y0 + bd, 180),
                (x0 + bw * 0.2, y0 + bd, 180),
            }
        )
        {
            w.Arc("PRIZ", x, y, 0.25, angle, angle + 180);
        }

        w.Text("YAZI", x0, y0 + bd + 3.5, 0.9, "AYDINLATMA VE PRIZ TESISATI");
        return w.Finish();
    }

    /// <summary>Örnek çizimler için yalın R12 ASCII DXF yazıcısı: başlık (sürüm, birim, parsel sınırı), katman tablosu ve varlıklar.</summary>
    private sealed class SampleWriter
    {
        private readonly StringBuilder _sb = new();

        public SampleWriter(DxfSampleOptions s, IReadOnlyList<(string Name, int Color)> layers)
        {
            C(0, "SECTION");
            C(2, "HEADER");
            C(9, "$ACADVER");
            C(1, s.Version);
            C(9, "$INSUNITS");
            C(70, s.Unit.ToString(CultureInfo.InvariantCulture));
            C(9, "$EXTMIN");
            C(10, F(s.X0));
            C(20, F(s.Y0));
            C(30, "0");
            C(9, "$EXTMAX");
            C(10, F(s.X0 + s.ParcelWidth));
            C(20, F(s.Y0 + s.ParcelDepth));
            C(30, "0");
            C(0, "ENDSEC");
            C(0, "SECTION");
            C(2, "TABLES");
            C(0, "TABLE");
            C(2, "LAYER");
            C(70, layers.Count.ToString(CultureInfo.InvariantCulture));
            foreach (var (name, color) in layers)
            {
                C(0, "LAYER");
                C(2, name);
                C(70, "0");
                C(62, color.ToString(CultureInfo.InvariantCulture));
                C(6, "CONTINUOUS");
            }
            C(0, "ENDTAB");
            C(0, "ENDSEC");
            C(0, "SECTION");
            C(2, "ENTITIES");
        }

        private void C(int code, string value) => _sb.Append(code).Append("\r\n").Append(value).Append("\r\n");

        public void Line(string layer, double x1, double y1, double x2, double y2)
        {
            C(0, "LINE");
            C(8, layer);
            C(10, F(x1));
            C(20, F(y1));
            C(30, "0");
            C(11, F(x2));
            C(21, F(y2));
            C(31, "0");
        }

        public void Polygon(string layer, params (double X, double Y)[] points)
        {
            C(0, "POLYLINE");
            C(8, layer);
            C(66, "1");
            C(10, "0");
            C(20, "0");
            C(30, "0");
            C(70, "1");
            foreach (var (x, y) in points)
            {
                C(0, "VERTEX");
                C(8, layer);
                C(10, F(x));
                C(20, F(y));
                C(30, "0");
            }
            C(0, "SEQEND");
            C(8, layer);
        }

        public void Circle(string layer, double x, double y, double r)
        {
            C(0, "CIRCLE");
            C(8, layer);
            C(10, F(x));
            C(20, F(y));
            C(30, "0");
            C(40, F(r));
        }

        public void Arc(string layer, double x, double y, double r, double a1, double a2)
        {
            C(0, "ARC");
            C(8, layer);
            C(10, F(x));
            C(20, F(y));
            C(30, "0");
            C(40, F(r));
            C(50, F(a1 % 360));
            C(51, F(a2 % 360));
        }

        public void Text(string layer, double x, double y, double h, string text)
        {
            C(0, "TEXT");
            C(8, layer);
            C(10, F(x));
            C(20, F(y));
            C(30, "0");
            C(40, F(h));
            C(1, text);
        }

        public byte[] Finish()
        {
            C(0, "ENDSEC");
            C(0, "EOF");
            return Encoding.ASCII.GetBytes(_sb.ToString());
        }
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

    /// <summary>Standart Type1 yazı tipinde gösterilebilmesi için Türkçe karakterleri ASCII karşılıklarına çevirir.</summary>
    public static string Ascii(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            sb.Append(
                c switch
                {
                    'ı' => 'i',
                    'İ' => 'I',
                    'ş' => 's',
                    'Ş' => 'S',
                    'ğ' => 'g',
                    'Ğ' => 'G',
                    'ü' => 'u',
                    'Ü' => 'U',
                    'ö' => 'o',
                    'Ö' => 'O',
                    'ç' => 'c',
                    'Ç' => 'C',
                    'â' => 'a',
                    'Â' => 'A',
                    'î' => 'i',
                    'Î' => 'I',
                    'û' => 'u',
                    'Û' => 'U',
                    '·' => '-',
                    '²' => '2',
                    _ when c < 128 => c,
                    _ => '?',
                }
            );
        }
        return sb.ToString();
    }
}
