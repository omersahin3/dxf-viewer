using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Saydamlık: nesnenin (440) ve katmanın (AcCmTransparency) opaklığı, bloklarda "bloğa göre" devralma, önbellek.</summary>
public class DxfTransparencyTests
{
    private const int Half = 0x2000000 | 127; // %50 saydam
    private const int ByBlock = 0x1000000;

    /// <summary>Katmanlar: CAM %80 saydam (opaklık 51), OPAK açıkça opak, ESKI değeri 0 (ayarlanmamış), DUZ saydamlık verisiz.</summary>
    private static readonly string Tables =
        "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nLAYER\n"
        + $"0\nLAYER\n2\nCAM\n70\n0\n62\n5\n6\nCONTINUOUS\n1001\nAcCmTransparency\n1071\n{0x2000000 | 51}\n"
        + $"0\nLAYER\n2\nOPAK\n70\n0\n62\n7\n6\nCONTINUOUS\n1001\nAcCmTransparency\n1071\n{0x2000000 | 255}\n"
        + "0\nLAYER\n2\nESKI\n70\n0\n62\n7\n6\nCONTINUOUS\n1001\nAcCmTransparency\n1071\n0\n"
        + "0\nLAYER\n2\nDUZ\n70\n0\n62\n7\n6\nCONTINUOUS\n"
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
    public void Layer_transparency_comes_from_its_extended_data()
    {
        Assert.Equal(
            [("CAM", 51), ("DUZ", null), ("ESKI", null), ("OPAK", null)],
            Read("").Layers.Select(k => (k.Name, k.Alpha)).Order()
        );
    }

    [Theory]
    [InlineData("", null)] // katmana göre
    [InlineData("440\n0\n", null)]
    [InlineData("440\n33554559\n", 127)] // 0x200007F: %50
    [InlineData("440\n33554687\n", 255)] // 0x20000FF: açıkça opak (saydam katmanda da)
    [InlineData("440\n33554432\n", 0)] // 0x2000000: tam saydam
    [InlineData("440\n16777216\n", -2)] // model alanında bloğa göre: görüntüleyici opak çizer
    public void Entity_keeps_its_own_alpha(string extra, int? alpha)
    {
        Assert.Equal(alpha, Read(Line("CAM", extra)).Entities[0].Alpha);
    }

    [Fact]
    public void Fills_and_texts_take_transparency_but_wipeouts_stay_opaque()
    {
        var c = Read(
            $"0\nTEXT\n5\nA1\n8\nDUZ\n440\n{Half}\n10\n0\n20\n0\n40\n2\n1\nNOT\n"
                + $"0\nSOLID\n5\nA2\n8\nDUZ\n440\n{Half}\n10\n0\n20\n0\n11\n1\n21\n0\n12\n0\n22\n1\n"
                + $"0\nWIPEOUT\n5\nA3\n8\nDUZ\n440\n{Half}\n10\n0\n20\n0\n11\n10\n21\n0\n12\n0\n22\n10\n91\n2\n14\n-0.5\n24\n-0.5\n14\n0.5\n24\n0.5\n"
        );
        Assert.Equal([("TEXT", 127), ("SOLID", 127), ("WIPEOUT", null)], c.Entities.Select(v => (v.Type, v.Alpha)));
    }

    private static string Block(string content) =>
        "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nCAMLI\n70\n0\n10\n0\n20\n0\n"
        + content
        + "0\nENDBLK\n8\n0\n0\nENDSEC\n";

    /// <summary>Blok: bloğa göre, katmana göre (DUZ), 0 katmanında katmana göre ve kendi opaklığı olan dört çizgi.</summary>
    private static readonly string Blocks = Block(
        Line("DUZ", $"440\n{ByBlock}\n", "B1")
            + Line("DUZ", "", "B2")
            + Line("0", "", "B3")
            + Line("DUZ", $"440\n{0x2000000 | 200}\n", "B4")
    );

    [Fact]
    public void By_block_entities_take_the_reference_transparency()
    {
        // Referansın kendi saydamlığı yalnızca "bloğa göre" nesneye geçer; 0 katmanındaki nesne referansın katmanını alır.
        var own = Read($"0\nINSERT\n5\nC1\n8\nCAM\n440\n{Half}\n2\nCAMLI\n10\n0\n20\n0\n", Blocks).Entities;
        Assert.Equal([(127, "DUZ"), (null, "DUZ"), (null, "CAM"), (200, "DUZ")], own.Select(v => (v.Alpha, v.Layer)));

        // Saydamlığı katmana göre olan referans: "bloğa göre" nesne katmanın (CAM) opaklığını alır.
        var byLayer = Read("0\nINSERT\n5\nC1\n8\nCAM\n2\nCAMLI\n10\n0\n20\n0\n", Blocks).Entities;
        Assert.Equal([51, null, null, 200], byLayer.Select(v => v.Alpha));

        // Opak referans: "bloğa göre" nesne kendi katmanıyla aynı opaklıkta olduğundan değer tutulmaz.
        var opaque = Read("0\nINSERT\n5\nC1\n8\nDUZ\n2\nCAMLI\n10\n0\n20\n0\n", Blocks).Entities;
        Assert.Equal([null, null, null, 200], opaque.Select(v => v.Alpha));
    }

    [Fact]
    public void Nested_by_block_reference_passes_the_outer_transparency_down()
    {
        var blocks =
            "0\nSECTION\n2\nBLOCKS\n"
            + "0\nBLOCK\n8\n0\n2\nIC\n70\n0\n10\n0\n20\n0\n"
            + Line("DUZ", $"440\n{ByBlock}\n", "B1")
            + "0\nENDBLK\n8\n0\n"
            + $"0\nBLOCK\n8\n0\n2\nDIS\n70\n0\n10\n0\n20\n0\n0\nINSERT\n5\nB2\n8\nDUZ\n440\n{ByBlock}\n2\nIC\n10\n0\n20\n0\n0\nENDBLK\n8\n0\n"
            + "0\nENDSEC\n";
        var v = Read($"0\nINSERT\n5\nC1\n8\nDUZ\n440\n{0x2000000 | 64}\n2\nDIS\n10\n0\n20\n0\n", blocks).Entities[0];
        Assert.Equal(64, v.Alpha);
    }

    [Fact]
    public void Alpha_survives_the_cache_and_changing_it_is_a_change()
    {
        var c = Read(Line("DUZ", $"440\n{Half}\n"));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        var cached = DxfBinary.Read(entry)!;
        Assert.Equal(127, cached.Entities[0].Alpha);
        Assert.Equal(c.Layers.Select(k => (k.Name, k.Alpha)), cached.Layers.Select(k => (k.Name, k.Alpha)));

        Assert.Empty(DxfCompare.Compare(c, Read(Line("DUZ", $"440\n{Half}\n"))).Changes);
        var clearer = Assert.Single(DxfCompare.Compare(c, Read(Line("DUZ", $"440\n{0x2000000 | 50}\n"))).Changes);
        Assert.Equal((DxfChangeKind.Changed, "LINE", true), (clearer.Kind, clearer.Type, clearer.HasGeometry));
    }
}
