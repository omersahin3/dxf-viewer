using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Gerçek renk (DXF 420, MTEXT \c): katmanın ve nesnenin rengi, bloklarda devralma, yazı bölümleri.</summary>
public class DxfTrueColorTests
{
    /// <summary>Katmanlar: BEJ gerçek renkli (en yakın ACI 254), KAPALI gerçek renkli ve kapalı, DUVAR yalnızca ACI.</summary>
    private const string Tables =
        "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nLAYER\n"
        + "0\nLAYER\n2\nBEJ\n70\n0\n62\n254\n420\n15848371\n6\nCONTINUOUS\n"
        + "0\nLAYER\n2\nKAPALI\n70\n0\n62\n-5\n420\n255\n6\nCONTINUOUS\n"
        + "0\nLAYER\n2\nDUVAR\n70\n0\n62\n3\n6\nCONTINUOUS\n"
        + "0\nENDTAB\n0\nENDSEC\n";

    private static DxfDrawing Read(string entities, string blocks = "") =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(Tables + blocks + "0\nSECTION\n2\nENTITIES\n" + entities + "0\nENDSEC\n0\nEOF\n")
            )
        );

    private static string Line(string layer, string extra = "", string handle = "A1") =>
        $"0\nLINE\n5\n{handle}\n8\n{layer}\n{extra}10\n0\n20\n0\n11\n100\n21\n0\n";

    [Fact]
    public void Layers_keep_their_true_color_and_off_state()
    {
        var c = Read("");
        Assert.Equal(
            [
                ("BEJ", DxfColor.FromRgb(0xF1D3B3), false),
                ("DUVAR", 3, false),
                ("KAPALI", DxfColor.FromRgb(0x0000FF), true),
            ],
            c.Layers.Select(k => (k.Name, k.Color, k.IsOff)).Order()
        );
        Assert.True(DxfColor.IsTrueColor(c.Layers[0].Color));
        Assert.False(DxfColor.IsTrueColor(3));
    }

    [Theory]
    [InlineData("62\n251\n420\n6513766\n", 0x1000000 | 0x636466)] // gerçek renk en yakın ACI'nin yerine geçer
    [InlineData("62\n5\n", 5)]
    [InlineData("420\n33488896\n", 0x1000000 | 0xFF0000)] // üst bayt yok sayılır
    [InlineData("", null)]
    public void Entity_true_color_wins_over_its_nearest_aci(string extra, int? color)
    {
        Assert.Equal(color, Read(Line("DUVAR", extra)).Entities[0].Color);
    }

    private static string Block(string content) =>
        "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nKAPI\n70\n0\n10\n0\n20\n0\n"
        + content
        + "0\nENDBLK\n8\n0\n0\nENDSEC\n";

    /// <summary>
    /// Bloktaki "bloğa göre" çizgi referansın gerçek rengini alır; 0 katmanındaki "katmana göre" çizgi referansın
    /// katmanına (onun gerçek rengine) geçer.
    /// </summary>
    [Fact]
    public void Block_content_inherits_the_reference_true_color()
    {
        var block = Block(Line("0", "62\n0\n", "B1") + Line("0", "", "B2"));
        var c = Read("0\nINSERT\n5\nC1\n8\nBEJ\n62\n7\n420\n6513766\n2\nKAPI\n10\n0\n20\n0\n", block);
        Assert.Equal([(DxfColor.FromRgb(0x636466), "BEJ"), (null, "BEJ")], c.Entities.Select(v => (v.Color, v.Layer)));
    }

    private static string MText(string text, string extra = "") =>
        $"0\nMTEXT\n5\nB1\n8\nDUVAR\n10\n0\n20\n0\n40\n2\n71\n1\n{extra}1\n{text}\n";

    /// <summary>MTEXT \c gerçek rengi ters bayt sırasıyla yazar (0xBBGGRR): 255 kırmızı, 16711680 mavidir.</summary>
    [Fact]
    public void Mtext_true_color_code_is_read_in_reversed_byte_order()
    {
        var v = Read(MText("{\\c255;KIRMIZI} {\\c16711680;MAVİ} {\\c7528479;YEŞİL}")).Entities[0];
        Assert.Equal("KIRMIZI MAVİ YEŞİL", v.Text);
        Assert.Equal(
            [DxfColor.FromRgb(0xFF0000), null, DxfColor.FromRgb(0x0000FF), null, DxfColor.FromRgb(0x1FE072)],
            v.Spans!.Select(s => s.Color)
        );

        // Yazının kendi rengiyle aynı \c kodu bölüm açmaz.
        Assert.Null(Read(MText("{\\c255;KIRMIZI}", "420\n16711680\n")).Entities[0].Spans);
    }

    [Fact]
    public void True_colors_survive_the_cache_and_changing_one_is_a_change()
    {
        var c = Read(Line("BEJ", "62\n251\n420\n6513766\n"));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        var read = DxfBinary.Read(entry)!;
        Assert.Equal(DxfColor.FromRgb(0x636466), read.Entities[0].Color);
        Assert.Equal(DxfColor.FromRgb(0xF1D3B3), read.Layers.Single(k => k.Name == "BEJ").Color);

        Assert.Empty(DxfCompare.Compare(c, Read(Line("BEJ", "62\n251\n420\n6513766\n"))).Changes);
        var recolored = Assert.Single(DxfCompare.Compare(c, Read(Line("BEJ", "62\n251\n420\n6513767\n"))).Changes);
        Assert.Equal((DxfChangeKind.Changed, "LINE", true), (recolored.Kind, recolored.Type, recolored.HasGeometry));
    }
}
