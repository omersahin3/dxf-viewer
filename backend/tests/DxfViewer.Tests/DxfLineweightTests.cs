using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Çizgi kalınlıkları: varsayılan ve gösterim ayarı, katmanın ve nesnenin kalınlığı, bloklarda devralma.</summary>
public class DxfLineweightTests
{
    /// <summary>
    /// Varsayılan kalınlık 0,30 mm, kalınlıklar gösterilir. Katmanlar: KALIN 0,50 mm, INCE 0, VARS varsayılan (-3),
    /// BOS kalınlıksız (eski dosyalardaki gibi).
    /// </summary>
    private const string Tables =
        "0\nSECTION\n2\nHEADER\n9\n$LWDEFAULT\n370\n30\n9\n$LWDISPLAY\n290\n1\n0\nENDSEC\n"
        + "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nLAYER\n"
        + "0\nLAYER\n2\nKALIN\n70\n0\n62\n7\n6\nCONTINUOUS\n370\n50\n"
        + "0\nLAYER\n2\nINCE\n70\n0\n62\n7\n6\nCONTINUOUS\n370\n0\n"
        + "0\nLAYER\n2\nVARS\n70\n0\n62\n7\n6\nCONTINUOUS\n370\n-3\n"
        + "0\nLAYER\n2\nBOS\n70\n0\n62\n7\n6\nCONTINUOUS\n"
        + "0\nENDTAB\n0\nENDSEC\n";

    private static DxfDrawing Read(string entities, string blocks = "", string tables = Tables) =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(tables + blocks + "0\nSECTION\n2\nENTITIES\n" + entities + "0\nENDSEC\n0\nEOF\n")
            )
        );

    private static string Line(string layer, string extra = "", string handle = "A1") =>
        $"0\nLINE\n5\n{handle}\n8\n{layer}\n{extra}10\n0\n20\n0\n11\n100\n21\n0\n";

    [Fact]
    public void Layers_keep_their_lineweight_and_the_header_gives_default_and_display()
    {
        var c = Read("");
        Assert.Equal((30, true), (c.LineweightDefault, c.LineweightDisplay));
        Assert.Equal(
            [("BOS", null), ("INCE", 0), ("KALIN", 50), ("VARS", null)],
            c.Layers.Select(k => (k.Name, k.Lineweight)).Order()
        );

        // Ayar yoksa AutoCAD'in varsayılanları: 0,25 mm, kalınlıklar gösterilmez.
        var plain = Read("", tables: "");
        Assert.Equal((25, false), (plain.LineweightDefault, plain.LineweightDisplay));
    }

    [Theory]
    [InlineData("", null)] // katmana göre
    [InlineData("370\n-1\n", null)]
    [InlineData("370\n35\n", 35)]
    [InlineData("370\n0\n", 0)]
    [InlineData("370\n-3\n", -3)] // varsayılan
    [InlineData("370\n-2\n", -2)] // model alanında bloğa göre: görüntüleyici varsayılan çizer
    [InlineData("370\n999\n", null)] // geçersiz
    public void Entity_keeps_its_own_lineweight(string extra, int? lineweight)
    {
        Assert.Equal(lineweight, Read(Line("BOS", extra)).Entities[0].Lineweight);
    }

    [Fact]
    public void Texts_take_no_lineweight()
    {
        var text = Read("0\nTEXT\n5\nA1\n8\nKALIN\n370\n100\n10\n0\n20\n0\n40\n2\n1\nNOT\n").Entities[0];
        Assert.Null(text.Lineweight);
    }

    private static string Block(string content) =>
        "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nKAPI\n70\n0\n10\n0\n20\n0\n"
        + content
        + "0\nENDBLK\n8\n0\n0\nENDSEC\n";

    /// <summary>
    /// Bloktaki "bloğa göre" çizgi referansın kalınlığını, o da "katmana göre" ise referansın katmanınınkini alır.
    /// 0 katmanındaki "katmana göre" çizgi referansın katmanına geçer (kalınlık da oradan gelir); kendi kalınlığı olan
    /// çizgi onu korur.
    /// </summary>
    [Theory]
    [InlineData("370\n-2\n", "8\nINCE\n370\n100\n", 100)]
    [InlineData("370\n-2\n", "8\nKALIN\n", 50)]
    [InlineData("370\n-2\n", "8\nVARS\n", -3)]
    [InlineData("370\n13\n", "8\nKALIN\n370\n100\n", 13)]
    [InlineData("", "8\nKALIN\n", null)] // 0 katmanında: referansın katmanına (KALIN) göre
    public void Block_content_inherits_the_reference_lineweight(string own, string reference, int? lineweight)
    {
        var v = Read($"0\nINSERT\n5\nC1\n{reference}2\nKAPI\n10\n0\n20\n0\n", Block(Line("0", own))).Entities[0];
        Assert.Equal(lineweight, v.Lineweight);
        if (lineweight is null)
        {
            Assert.Equal("KALIN", v.Layer);
        }
    }

    [Fact]
    public void Nested_blocks_pass_the_lineweight_down_and_scale_does_not_change_it()
    {
        var blocks =
            "0\nSECTION\n2\nBLOCKS\n"
            + "0\nBLOCK\n8\n0\n2\nIC\n70\n0\n10\n0\n20\n0\n"
            + Line("0", "370\n-2\n", "B1")
            + "0\nENDBLK\n8\n0\n"
            + "0\nBLOCK\n8\n0\n2\nDIS\n70\n0\n10\n0\n20\n0\n0\nINSERT\n5\nB2\n8\n0\n370\n-2\n2\nIC\n10\n0\n20\n0\n0\nENDBLK\n8\n0\n"
            + "0\nENDSEC\n";
        var v = Read("0\nINSERT\n5\nC1\n8\nBOS\n370\n60\n2\nDIS\n10\n0\n20\n0\n41\n2\n42\n2\n", blocks).Entities[0];
        Assert.Equal(60, v.Lineweight);
    }

    [Fact]
    public void Lineweights_survive_the_cache_and_changing_one_is_a_change()
    {
        var c = Read(Line("BOS", "370\n35\n"));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        var read = DxfBinary.Read(entry)!;
        Assert.Equal(35, read.Entities[0].Lineweight);
        Assert.Equal(
            [("BOS", null), ("INCE", 0), ("KALIN", 50), ("VARS", null)],
            read.Layers.Select(k => (k.Name, k.Lineweight)).Order()
        );
        Assert.Equal((30, true), (read.LineweightDefault, read.LineweightDisplay));

        Assert.Empty(DxfCompare.Compare(c, Read(Line("BOS", "370\n35\n"))).Changes);
        var thicker = Assert.Single(DxfCompare.Compare(c, Read(Line("BOS", "370\n50\n"))).Changes);
        Assert.Equal((DxfChangeKind.Changed, "LINE", true), (thicker.Kind, thicker.Type, thicker.HasGeometry)); // kalınlık çizilir: fark görünür
    }
}
