using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

public class DxfMultiLeaderTests
{
    private static DxfDrawing Read(string entities, string tables = "", string blocks = "") =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(tables + blocks + "0\nSECTION\n2\nENTITIES\n" + entities + "0\nENDSEC\n0\nEOF\n")
            )
        );

    private const int ByLayer = -1073741824,
        ByBlock = -1056964608; // AcCmColor: 0xC0000000, 0xC1000000
    private static readonly int Blue = unchecked((int)0xC3000005); // ACI 5

    /// <summary>
    /// Gerçek projedeki yapıda bir çoklu öncü: ok ucu (0, 40), son öncü noktası (0, 0), +X yönünde 32,5 kırık; yazı
    /// (33,5; 1,25) noktasında sol-orta (4) bağlantılı, 2,5 yüksekliğinde; ok boyu 4.
    /// </summary>
    private static string Leader(
        string layer = "NOTLAR",
        string extra = "",
        string context = "",
        int lineColor = ByBlock,
        int contentType = 2,
        string handle = "100"
    ) =>
        $"0\nMULTILEADER\n5\n{handle}\n330\n1F\n100\nAcDbEntity\n8\n{layer}\n62\n3\n160\n8\n310\n0011223344556677\n100\nAcDbMLeader\n270\n2\n"
        + "300\nCONTEXT_DATA{\n40\n1.0\n10\n32.5\n20\n0.0\n30\n0.0\n41\n2.5\n140\n4.0\n145\n1.0\n290\n1\n"
        + "304\n{\\fArial|b0|i0|c162|p34;A1 Sınıfı\\PYalıtım}\n11\n0.0\n21\n0.0\n31\n1.0\n340\n11\n12\n33.5\n22\n1.25\n32\n0.0\n"
        + $"13\n1.0\n23\n0.0\n33\n0.0\n42\n0.0\n43\n50.0\n171\n4\n90\n{ByLayer}\n296\n0\n"
        + context
        + "110\n0.0\n120\n0.0\n130\n0.0\n111\n1.0\n121\n0.0\n131\n0.0\n112\n0.0\n122\n1.0\n132\n0.0\n297\n0\n"
        + "302\nLEADER{\n290\n1\n291\n1\n10\n0.0\n20\n0.0\n30\n0.0\n11\n1.0\n21\n0.0\n31\n0.0\n90\n0\n40\n32.5\n"
        + "304\nLEADER_LINE{\n10\n0.0\n20\n40.0\n30\n0.0\n91\n0\n305\n}\n271\n0\n303\n}\n272\n9\n273\n9\n301\n}\n"
        + $"340\n12E\n90\n101047972\n170\n1\n91\n{lineColor}\n341\n14\n171\n-2\n290\n1\n291\n1\n41\n4.0\n42\n4.0\n172\n{contentType}\n"
        + $"343\n11\n173\n1\n95\n1\n174\n1\n175\n0\n92\n{ByLayer}\n292\n0\n93\n{ByBlock}\n10\n1.0\n20\n1.0\n30\n1.0\n43\n0.0\n"
        + extra;

    private static void AssertPoint(Point expected, Point actual) =>
        Assert.True(
            Math.Abs(expected.X - actual.X) < 1e-9 && Math.Abs(expected.Y - actual.Y) < 1e-9,
            $"Beklenen {expected}, bulunan {actual}"
        );

    [Fact]
    public void Multileader_expands_into_text_leader_line_dogleg_and_arrowhead()
    {
        var c = Read(Leader());
        Assert.Equal(0, c.UnsupportedEntityCount);
        var o = Assert.Single(c.Objects);
        Assert.Equal(("MULTILEADER", 0x100UL, 4), (o.Type, o.Handle, o.Count));

        var line = c.Entities.Single(v => v.Type == "LEADER" && v.Points[0].Y == 40);
        Assert.Equal([new Point(0, 40), new Point(0, 0)], line.Points);
        Assert.Equal(("NOTLAR", 3), (line.Layer, line.Color)); // BYBLOCK: çoklu öncünün rengi

        var dogleg = c.Entities.Single(v => v.Type == "LEADER" && v.Points[0].Y == 0);
        Assert.Equal([new Point(0, 0), new Point(32.5, 0)], dogleg.Points);

        // Dolu üçgen: ucu (0, 40), tabanı ok yönünde 4 birim geride, genişliği 4/3.
        var arrow = c.Entities.Single(v => v.Type == "SOLID");
        Assert.Equal("SOLID", arrow.Pattern);
        AssertPoint(new Point(0, 40), arrow.Points[0]);
        AssertPoint(new Point(-4.0 / 6, 36), arrow.Points[1]);
        AssertPoint(new Point(4.0 / 6, 36), arrow.Points[2]);

        var text = c.Entities.Single(v => v.Type == "MTEXT");
        Assert.Equal("A1 Sınıfı\nYalıtım", text.Text);
        Assert.Equal(new Point(33.5, 1.25), text.Points[0]);
        Assert.Equal((2.5, (int?)4, (double?)null), (text.Height!.Value, text.Attachment, text.Angle));
        Assert.Null(text.Color); // katman rengi
        Assert.Equal(50, text.Width); // bağlam verisindeki yazı genişliği (43)
    }

    [Fact]
    public void Multileader_colors_and_invisible_leaders_follow_the_record()
    {
        Assert.All(Read(Leader(lineColor: Blue)).Entities.Where(v => v.Type is "LEADER" or "SOLID"), v =>
            Assert.Equal(5, v.Color)
        );
        // Çizgi tipi 0: öncü görünmez, yalnızca yazı kalır.
        var hidden = Read(Leader().Replace("170\n1\n91", "170\n0\n91"));
        Assert.Equal("MTEXT", Assert.Single(hidden.Entities).Type);
    }

    [Fact]
    public void Custom_arrow_block_is_inserted_at_the_tip_with_arrow_size()
    {
        const string TablesSection =
            "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nBLOCK_RECORD\n0\nBLOCK_RECORD\n5\nA0\n2\n_Dot\n0\nENDTAB\n0\nENDSEC\n";
        const string BlocksSection =
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\n_Dot\n70\n0\n10\n0\n20\n0\n0\nCIRCLE\n8\n0\n10\n0\n20\n0\n40\n0.5\n0\nENDBLK\n0\nENDSEC\n";
        var c = Read(Leader(extra: "342\nA0\n"), TablesSection, BlocksSection);
        Assert.DoesNotContain(c.Entities, v => v.Type == "SOLID");
        var dot = c.Entities.Single(v => v.Type == "CIRCLE");
        AssertPoint(new Point(0, 40), dot.Points[0]);
        Assert.Equal(2, dot.Radius!.Value, 9); // 0,5 × ok boyu 4
        Assert.Equal("NOTLAR", dot.Layer);
    }

    [Fact]
    public void Multileader_inside_a_block_is_placed_with_the_reference()
    {
        var blocks =
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nDETAY\n70\n0\n10\n0\n20\n0\n"
            + Leader(layer: "0")
            + "0\nENDBLK\n0\nENDSEC\n";
        var c = Read("0\nINSERT\n5\n200\n8\nDETAYLAR\n2\nDETAY\n10\n100\n20\n0\n", blocks: blocks);
        Assert.Equal(0, c.UnsupportedEntityCount);
        Assert.Equal(4, c.Entities.Count);
        Assert.All(c.Entities, v => Assert.Equal("DETAYLAR", v.Layer));
        var text = c.Entities.Single(v => v.Type == "MTEXT");
        Assert.Equal(new Point(133.5, 1.25), text.Points[0]);
        Assert.Equal(4, text.Attachment);
    }

    [Fact]
    public void Block_content_is_inserted_with_scale_and_rotation()
    {
        const string TablesSection =
            "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nBLOCK_RECORD\n0\nBLOCK_RECORD\n5\nB1\n2\nBALON\n0\nENDTAB\n0\nENDSEC\n";
        const string BlocksSection =
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nBALON\n70\n0\n10\n0\n20\n0\n0\nLINE\n8\n0\n10\n0\n20\n0\n11\n1\n21\n0\n0\nENDBLK\n0\nENDSEC\n";
        // Blok içerik: (50, 50) noktasında, 2 kat, 90° (π/2 radyan) döndürülmüş.
        var c = Read(
            Leader(
                contentType: 1,
                context: "341\nB1\n15\n50\n25\n50\n35\n0\n16\n2\n26\n2\n36\n2\n46\n1.5707963267948966\n"
            ),
            TablesSection,
            BlocksSection
        );
        Assert.DoesNotContain(c.Entities, v => v.Type == "MTEXT");
        var line = c.Entities.Single(v => v.Type == "LINE");
        AssertPoint(new Point(50, 50), line.Points[0]);
        AssertPoint(new Point(50, 52), line.Points[1]);
    }

    [Fact]
    public void Mtext_attachment_point_moves_the_text_box()
    {
        // Orta-orta (5) bağlantılı, 2 yüksekliğinde 4 harflik yazı: tahmini genişlik 4,8; kutu (7,6; 9)–(12,4; 11).
        var c = Read("0\nMTEXT\n8\nYAZI\n10\n10\n20\n10\n40\n2\n71\n5\n1\nABCD\n");
        Assert.Equal(5, Assert.Single(c.Entities).Attachment);
        var g = new DxfView(c);
        Assert.Single(g.Query(7.7, 9.1, 8.0, 9.5, pixel: 0.001, max: 10).Entities);
        Assert.Empty(g.Query(12.6, 9, 14, 11, pixel: 0.001, max: 10).Entities); // konumdan başlasaydı 14,8'e uzanırdı
        // Bağlantı noktası yazılmamış MTEXT sol üst (1) bağlantılıdır.
        Assert.Equal(1, Read("0\nMTEXT\n8\nYAZI\n10\n0\n20\n0\n40\n2\n1\nX\n").Entities[0].Attachment);

        // Üç satır (\P), sol üst bağlantı, yükseklik 3: blok 3 + 2 × 5 = 13 birim aşağı iner.
        var lines = new DxfView(Read("0\nMTEXT\n8\nYAZI\n10\n0\n20\n0\n40\n3\n71\n1\n1\nAB\\PCD\\PEF\n"));
        Assert.Equal("AB\nCD\nEF", lines.Drawing.Entities[0].Text);
        var size = DxfGeometry.TextSize("AB\nCD\nEF", 3); // en uzun satır 2 harf × 3 × 0,6
        Assert.Equal((3.6, 13.0, 3), (Math.Round(size.Width, 9), Math.Round(size.Height, 9), size.Lines));
        Assert.Single(lines.Query(0.1, -12.5, 0.5, -12, pixel: 0.001, max: 10).Entities);
        Assert.Empty(lines.Query(0.1, 0.5, 0.5, 2, pixel: 0.001, max: 10).Entities);
    }

    [Fact]
    public void Mtext_wraps_at_its_width_and_the_width_scales_with_the_block()
    {
        // Genişlik 5, yükseklik 1: satıra 8 karakter sığar (0,6 × 1 tahminiyle); 14 karakterlik paragraf iki satır olur.
        var size = DxfGeometry.TextSize("AAAA BBBB CCCC", 1, 5);
        Assert.Equal(
            (4.8, Math.Round(1 + 5.0 / 3, 9), 2),
            (Math.Round(size.Width, 9), Math.Round(size.Height, 9), size.Lines)
        );

        const string BlocksSection =
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nNOT\n70\n0\n10\n0\n20\n0\n"
            + "0\nMTEXT\n8\n0\n10\n0\n20\n0\n40\n1\n41\n10\n71\n1\n1\nAAAA BBBB\n0\nENDBLK\n0\nENDSEC\n";
        var text = Read("0\nINSERT\n8\nNOTLAR\n2\nNOT\n10\n0\n20\n0\n41\n2\n42\n2\n", blocks: BlocksSection)
            .Entities.Single();
        Assert.Equal((20.0, 2.0), (text.Width!.Value, text.Height!.Value));
        // Genişliği yazılmamış MTEXT kaydırılmaz.
        Assert.Null(Read("0\nMTEXT\n8\nYAZI\n10\n0\n20\n0\n40\n2\n1\nX\n").Entities[0].Width);
    }

    [Fact]
    public void Binary_record_keeps_attachment_and_multileader_parts()
    {
        var c = Read(Leader());
        var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        var loaded = DxfBinary.Read(entry)!;
        Assert.Equal(
            c.Entities.Select(v => v with { Points = [] }),
            loaded.Entities.Select(v => v with { Points = [] })
        );
        Assert.Equal(c.Entities.SelectMany(v => v.Points), loaded.Entities.SelectMany(v => v.Points));
        Assert.Equal(c.Objects, loaded.Objects);
    }

    [Fact]
    public void Moved_multileader_text_is_a_change_but_resaved_proxy_graphics_are_not()
    {
        var v1 = Read(Leader());
        // Vekil grafik (310) her kayıtta yeniden üretilir: değişiklik sayılmaz.
        Assert.Empty(DxfCompare.Compare(v1, Read(Leader().Replace("0011223344556677", "8899AABBCCDDEEFF"))).Changes);
        // Yazı değişti: yalnızca yazı gösterilir.
        var c = Assert.Single(DxfCompare.Compare(v1, Read(Leader().Replace("A1 Sınıfı", "A2 Sınıfı"))).Changes);
        Assert.Equal(("MULTILEADER", DxfChangeKind.Changed), (c.Type, c.Kind));
        var shown = Assert.Single(c.AfterEntities);
        Assert.Equal("MTEXT", Read(Leader().Replace("A1 Sınıfı", "A2 Sınıfı")).Entities[shown].Type);
    }

    [Fact]
    public void Multileader_text_takes_the_width_of_its_text_style_or_its_width_code()
    {
        // Bağlam verisindeki yazı stili (340 → 11) 0,7 genişlikte.
        const string StylesSection =
            "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nSTYLE\n0\nSTYLE\n5\n11\n2\nA Tasarım_genel\n70\n0\n40\n0\n41\n0.7\n50\n0\n"
            + "3\nGOTHIC.TTF\n0\nENDTAB\n0\nENDSEC\n";
        var styled = Read(Leader(), StylesSection).Entities.Single(v => v.Type == "MTEXT");
        // Yazının başındaki \fArial kodu stilin yazı tipini (GOTHIC.TTF: Century Gothic) geçersiz kılar.
        Assert.Equal((0.7, "Arial"), (styled.WidthFactor!.Value, styled.Font));
        Assert.Equal(
            "Century Gothic",
            Read(Leader().Replace("{\\fArial|b0|i0|c162|p34;A1 Sınıfı\\PYalıtım}", "A1 Sınıfı"), StylesSection)
                .Entities.Single(v => v.Type == "MTEXT")
                .Font
        );
        Assert.Null(Read(Leader()).Entities.Single(v => v.Type == "MTEXT").WidthFactor);
        var coded = Read(Leader().Replace("p34;A1", "p34;\\W0.8;A1"), StylesSection)
            .Entities.Single(v => v.Type == "MTEXT");
        Assert.Equal((0.8, "A1 Sınıfı\nYalıtım"), (coded.WidthFactor!.Value, coded.Text));
    }

    [Fact]
    public void Multileader_text_keeps_its_paragraph_alignment()
    {
        // Sol orta (4) bağlantı: varsayılan sola; ikinci paragraf ortalı.
        Assert.Null(Read(Leader()).Entities.Single(v => v.Type == "MTEXT").Alignment);
        var centered = Read(Leader().Replace("\\PYalıtım", "\\P\\pxqc;Yalıtım"))
            .Entities.Single(v => v.Type == "MTEXT");
        Assert.Equal(("lc", "A1 Sınıfı\nYalıtım"), (centered.Alignment, centered.Text));
    }
}
