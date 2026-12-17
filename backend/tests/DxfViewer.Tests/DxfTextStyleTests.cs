using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Yazı stilleri: genişlik çarpanı ve yazı tipi.</summary>
public class DxfTextStyleTests
{
    /// <summary>
    /// Gerçek dosyadaki stiller: "Annotative" 0,8 genişlikte; "1" eski Türkçe takma adla ("Arial Tur"); "Mİ" kalın
    /// (genişletilmiş veride bayrak 0x2000000); diğerleri aile adı olmadan yalnızca yazı tipi dosyasıyla.
    /// </summary>
    private const string Styles =
        "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nSTYLE\n" +
        "0\nSTYLE\n5\n11\n2\nStandard\n70\n0\n40\n0\n41\n1.0\n50\n0\n3\narial.ttf\n1001\nACAD\n1000\nArial\n1071\n34\n" +
        "0\nSTYLE\n5\n12\n2\nAnnotative\n70\n0\n40\n0\n41\n0.8\n50\n0\n3\narial.ttf\n1001\nACAD\n1000\nArial\n1071\n34\n" +
        "0\nSTYLE\n5\n13\n2\n1\n70\n0\n40\n0\n41\n1.0\n50\n0\n3\narial.ttf\n1001\nACAD\n1000\nArial Tur\n1071\n41506\n" +
        "0\nSTYLE\n5\n14\n2\nMİ\n70\n0\n40\n0\n41\n1.0\n50\n0\n3\nswisscb.ttf\n1001\nACAD\n1000\nSwis721 Cn BT\n1071\n33554466\n" +
        "0\nSTYLE\n5\n15\n2\nKALIN\n70\n0\n40\n0\n41\n1.0\n50\n0\n3\ntimesbd.ttf\n" +
        "0\nSTYLE\n5\n16\n2\nMES.MYZ\n70\n0\n40\n0\n41\n0.65\n50\n0\n3\nMS PGothic.ttf\n" +
        "0\nSTYLE\n5\n17\n2\nSIMPLEX\n70\n0\n40\n0\n41\n1.0\n50\n0\n3\nsimplex.shx\n" +
        "0\nENDTAB\n0\nENDSEC\n";

