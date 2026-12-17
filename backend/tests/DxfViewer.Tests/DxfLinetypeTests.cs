using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Çizgi tipleri: desenler, katmanın ve nesnenin çizgi tipi, bloklarda devralma ve ölçek.</summary>
public class DxfLinetypeTests
{
    /// <summary>
    /// Gerçek dosyadaki çizgi tipleri: HIDDEN (çizgi, boşluk), DOT (nokta, boşluk), BATTING (karmaşık: şekil boşluğa
    /// yerleşir), Continuous ve küçük harfle yazılmış bir ad. Katmanlar: GIZLI kesikli, DUVAR düz.
    /// </summary>
    private const string Tables =
        "0\nSECTION\n2\nHEADER\n9\n$LTSCALE\n40\n10.0\n0\nENDSEC\n"
        + "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nLTYPE\n"
        + "0\nLTYPE\n2\nContinuous\n70\n0\n3\nSolid line\n72\n65\n73\n0\n40\n0.0\n"
        + "0\nLTYPE\n2\nHIDDEN\n70\n0\n3\nHidden __ __ __\n72\n65\n73\n2\n40\n0.375\n49\n0.25\n74\n0\n49\n-0.125\n74\n0\n"
        + "0\nLTYPE\n2\nDOT\n70\n0\n3\nDot . . .\n72\n65\n73\n2\n40\n0.25\n49\n0.0\n74\n0\n49\n-0.25\n74\n0\n"
        + "0\nLTYPE\n2\nBATTING\n70\n0\n3\nBatting SSSS\n72\n65\n73\n4\n40\n0.2\n49\n0.0001\n74\n0\n49\n-0.1\n74\n2\n75\n1\n340\n11\n46\n0.1\n50\n0\n44\n0\n45\n0\n49\n-0.1\n74\n0\n49\n0.0001\n74\n0\n"
        + "0\nLTYPE\n2\nduz\n70\n0\n3\nDüz\n72\n65\n73\n1\n40\n1.0\n49\n1.0\n74\n0\n"
        + "0\nENDTAB\n0\nTABLE\n2\nLAYER\n"
        + "0\nLAYER\n2\nGIZLI\n70\n0\n62\n8\n6\nHIDDEN\n"
        + "0\nLAYER\n2\nDUVAR\n70\n0\n62\n7\n6\nCONTINUOUS\n"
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
    public void Dashed_linetypes_keep_their_pattern_and_solid_ones_are_left_out()
    {
        var c = Read("");
        Assert.Equal(["BATTING", "DOT", "HIDDEN"], c.Linetypes.Keys.Order());
        Assert.Equal([0.25, -0.125], c.Linetypes["hidden"]); // ad büyük/küçük harf ayrımsız
        Assert.Equal([0.0, -0.25], c.Linetypes["DOT"]);
        Assert.Equal([0.0001, -0.1, -0.1, 0.0001], c.Linetypes["BATTING"]); // şekil boşlukta kalır
        Assert.Equal(10.0, c.LinetypeScale);
        Assert.Equal(
            [("DUVAR", "Continuous"), ("GIZLI", "HIDDEN")],
            c.Layers.Select(k => (k.Name, k.Linetype)).Order()
        );
    }

    [Theory]
    [InlineData("", null, null)] // katmana göre
    [InlineData("6\nBYLAYER\n", null, null)]
    [InlineData("6\nDOT\n48\n0.5\n", "DOT", 0.5)]
    [InlineData("6\nContinuous\n", "Continuous", null)]
    [InlineData("48\n1.0\n", null, null)]
    public void Entity_keeps_its_own_linetype_and_scale(string extra, string? linetype, double? scale)
    {
        var v = Read(Line("DUVAR", extra)).Entities[0];
        Assert.Equal((linetype, scale), (v.Linetype, v.LinetypeScale));
    }

    [Fact]
    public void Texts_and_fills_take_no_linetype()
    {
        var text = Read("0\nTEXT\n5\nA1\n8\nGIZLI\n6\nHIDDEN\n10\n0\n20\n0\n40\n2\n1\nNOT\n").Entities[0];
        Assert.Null(text.Linetype);
    }

    private static string Block(string content) =>
        "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nKAPI\n70\n0\n10\n0\n20\n0\n"
        + content
        + "0\nENDBLK\n8\n0\n0\nENDSEC\n";

    /// <summary>
    /// Bloktaki "bloğa göre" çizgi: referansın çizgi tipini, o da "katmana göre" ise referansın katmanınınkini alır.
    /// 0 katmanındaki "katmana göre" çizgi referansın katmanına geçer (çizgi tipi de oradan gelir).
    /// </summary>
    [Theory]
    [InlineData("6\nBYBLOCK\n", "8\nDUVAR\n6\nDOT\n", "DOT")]
    [InlineData("6\nBYBLOCK\n", "8\nGIZLI\n", "HIDDEN")]
    [InlineData("6\nBYBLOCK\n", "8\nDUVAR\n", "Continuous")]
    [InlineData("", "8\nGIZLI\n", null)] // 0 katmanında: referansın katmanına (GIZLI) göre
    public void Block_content_inherits_the_reference_linetype(string own, string reference, string? linetype)
    {
        var block = Block(Line("0", own));
        var v = Read($"0\nINSERT\n5\nC1\n{reference}2\nKAPI\n10\n0\n20\n0\n", block).Entities[0];
        Assert.Equal(linetype, v.Linetype);
        if (linetype is null)
        {
            Assert.Equal("GIZLI", v.Layer);
        }
    }

    [Fact]
    public void Block_scale_scales_the_linetype_of_dashed_content_only()
    {
        var block = Block(
            Line("0", "6\nHIDDEN\n48\n3\n", "B1")
                + Line("0", "6\nContinuous\n48\n3\n", "B2")
                + Line("GIZLI", "", "B3")
                + Line("DUVAR", "", "B4")
        );
        var c = Read("0\nINSERT\n5\nC1\n8\nDUVAR\n2\nKAPI\n10\n0\n20\n0\n41\n0.5\n42\n0.5\n", block);
        Assert.Equal([1.5, null, 0.5, null], c.Entities.Select(v => v.LinetypeScale)); // 3 × 0,5; düzler ölçeksiz; GIZLI katmandan kesikli
    }

    [Fact]
    public void Linetypes_survive_the_cache_and_changing_one_is_a_change()
    {
        var c = Read(Line("DUVAR", "6\nHIDDEN\n48\n3\n"));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        var read = DxfBinary.Read(entry)!;
        Assert.Equal(("HIDDEN", 3.0), (read.Entities[0].Linetype, read.Entities[0].LinetypeScale));
        Assert.Equal([0.25, -0.125], read.Linetypes["HIDDEN"]);
        Assert.Equal("HIDDEN", read.Layers.Single(k => k.Name == "GIZLI").Linetype);
        Assert.Equal(10.0, read.LinetypeScale);

        Assert.Empty(DxfCompare.Compare(c, Read(Line("DUVAR", "6\nHIDDEN\n48\n3\n"))).Changes);
        var dotted = Assert.Single(DxfCompare.Compare(c, Read(Line("DUVAR", "6\nDOT\n48\n3\n"))).Changes);
        Assert.Equal((DxfChangeKind.Changed, "LINE", true), (dotted.Kind, dotted.Type, dotted.HasGeometry)); // çizgi tipi çizilir: fark görünür
    }
}
