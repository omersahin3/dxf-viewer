using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

public class DxfWipeoutTests
{
    /// <summary>Model alanı (1F) ve ETIKET bloğu (50) kayıtlı bir çizim; bloklar ve OBJECTS bölümü isteğe bağlı.</summary>
    private static DxfDrawing Read(string entities, string blocks = "", string objects = "") =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(
                    "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nBLOCK_RECORD\n0\nBLOCK_RECORD\n5\n1F\n2\n*Model_Space\n"
                        + "0\nBLOCK_RECORD\n5\n50\n2\nETIKET\n0\nENDTAB\n0\nENDSEC\n"
                        + (blocks.Length > 0 ? "0\nSECTION\n2\nBLOCKS\n" + blocks + "0\nENDSEC\n" : "")
                        + "0\nSECTION\n2\nENTITIES\n"
                        + entities
                        + "0\nENDSEC\n"
                        + (objects.Length > 0 ? "0\nSECTION\n2\nOBJECTS\n" + objects + "0\nENDSEC\n" : "")
                        + "0\nEOF\n"
                )
            )
        );

    /// <summary>Gerçek projedeki yapıda bir örtü: 1×1 piksellik görüntü, u/v bir pikselin kenarları, çokgen kırpma sınırı.</summary>
    private static string Wipeout(
        string handle,
        string boundary,
        string origin = "100\n20\n200",
        string u = "100\n21\n0",
        string v = "0\n22\n100",
        int clip = 1,
        string owner = "1F",
        string layer = "MASKE"
    ) =>
        $"0\nWIPEOUT\n5\n{handle}\n330\n{owner}\n100\nAcDbEntity\n8\n{layer}\n160\n8\n310\n0011223344556677\n100\nAcDbWipeout\n90\n0\n"
        + $"10\n{origin}\n30\n0.0\n11\n{u}\n31\n0.0\n12\n{v}\n32\n0.0\n13\n1.0\n23\n1.0\n340\n0\n70\n7\n280\n{clip}\n"
        + "281\n50\n282\n50\n283\n0\n290\n0\n360\n0\n"
        + boundary;

    /// <summary>Gerçek dosyadaki bir antet örtüsünün sınırı: üst kenar boyunca, yüksekliğin %30,5'i.</summary>
    private const string TopStrip =
        "71\n2\n91\n5\n14\n-0.5\n24\n-0.5\n14\n0.5\n24\n-0.5\n14\n0.5\n24\n-0.195\n14\n-0.5\n24\n-0.195\n14\n-0.5\n24\n-0.5\n";

    private const string Square = "71\n1\n91\n2\n14\n-0.5\n24\n-0.5\n14\n0.5\n24\n0.5\n";

    private static string Line(string handle, double y = 0) =>
        $"0\nLINE\n5\n{handle}\n330\n1F\n8\nDUVAR\n10\n0\n20\n{y}\n11\n10\n21\n{y}\n";

    private static string Text(string handle, string text, string owner = "1F", string layer = "YAZI") =>
        $"0\nTEXT\n5\n{handle}\n330\n{owner}\n8\n{layer}\n10\n0\n20\n0\n40\n1\n1\n{text}\n";

    private static string SortTable(string record, params (string Entity, string Sort)[] pairs) =>
        $"0\nSORTENTSTABLE\n5\nF{record}\n102\n{{ACAD_REACTORS\n330\nE0\n102\n}}\n330\nE0\n100\nAcDbSortentsTable\n330\n{record}\n"
        + string.Concat(pairs.Select(p => $"331\n{p.Entity}\n5\n{p.Sort}\n"));

    private static void AssertPoints(IReadOnlyList<Point> actual, params Point[] expected)
    {
        Assert.Equal(expected.Length, actual.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.True(
                Math.Abs(expected[i].X - actual[i].X) < 1e-9 && Math.Abs(expected[i].Y - actual[i].Y) < 1e-9,
                $"{i}. nokta: beklenen {expected[i]}, bulunan {actual[i]}"
            );
        }
    }

    [Fact]
    public void Wipeout_boundary_is_mapped_from_image_pixels_to_world()
    {
        var c = Read(Wipeout("A1", TopStrip));
        Assert.Equal(0, c.UnsupportedEntityCount);
        var w = Assert.Single(c.Entities);
        Assert.Equal(("WIPEOUT", "MASKE", true), (w.Type, w.Layer, w.IsClosed));
        // Piksel y'si aşağı doğrudur: −0,5 görüntünün üst kenarı. Tekrarlanan kapanış noktası atılır.
        AssertPoints(w.Points, new(100, 300), new(200, 300), new(200, 269.5), new(100, 269.5));
        Assert.Equal(
            ("WIPEOUT", 0xA1UL, 0, 1),
            (c.Objects[0].Type, c.Objects[0].Handle, c.Objects[0].Start, c.Objects[0].Count)
        );
    }

    [Fact]
    public void Rectangular_boundary_follows_rotated_and_mirrored_pixel_axes()
    {
        // Gerçek dosyadaki gibi u aşağı, v sola: görüntü 90° dönük ve aynalı.
        var c = Read(Wipeout("A1", Square, origin: "30\n20\n20", u: "0\n21\n-50", v: "-50\n22\n0"));
        AssertPoints(Assert.Single(c.Entities).Points, new(-20, 20), new(-20, -30), new(30, -30), new(30, 20));
    }

    [Fact]
    public void Wipeout_without_clipping_covers_the_whole_image()
    {
        var c = Read(Wipeout("A1", TopStrip, clip: 0));
        AssertPoints(Assert.Single(c.Entities).Points, new(100, 300), new(200, 300), new(200, 200), new(100, 200));
    }

    [Fact]
    public void Wipeout_in_a_block_is_transformed_and_takes_the_reference_layer()
    {
        var block =
            "0\nBLOCK\n5\n51\n330\n50\n8\n0\n2\nETIKET\n70\n0\n10\n0\n20\n0\n"
            + Wipeout("61", Square, origin: "0\n20\n0", u: "1\n21\n0", v: "0\n22\n1", owner: "50", layer: "0")
            + "0\nENDBLK\n5\n52\n330\n50\n8\n0\n";
        var c = Read("0\nINSERT\n5\nA1\n330\n1F\n8\nPAFTA\n2\nETIKET\n10\n100\n20\n0\n41\n2\n42\n2\n", blocks: block);
        var w = Assert.Single(c.Entities);
        Assert.Equal(("WIPEOUT", "PAFTA"), (w.Type, w.Layer));
        AssertPoints(w.Points, new(100, 2), new(102, 2), new(102, 0), new(100, 0));
    }

    [Fact]
    public void Model_space_follows_the_draw_order_table_and_attributes_move_with_their_insert()
    {
        var block =
            "0\nBLOCK\n5\n51\n330\n50\n8\n0\n2\nETIKET\n70\n0\n10\n0\n20\n0\n"
            + "0\nCIRCLE\n5\n61\n330\n50\n8\n0\n10\n0\n20\n0\n40\n1\n0\nENDBLK\n5\n52\n330\n50\n8\n0\n";
        var entities =
            Line("A0")
            + Wipeout("A1", Square)
            + Text("A2", "ÜST")
            + "0\nINSERT\n5\nA3\n330\n1F\n8\nPAFTA\n66\n1\n2\nETIKET\n10\n5\n20\n5\n"
            + "0\nATTRIB\n5\nA4\n330\nA3\n8\nPAFTA\n10\n5\n20\n5\n40\n1\n1\nNO\n2\nETIKET_NO\n70\n0\n"
            + "0\nSEQEND\n5\nA5\n330\nA3\n8\nPAFTA\n";
        // Örtü ve blok referansı en alta gönderilmiş: sıralama tanıtıcıları diğerlerinden küçük.
        var c = Read(entities, blocks: block, objects: SortTable("1F", ("A1", "90"), ("A3", "91")));

        Assert.Equal(["WIPEOUT", "CIRCLE", "TEXT", "LINE", "TEXT"], c.Entities.Select(v => v.Type));
        Assert.Equal("NO", c.Entities[2].Text);
        // Nesneler dosyadaki sırada kalır; varlık aralıkları çizim sırasındaki yerlerini gösterir.
        Assert.Equal(["LINE", "WIPEOUT", "TEXT", "INSERT", "ATTRIB"], c.Objects.Select(o => o.Type));
        Assert.Equal([(3, 1), (0, 1), (4, 1), (1, 1), (2, 1)], c.Objects.Select(o => (o.Start, o.Count)));
    }

    [Fact]
    public void Without_a_table_the_file_order_is_kept()
    {
        var c = Read(Line("A3") + Wipeout("A1", Square) + Text("A2", "ÜST"));
        Assert.Equal(["LINE", "WIPEOUT", "TEXT"], c.Entities.Select(v => v.Type));
    }

    [Fact]
    public void Block_contents_follow_their_own_draw_order_table()
    {
        // Yazı önce çizilmiş, örtü sonradan "arkaya gönderilmiş": tanıtıcılar yer değiştirir.
        var block =
            "0\nBLOCK\n5\n51\n330\n50\n8\n0\n2\nETIKET\n70\n0\n10\n0\n20\n0\n"
            + Text("61", "KAT HOLÜ", owner: "50")
            + Wipeout("62", Square, owner: "50")
            + "0\nENDBLK\n5\n52\n330\n50\n8\n0\n";
        var insert = "0\nINSERT\n5\nA1\n330\n1F\n8\nPAFTA\n2\nETIKET\n10\n0\n20\n0\n";

        Assert.Equal(["TEXT", "WIPEOUT"], Read(insert, blocks: block).Entities.Select(v => v.Type));
        var sorted = Read(insert, blocks: block, objects: SortTable("50", ("61", "62"), ("62", "61")));
        Assert.Equal(["WIPEOUT", "TEXT"], sorted.Entities.Select(v => v.Type));
    }

    [Fact]
    public void Wipeout_survives_the_cache_and_a_moved_wipeout_is_a_change()
    {
        var c = Read(Line("A0") + Wipeout("A1", Square), objects: SortTable("1F", ("A1", "90")));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        var loaded = DxfBinary.Read(entry)!;
        Assert.Equal(["WIPEOUT", "LINE"], loaded.Entities.Select(v => v.Type));
        Assert.Equal(c.Entities[0].Points, loaded.Entities[0].Points);
        Assert.True(loaded.Entities[0].IsClosed);

        Assert.Empty(
            DxfCompare
                .Compare(
                    c,
                    Read(
                        Line("A0") + Wipeout("A1", Square).Replace("0011223344556677", "8899AABBCCDDEEFF"),
                        objects: SortTable("1F", ("A1", "90"))
                    )
                )
                .Changes
        );
        var moved = Read(
            Line("A0") + Wipeout("A1", Square, origin: "150\n20\n200"),
            objects: SortTable("1F", ("A1", "90"))
        );
        var change = Assert.Single(DxfCompare.Compare(c, moved).Changes);
        Assert.Equal((DxfChangeKind.Changed, "WIPEOUT"), (change.Kind, change.Type));
    }
}