    private static DxfDrawing Read(string entities, string blocks = "") =>
        DxfParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(Styles + blocks + "0\nSECTION\n2\nENTITIES\n" + entities + "0\nENDSEC\n0\nEOF\n")));

    private static string Text(string widthFactor = "", string handle = "A1", string layer = "YAZI", string style = "Standard") =>
        $"0\nTEXT\n5\n{handle}\n8\n{layer}\n10\n0\n20\n0\n40\n2\n1\nKAT HOLÜ\n{widthFactor}7\n{style}\n";

    private static string MText(string text, string style = "Annotative") =>
        $"0\nMTEXT\n5\nB1\n8\nYAZI\n10\n0\n20\n0\n40\n2\n71\n1\n1\n{text}\n7\n{style}\n";

    [Fact]
    public void Text_and_attribute_keep_their_own_width_factor()
    {
        Assert.Equal(0.65, Read(Text("41\n0.65\n")).Entities[0].WidthFactor);
        Assert.Null(Read(Text()).Entities[0].WidthFactor);        // varsayılan 1
        Assert.Null(Read(Text("41\n1.0\n")).Entities[0].WidthFactor);
    }

    [Fact]
    public void Mtext_uses_the_style_width_unless_the_text_starts_with_a_width_code()
    {
        Assert.Equal(0.8, Read(MText("Islak hacim")).Entities[0].WidthFactor);
        Assert.Null(Read(MText("Islak hacim", style: "Standard")).Entities[0].WidthFactor);
        Assert.Null(Read(MText("Islak hacim", style: "TANIMSIZ")).Entities[0].WidthFactor);

        var coded = Read(MText("{\\fArial|b0|i0|c162|p34;\\W0.5;Islak\\Phacim}")).Entities[0];
        Assert.Equal((0.5, "Islak\nhacim"), (coded.WidthFactor!.Value, coded.Text));
        Assert.Equal(0.4, Read(MText("\\W0.5x;Islak hacim")).Entities[0].WidthFactor!.Value, 9); // stile göre: 0,8 × 0,5
        // Yazının ortasındaki kod yalnızca bir bölümü etkiler: bütünün çarpanı stilinki kalır.
        Assert.Equal(0.8, Read(MText("Islak \\W0.5;hacim")).Entities[0].WidthFactor);
    }

    [Fact]
    public void Unequal_block_scale_changes_the_width_factor()
    {
        var block = "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nETIKET\n70\n0\n10\n0\n20\n0\n" + Text("41\n0.8\n", layer: "0") +
                    "0\nENDBLK\n8\n0\n0\nENDSEC\n";
        var stretched = Read("0\nINSERT\n5\nC1\n8\nPAFTA\n2\nETIKET\n10\n0\n20\n0\n41\n3\n42\n1.5\n", block).Entities[0];
        Assert.Equal(3.0, stretched.Height!.Value, 9);           // 2 × 1,5 (yazının yukarı yönü)
        Assert.Equal(1.6, stretched.WidthFactor!.Value, 9);      // 0,8 × 3 / 1,5

        var uniform = Read("0\nINSERT\n5\nC1\n8\nPAFTA\n2\nETIKET\n10\n0\n20\n0\n41\n2\n42\n2\n", block).Entities[0];
        Assert.Equal(0.8, uniform.WidthFactor!.Value, 9);
        Assert.Equal("Arial", uniform.Font);                     // yazı tipi blokta değişmez
    }

    [Fact]
    public void Text_size_narrows_with_the_width_factor()
    {
        var (width, height, lines) = DxfGeometry.TextSize("ABCDE", 2, widthFactor: 0.5);
        Assert.Equal((3.0, 2.0, 1), (Math.Round(width, 9), height, lines));
        // Dar harflerle kaydırma genişliğine daha çok karakter sığar: 3 / (2 × 0,6 × 0,5) = 5.
        Assert.Equal(1, DxfGeometry.TextSize("ABCDE", 2, wrap: 3, widthFactor: 0.5).Lines);
        Assert.Equal(3, DxfGeometry.TextSize("ABCDE", 2, wrap: 3).Lines);
    }

    [Theory]
    [InlineData("Standard", "Arial", false)]
    [InlineData("1", "Arial", false)]                  // "Arial Tur": eski Türkçe karakter kümesi takma adı
    [InlineData("Mİ", "Swis721 Cn BT", true)]          // genişletilmiş verideki kalın bayrağı
    [InlineData("KALIN", "Times New Roman", true)]     // aile adı yok: timesbd.ttf
    [InlineData("MES.MYZ", "MS PGothic", false)]       // tanınmayan TrueType dosyası: dosya adı
    [InlineData("SIMPLEX", "simplex.shx", false)]      // SHX: dosya adı (görüntüleyici yazı tipini sunucudan ister)
    [InlineData("TANIMSIZ", null, false)]
    public void Text_takes_the_font_of_its_style(string style, string? font, bool bold)
    {
        var v = Read(Text(style: style)).Entities[0];
        Assert.Equal((font, bold, false), (v.Font, v.Bold, v.Italic));
    }

    [Fact]
    public void Mtext_font_code_at_the_start_overrides_the_style_font()
    {
        var title = Read(MText("{\\fTimes New Roman|b1|i1|c162|p18;BAŞLIK}")).Entities[0];
        Assert.Equal(("Times New Roman", true, true, "BAŞLIK"), (title.Font, title.Bold, title.Italic, title.Text));
        Assert.Equal("romans.shx", Read(MText("\\FRomanS.SHX;NOT")).Entities[0].Font);
        Assert.Equal("txt.shx", Read(MText("\\Ftxt|c0;NOT")).Entities[0].Font);          // uzantısız: SHX
        // Ortadaki kod yalnızca bir bölümü etkiler: bütünün yazı tipi stilinki kalır.
        var mixed = Read(MText("Not: {\\fTimes New Roman|b1|i0|c162|p18;önemli}")).Entities[0];
        Assert.Equal(("Arial", false), (mixed.Font, mixed.Bold));
    }

    /// <summary>
    /// Gerçek dosyadaki "PLAN Ö:1/50" başlığı: kendi kaydında yön yok (yatay). Arkasındaki "101 Embedded Object" bölümünde
    /// 10 yön (1, 0), 11/21 konumdur; konum yön sanılırsa yazı atan(36739 / 61976) ≈ 30,7° eğik çizilir.
    /// </summary>
    [Theory]
    [InlineData("", null)]
    [InlineData("11\n0\n21\n1\n31\n0\n", 90.0)]   // kendi yön vektörü varsa o geçerlidir
    public void Mtext_ignores_its_embedded_object_section(string direction, double? angle)
    {
        var v = Read("0\nMTEXT\n5\nAEC53A\n8\nMalzeme KGK\n10\n61975.95\n20\n36739.35\n30\n0\n40\n15.6\n41\n106.95\n46\n0\n71\n1\n72\n5\n" +
                     "1\n{\\fTimes New Roman|b1|i0|c162|p18;\\H0.91667x;PLAN Ö:1/50}\n7\nStandard\n" + direction + "73\n1\n44\n1.0\n" +
                     "101\nEmbedded Object\n70\n1\n10\n1.0\n20\n0.0\n30\n0.0\n11\n61975.95\n21\n36739.35\n31\n0.0\n" +
                     "40\n106.95\n41\n0.0\n42\n85.9\n43\n18.46\n71\n2\n72\n1\n44\n106.95\n45\n325.0\n73\n0\n74\n0\n46\n0.0\n").Entities[0];
        Assert.Equal(angle, v.Angle is { } a ? Math.Round(a, 9) : null);
        Assert.Equal((61975.95, 36739.35), (v.Points[0].X, v.Points[0].Y));
        Assert.Equal((1, 106.95, "PLAN Ö:1/50"), (v.Attachment, v.Width, v.Text));
        Assert.Equal(15.6 * 0.91667, v.Height!.Value, 9);     // baştaki \H0.91667x; yazının tamamını kapsar
    }

    [Theory]
    [InlineData("\\H0.5x;Islak hacim", 1.0)]
    [InlineData("{\\fArial|b0|i0|c162|p34;\\H2.5;Islak\\Phacim}", 2.5)]   // mutlak
    [InlineData("{\\H1.0475x;\\L\\C2;ANTRE }\\Pmetin", 2.0)]            // yalnız başlığı büyütür: yazının boyu değişmez
    [InlineData("{{\\H2x;A}B}", 2.0)]
    [InlineData("Islak \\H0.5x;hacim", 2.0)]                                 // ortadaki kod
    public void Mtext_height_code_at_the_start_applies_when_it_covers_the_whole_text(string text, double height) =>
        Assert.Equal(height, Read(MText(text)).Entities[0].Height!.Value, 9);

    private static string Paragraphs(string text, int attachment = 1, string width = "") =>
        $"0\nMTEXT\n5\nB1\n8\nYAZI\n10\n0\n20\n0\n40\n2\n{width}71\n{attachment}\n1\n{text}\n7\nStandard\n";

    /// <summary>
    /// Paragraf hizası (\p…q): o paragraftan başlayarak sonrakilere geçer; iki yana (j) ve dağıtılmış (d) sola sayılır.
    /// Bağlantı noktasının sütunuyla aynıysa alan boştur. Gerçek dosyada 200 sol üst bağlantılı yazı "\pxqc;" ile ortalıdır.
    /// </summary>
    [Theory]
    [InlineData("\\pxqc;60x60 Seramik\\P(15.385.1028)", 1, "cc")]
    [InlineData("\\pxqr;A", 1, "r")]
    [InlineData("\\pxql;A", 1, null)]
    [InlineData("A\\P\\pxqc;B\\PC", 1, "lcc")]                       // sonraki paragraflara geçer
    [InlineData("{\\pxqc;A}\\PB", 1, "cc")]                         // ayraç kapanınca bitmez
    [InlineData("\\pxi-5.31667,l5.31667,qj;A\\PB", 1, null)]        // iki yana: sola
    [InlineData("\\pxsm1,qd;A", 1, null)]                           // dağıtılmış: sola
    [InlineData("\\pi-1,l1;A", 1, null)]                            // yalnız girinti
    [InlineData("\\pxqc;{A\\P\\pq*;B\\P\\pqc;C}", 1, "clc")]          // q*: varsayılana (bağlantı sütunu) döner
    [InlineData("A\\PB", 2, null)]                                  // kod yok: bağlantı noktasının sütunu
    [InlineData("\\pxql;A\\PB", 2, "ll")]
    [InlineData("\\pxqc;A", 2, null)]
    [InlineData("A\\P\\pxql;B", 9, "rl")]
    public void Mtext_paragraph_alignment_follows_its_paragraph_codes(string text, int attachment, string? alignment)
    {
        var v = Read(Paragraphs(text, attachment)).Entities[0];
        Assert.Equal(alignment, v.Alignment);
        Assert.Equal(alignment?.Length ?? v.Text!.Split('\n').Length, v.Text!.Split('\n').Length);   // paragraf başına bir harf
    }

    [Fact]
    public void Aligned_text_box_covers_its_whole_column()
    {
        // Sol üst bağlantılı, 100 genişlikte ortalı "AB": AutoCAD satırı 50'ye ortalar; kutu sütunun tamamıdır.
        var centered = new DxfView(Read(Paragraphs("\\pxqc;AB", width: "41\n100\n")));
        Assert.Single(centered.Query(49, -1, 51, 0, 0.01, 100).Entities);
        Assert.Empty(new DxfView(Read(Paragraphs("AB", width: "41\n100\n"))).Query(49, -1, 51, 0, 0.01, 100).Entities);
    }

    [Fact]
    public void Paragraph_alignment_survives_the_cache_and_changing_it_is_a_change()
    {
        var c = Read(Paragraphs("\\pxqc;A\\PB"));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        Assert.Equal("cc", DxfBinary.Read(entry)!.Entities[0].Alignment);

        Assert.Empty(DxfCompare.Compare(c, Read(Paragraphs("\\pxqc;A\\PB"))).Changes);
        var moved = Assert.Single(DxfCompare.Compare(c, Read(Paragraphs("\\pxqr;A\\PB"))).Changes);
        Assert.Equal((DxfChangeKind.Changed, "MTEXT"), (moved.Kind, moved.Type));
    }

    /// <summary>
    /// Gerçek dosyadaki oda bitiş listeleri: asılı girinti (ilk satır solda, sonrakiler 5,31667 yazı yüksekliğinde) ve
    /// etiketle açıklama arasında sekme (^I). Biçim sonraki paragraflara geçer; aynı biçimi paylaşan paragraflar aynı
    /// örnektir.
    /// </summary>
    [Fact]
    public void Mtext_paragraph_indents_and_tabs_carry_forward()
    {
        var v = Read(Paragraphs("{\\L\\C2;ANTRE }\\P\\pxi-5.31667,l5.31667,qj;Döşeme^I:Tesviye\\PDuvar^I:Sıva")).Entities[0];
        Assert.Equal("ANTRE \nDöşeme\t:Tesviye\nDuvar\t:Sıva", v.Text);
        var p = v.Paragraphs!;
        Assert.Equal(3, p.Count);
        Assert.Equal((0.0, 0.0, 0.0, 0, 8.0), (p[0].Indent, p[0].Left, p[0].Right, p[0].Tabs.Count, p[0].TabSize));   // varsayılan sekme: 4 × 2
        Assert.Equal((-10.63334, 10.63334, 0.0), (p[1].Indent, p[1].Left, p[1].Right));                                  // 5,31667 × 2
        Assert.Same(p[1], p[2]);
        Assert.Null(v.Alignment);                                                                                         // iki yana: sola
    }

    /// <summary>
    /// Genişletilmiş biçimde ("\px…") girintiler yazı yüksekliğinin (2) katıdır ve ilk "\px" kodundan sonra "x"siz
    /// kodlar da öyledir. Hiç "\px" kodu olmayan eski biçimde çizim birimidir: gerçek dosyada aynı etiketin 50 ve 0,5
    /// yükseklikteki kopyalarında değerler de 100 kat farklıdır (26,15367 ve 0,26154).
    /// </summary>
    [Theory]
    [InlineData("\\pi26.15367;KAZAN DAİRESİ\\P\\pi183.30151;ÇIKIŞI", "26.15367/0/0 183.30151/0/0")]
    [InlineData("\\pxl5.3167;HİLTON LAVABO DETAYI", "0/10.6334/0")]
    [InlineData("\\pxi-1,l1,r2;A\\P\\pi*,l*,r*,q*,t;B", "-2/2/4 0/0/0")]               // "*" varsayılana döndürür
    [InlineData("\\pxi-3,l4t4;1.^Iilk\\P2.^Iikinci", "-6/8/0 -6/8/0")]                  // virgülsüz seçenekler
    [InlineData("\\pxqc;A\\P\\pi-2,l2;B", "0/0/0 -4/4/0")]                              // "\px"ten sonra "x"siz kod da
    [InlineData("\\pi3;A\\P\\pxqc;B\\P\\pi3;C", "3/0/0 3/0/0 6/0/0")]                   // "\px"ten önceki çizim birimi
    [InlineData("\\pxsm1,qd;A", null)]                                                  // satır aralığı okunmaz
    [InlineData("A^IB", "0/0/0")]                                                       // kodsuz sekme: varsayılan duraklar
    [InlineData("A ^ 2", null)]                                                         // şapkanın kendisi
    public void Mtext_paragraph_indent_units_follow_the_code_format(string text, string? indents)
    {
        var p = Read(Paragraphs(text)).Entities[0].Paragraphs;
        Assert.Equal(indents, p is null ? null : string.Join(' ', p.Select(f =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{f.Indent}/{f.Left}/{f.Right}"))));
    }

    [Theory]
    [InlineData("\\pxt16;A", new[] { 32.0 })]                                           // yazı yüksekliğinin (2) katı
    [InlineData("\\pxi-3,l4t4;A", new[] { 8.0 })]
    [InlineData("\\pxt20,c8,r12.5;A", new[] { 16.0, 25.0, 40.0 })]                      // ortalı/sağa duraklar sol sayılır
    [InlineData("\\pxt16;A\\P\\pt;B", new[] { 32.0 })]                                  // ilk paragrafın durakları
    [InlineData("\\pt16;A", new[] { 16.0 })]                                            // eski biçim: çizim birimi
    public void Mtext_tab_stops_are_read_in_order(string text, double[] tabs) =>
        Assert.Equal(tabs, Read(Paragraphs(text)).Entities[0].Paragraphs![0].Tabs);

    /// <summary>
    /// Gerçek dosyadan (750 yükseklik): aynı ortalanmış etiket "\px" biçiminde "\pxi4.78113", eski biçimde
    /// "\pi3585.8475" yazar ve ikisi de satırı 3585,85'e kaydırır. 30 yükseklikteki "\pxi17" satırı 510'a kaydırır;
    /// sekmesi girintiden değil sütunun sol kenarından sayılan 120'lik ızgaraya (4 × 30) gider.
    /// </summary>
    [Fact]
    public void Extended_paragraph_codes_scale_with_the_mtext_height()
    {
        static DxfParagraph First(string text, double height) =>
            Read(Paragraphs(text).Replace("40\n2\n", $"40\n{height.ToString(System.Globalization.CultureInfo.InvariantCulture)}\n"))
                .Entities[0].Paragraphs![0];
        Assert.Equal(3585.8475, First("\\pxi4.78113;C6-A, C6-B\\PC7-A, C7-B", 750).Indent, 6);
        Assert.Equal(3585.8475, First("\\pi3585.8475;{\\H0.64x;(50 M²- 4 ADET)}", 750).Indent, 6);
        var title = First("\\pxi17;A4 BLOK^IMİMARİ AVAN PROJE", 30);
        Assert.Equal((510.0, 0.0, 120.0), (title.Indent, title.Left, title.TabSize));
        // Satır içi \H değil, MTEXT'in kendi yüksekliği: "\H0.91667x" (13,75) sonrası da 15'in katı.
        Assert.Equal(-79.75005, First("\\pxi-5.31667,l5.31667;{\\H0.91667x;Döşeme^I:Tesviye}", 15).Indent, 6);
    }

    [Fact]
    public void Text_keeps_its_tab_and_caret_escapes_decoded()
    {
        Assert.Equal("A\tB ^2", Read(Paragraphs("A^IB ^ 2")).Entities[0].Text);
        // Alt çizgi, üst çizgi ve üstü çizili aç/kapa kodları noktalı virgülsüzdür.
        Assert.Equal("ANTRE altı çizili", Read(Paragraphs("\\LANTRE\\l \\Oaltı\\o \\Kçizili\\k")).Entities[0].Text);
    }

    [Fact]
    public void Block_scale_scales_paragraph_indents()
    {
        var block = "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nLISTE\n70\n0\n10\n0\n20\n0\n" +
                    Paragraphs("\\pxi-5,l5,t10;A^IB\\PC").Replace("8\nYAZI", "8\n0") + "0\nENDBLK\n8\n0\n0\nENDSEC\n";
        var p = Read("0\nINSERT\n5\nC1\n8\nPAFTA\n2\nLISTE\n10\n0\n20\n0\n41\n3\n42\n3\n", block).Entities[0].Paragraphs!;
        Assert.Equal((-30.0, 30.0, 24.0), (p[0].Indent, p[0].Left, p[0].TabSize));                // 5 × 2 yükseklik × 3
        Assert.Equal([60.0], p[0].Tabs);
        Assert.Same(p[0], p[1]);
    }

    [Fact]
    public void Indented_text_box_starts_at_its_indent()
    {
        // "AB" 2 yükseklikte ~2,4 birim; 25 × 2 = 50 birim sol girintiyle 50..52,4 arasında.
        Assert.Single(new DxfView(Read(Paragraphs("\\pxl25;AB"))).Query(51, -1, 52, 0, 0.01, 100).Entities);
        Assert.Empty(new DxfView(Read(Paragraphs("AB"))).Query(51, -1, 52, 0, 0.01, 100).Entities);
        // Girinti kaydırma genişliğini daraltır: 12,5 genişliğe "AAAAAAAAAA" (10 × 1,2) sığar, 4 girintiyle iki satır olur.
        Assert.Equal(1, DxfGeometry.TextSize("AAAAAAAAAA", 2, wrap: 12.5).Lines);
        Assert.Equal(2, DxfGeometry.TextSize("AAAAAAAAAA", 2, wrap: 12.5, paragraphs: [new DxfParagraph(0, 4, 0, [], 8)]).Lines);
    }

    [Fact]
    public void Paragraph_indents_survive_the_cache_and_changing_them_is_a_change()
    {
        var c = Read(Paragraphs("\\pxi-5,l5,t7,9;A^IB\\PC\\P\\pi0;D"));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        var p = DxfBinary.Read(entry)!.Entities[0].Paragraphs!;
        Assert.Equal((-10.0, 10.0, 8.0), (p[0].Indent, p[0].Left, p[0].TabSize));
        Assert.Equal([14.0, 18.0], p[0].Tabs);
        Assert.Same(p[0], p[1]);
        Assert.Equal((0.0, 10.0), (p[2].Indent, p[2].Left));

        Assert.Empty(DxfCompare.Compare(c, Read(Paragraphs("\\pxi-5,l5,t7,9;A^IB\\PC\\P\\pi0;D"))).Changes);
        var moved = Assert.Single(DxfCompare.Compare(c, Read(Paragraphs("\\pxi-5,l6,t7,9;A^IB\\PC\\P\\pi0;D"))).Changes);
        Assert.Equal((DxfChangeKind.Changed, "MTEXT"), (moved.Kind, moved.Type));
    }

    private static string Flagged(string codes, string extra = "") =>
        $"0\nTEXT\n5\nA1\n8\nYAZI\n10\n5\n20\n0\n40\n2\n1\nBALKON\n{codes}7\nStandard\n{extra}";

    /// <summary>
    /// Oluşturma bayrakları (71): 2 ters, 4 baş aşağı. Baş aşağı yazı 180° döndürülmüş ters yazıdır; ikisi birden
    /// 180° döndürülmüş düz yazıdır (gerçek dosyada 71 = 6 olan oda etiketleri düz okunur).
    /// </summary>
    [Theory]
    [InlineData("", null, false)]
    [InlineData("71\n2\n", null, true)]
    [InlineData("50\n180\n71\n2\n", 180.0, true)]
    [InlineData("71\n4\n", 180.0, true)]
    [InlineData("50\n270\n71\n4\n", 90.0, true)]
    [InlineData("50\n180\n71\n6\n", null, false)]
    [InlineData("50\n90\n71\n6\n", 270.0, false)]
    public void Generation_flags_make_the_text_backward(string codes, double? angle, bool backward)
    {
        var v = Read(Flagged(codes)).Entities[0];
        Assert.Equal((angle, backward), (v.Angle, v.Backward));
    }

    [Fact]
    public void Backward_text_extends_to_the_other_side_of_its_position()
    {
        // "BALKON": 6 karakter × 0,6 × 2 = 7,2 birim; düz yazı 5..12,2, ters yazı -2,2..5 arasında.
        Assert.Single(new DxfView(Read(Flagged("71\n2\n"))).Query(-2, 0.5, -1, 1, 0.01, 100).Entities);
        Assert.Empty(new DxfView(Read(Flagged(""))).Query(-2, 0.5, -1, 1, 0.01, 100).Entities);
        Assert.Single(new DxfView(Read(Flagged(""))).Query(11, 0.5, 12, 1, 0.01, 100).Entities);
    }

    /// <summary>
    /// Aynalanmış blok (negatif ölçek) içindeki yazının harfleri de aynalanır: AutoCAD'in MIRRTEXT ayarı blok içeriğine
    /// uygulanmaz. Ters yazı yine dönüşmüş yönde akar; aynalanmış bloktaki ters yazı düz okunur.
    /// </summary>
    [Theory]
    [InlineData("-1", "1", "", null, true)]          // dikey eksende aynalama: harfler -X yönünde akar
    [InlineData("1", "-1", "", 180.0, true)]         // yatay eksende aynalama: harfler +X'te, baş aşağı
    [InlineData("-1", "1", "71\n2\n", null, false)]  // ters yazı aynalanınca düzelir
    [InlineData("-1", "-1", "", 180.0, false)]       // iki eksende birden: 180° döndürme
    public void Mirrored_block_flips_its_texts(string scaleX, string scaleY, string codes, double? angle, bool backward)
    {
        var block = "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nETIKET\n70\n0\n10\n0\n20\n0\n" +
                    Flagged(codes).Replace("8\nYAZI\n", "8\n0\n") + "0\nENDBLK\n8\n0\n0\nENDSEC\n";
        var v = Read($"0\nINSERT\n5\nC1\n8\nPAFTA\n2\nETIKET\n10\n0\n20\n0\n41\n{scaleX}\n42\n{scaleY}\n", block).Entities[0];
        Assert.Equal((angle, backward), (v.Angle is { } a ? Math.Round(a, 9) : null, v.Backward));
        Assert.Equal((5.0 * double.Parse(scaleX), 0.0), (v.Points[0].X, v.Points[0].Y));
        Assert.Equal(2.0, v.Height!.Value, 9);
    }

    [Fact]
    public void Text_seen_from_below_is_backward()
    {
        // Uzama yönü -Z: nesne koordinatında X dünyada -X'tir; yazı aynalanmış görünür.
        var v = Read(Flagged("", "210\n0\n220\n0\n230\n-1\n")).Entities[0];
        Assert.Equal((-5.0, (double?)null, true), (v.Points[0].X, v.Angle, v.Backward));
    }

    [Fact]
    public void Backward_text_survives_the_cache_and_flipping_it_is_a_change()
    {
        var c = Read(Flagged("71\n2\n"));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        Assert.True(DxfBinary.Read(entry)!.Entities[0].Backward);

        Assert.Empty(DxfCompare.Compare(c, Read(Flagged("71\n2\n"))).Changes);
        var flipped = Assert.Single(DxfCompare.Compare(c, Read(Flagged(""))).Changes);
        Assert.Equal((DxfChangeKind.Changed, "TEXT"), (flipped.Kind, flipped.Type));
    }

    [Fact]
    public void Text_style_survives_the_cache_and_a_changed_style_is_a_change()
    {
        var c = Read(Text("41\n0.8\n", style: "Mİ"));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        var loaded = DxfBinary.Read(entry)!.Entities[0];
        Assert.Equal((0.8, "Swis721 Cn BT", true, false), (loaded.WidthFactor!.Value, loaded.Font, loaded.Bold, loaded.Italic));

        Assert.Empty(DxfCompare.Compare(c, Read(Text("41\n0.8\n", style: "Mİ"))).Changes);
        var narrower = Assert.Single(DxfCompare.Compare(c, Read(Text("41\n0.7\n", style: "Mİ"))).Changes);
        Assert.Equal((DxfChangeKind.Changed, "TEXT"), (narrower.Kind, narrower.Type));
        var otherFont = Assert.Single(DxfCompare.Compare(c, Read(Text("41\n0.8\n", style: "KALIN"))).Changes);
        Assert.Equal(DxfChangeKind.Changed, otherFont.Kind);
    }
}
