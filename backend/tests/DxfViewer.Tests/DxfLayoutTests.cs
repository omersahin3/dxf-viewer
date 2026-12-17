using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

public class DxfLayoutTests
{
    /// <summary>
    /// Model alanı (1F), etkin düzenin kağıt alanı (*Paper_Space, 1E), etkin olmayan iki düzen (*Paper_Space0, 40;
    /// *Paper_Space1, 41) ve dört katman (DUVAR 10, ANTET 11, VP 12, MOBILYA 13) tanımlı bir çizim.
    /// </summary>
    private static string Drawing(string entities, string blocks = "", string objects = "") =>
        "0\nSECTION\n2\nTABLES\n"
        + "0\nTABLE\n2\nLAYER\n"
        + "0\nLAYER\n5\n10\n2\nDUVAR\n70\n0\n62\n1\n"
        + "0\nLAYER\n5\n11\n2\nANTET\n70\n0\n62\n7\n"
        + "0\nLAYER\n5\n12\n2\nVP\n70\n0\n62\n8\n"
        + "0\nLAYER\n5\n13\n2\nMOBILYA\n70\n0\n62\n3\n0\nENDTAB\n"
        + "0\nTABLE\n2\nBLOCK_RECORD\n"
        + "0\nBLOCK_RECORD\n5\n1F\n2\n*Model_Space\n"
        + "0\nBLOCK_RECORD\n5\n1E\n2\n*Paper_Space\n"
        + "0\nBLOCK_RECORD\n5\n40\n2\n*Paper_Space0\n"
        + "0\nBLOCK_RECORD\n5\n41\n2\n*Paper_Space1\n0\nENDTAB\n0\nENDSEC\n"
        + "0\nSECTION\n2\nBLOCKS\n"
        + blocks
        + "0\nENDSEC\n"
        + "0\nSECTION\n2\nENTITIES\n"
        + entities
        + "0\nENDSEC\n"
        + (objects.Length > 0 ? "0\nSECTION\n2\nOBJECTS\n" + objects + "0\nENDSEC\n" : "")
        + "0\nEOF\n";

    private static DxfDrawing Parse(string dxf) => DxfParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(dxf)));

    private static string Line(
        string handle,
        string layer,
        double x1,
        double y1,
        double x2,
        double y2,
        bool paper = false,
        string owner = "1F"
    ) =>
        $"0\nLINE\n5\n{handle}\n330\n{owner}\n100\nAcDbEntity\n{(paper ? "67\n1\n" : "")}8\n{layer}\n100\nAcDbLine\n10\n{x1}\n20\n{y1}\n30\n0\n11\n{x2}\n21\n{y2}\n31\n0\n";

    /// <summary>Görünüm penceresi: kağıtta merkez ve boyut, modelde görünüm merkezi ve yüksekliği.</summary>
    private static string Viewport(
        string handle,
        int id,
        double cx,
        double cy,
        double width,
        double height,
        double vx,
        double vy,
        double viewHeight,
        double twist = 0,
        int flags = 32864,
        string? clip = null,
        string? frozen = null,
        bool paper = true,
        string owner = "1E",
        double tx = 0,
        double ty = 0
    ) =>
        $"0\nVIEWPORT\n5\n{handle}\n330\n{owner}\n100\nAcDbEntity\n{(paper ? "67\n1\n" : "")}8\nVP\n100\nAcDbViewport\n"
        + $"10\n{cx}\n20\n{cy}\n30\n0\n40\n{width}\n41\n{height}\n68\n{(id == 1 ? 1 : 2)}\n69\n{id}\n12\n{vx}\n22\n{vy}\n"
        + $"16\n0\n26\n0\n36\n1\n17\n{tx}\n27\n{ty}\n37\n0\n42\n50\n45\n{viewHeight}\n50\n0\n51\n{twist}\n72\n1000\n90\n{flags}\n"
        + (clip is null ? "" : $"340\n{clip}\n")
        + (frozen is null ? "" : $"341\n{frozen}\n");

    /// <summary>
    /// LAYOUT nesnesi: kağıt alanı bloğu kaydı, sekme sırası; yazdırma ayarlarında kenar boşlukları (sol, alt, sağ, üst),
    /// kâğıt boyutu (mm) ve döndürme.
    /// </summary>
    private static string Layout(
        string handle,
        string name,
        string record,
        int tabOrder,
        double width = 0,
        double height = 0,
        (double Left, double Bottom, double Right, double Top) margins = default,
        int rotation = 0,
        int units = 1
    ) =>
        $"0\nLAYOUT\n5\n{handle}\n102\n{{ACAD_REACTORS\n330\n1A\n102\n}}\n330\n1A\n100\nAcDbPlotSettings\n1\n\n2\nnone_device\n"
        + $"4\nISO_A3\n6\n\n40\n{margins.Left}\n41\n{margins.Bottom}\n42\n{margins.Right}\n43\n{margins.Top}\n44\n{width}\n45\n{height}\n"
        + $"46\n0\n47\n0\n48\n0\n49\n0\n140\n0\n141\n0\n142\n1\n143\n1\n70\n688\n72\n{units}\n73\n{rotation}\n74\n5\n7\n\n75\n16\n147\n1\n"
        + $"100\nAcDbLayout\n1\n{name}\n70\n1\n71\n{tabOrder}\n10\n0\n20\n0\n11\n420\n21\n297\n12\n0\n22\n0\n32\n0\n"
        + $"14\n0\n24\n0\n34\n0\n15\n0\n25\n0\n35\n0\n146\n0\n13\n0\n23\n0\n33\n0\n16\n1\n26\n0\n36\n0\n17\n0\n27\n1\n37\n0\n76\n0\n"
        + $"330\n{record}\n331\n0\n";

    /// <summary>Etkin düzen "A3" (ENTITIES'te 67 bayraklı), etkin olmayan "Kesit" (*Paper_Space0) ve içeriksiz "Boş".</summary>
    private static string Sample()
    {
        var entities =
            Line("100", "DUVAR", 0, 0, 100, 0)
            + Line("101", "MOBILYA", 0, 10, 100, 10)
            +
            // Etkin düzen: antet çizgisi, kağıt alanının kendi penceresi (1), dikdörtgen pencere ve üçgen kırpılmış pencere.
            Line("A0", "ANTET", 0, 0, 400, 0, paper: true, owner: "1E")
            + Viewport("A1", 1, 210, 148.5, 520, 360, 0, 0, 360)
            + Viewport("A2", 2, 200, 150, 200, 100, 50, 0, 50)
            + "0\nLWPOLYLINE\n5\nB0\n330\n1E\n100\nAcDbEntity\n67\n1\n8\nVP\n100\nAcDbPolyline\n90\n3\n70\n1\n"
            + "10\n300\n20\n0\n10\n400\n20\n0\n10\n350\n20\n80\n"
            + Viewport("A3", 3, 350, 40, 100, 80, 50, 0, 40, flags: 32768 | 0x10000, clip: "B0");
        var blocks =
            "0\nBLOCK\n5\n1D\n330\n1F\n100\nAcDbEntity\n8\n0\n100\nAcDbBlockBegin\n2\n*Model_Space\n70\n0\n10\n0\n20\n0\n30\n0\n3\n*Model_Space\n1\n\n0\nENDBLK\n5\n1C\n330\n1F\n8\n0\n"
            + "0\nBLOCK\n5\n42\n330\n40\n100\nAcDbEntity\n67\n1\n8\n0\n100\nAcDbBlockBegin\n2\n*Paper_Space0\n70\n0\n10\n0\n20\n0\n30\n0\n3\n*Paper_Space0\n1\n\n"
            +
            // Etkin olmayan düzende pencere kimlikleri 0'dır; ilki kağıt alanının kendi penceresidir.
            Viewport("C0", 0, 210, 148.5, 520, 360, 0, 0, 360, owner: "40", paper: false)
            + Viewport("C1", 0, 100, 100, 100, 100, 50, 10, 100, frozen: "13", owner: "40", paper: false)
            + Line("C2", "ANTET", 0, 0, 200, 0, owner: "40")
            + "0\nENDBLK\n5\n43\n330\n40\n8\n0\n"
            + "0\nBLOCK\n5\n44\n330\n41\n100\nAcDbEntity\n67\n1\n8\n0\n100\nAcDbBlockBegin\n2\n*Paper_Space1\n70\n0\n10\n0\n20\n0\n30\n0\n3\n*Paper_Space1\n1\n\n"
            + Viewport("D0", 0, 210, 148.5, 520, 360, 0, 0, 360, owner: "41", paper: false)
            + "0\nENDBLK\n5\n45\n330\n41\n8\n0\n";
        var objects =
            Layout("E0", "Model", "1F", 0)
            + Layout("E2", "Kesit", "40", 2, 297, 420, (5, 10, 15, 20), rotation: 1)
            + Layout("E1", "A3", "1E", 1, 420, 297, (7.5, 20, 7.5, 20))
            + Layout("E3", "Boş", "41", 3, 420, 297);
        return Drawing(entities, blocks, objects);
    }

    private static void Near(double expected, double actual) =>
        Assert.True(Math.Abs(expected - actual) < 1e-9, $"beklenen {expected}, bulunan {actual}");

    [Fact]
    public void Paper_space_entities_stay_out_of_the_model()
    {
        var c = Parse(Sample());
        Assert.Equal(["DUVAR", "MOBILYA"], c.Entities.Select(v => v.Layer));
        Assert.Equal([0x100UL, 0x101UL], c.Objects.Select(o => o.Handle));
        Assert.Equal(0, c.UnsupportedEntityCount);
        Assert.Equal((0, 0), (c.Bounds()!.Value.Min.X, c.Bounds()!.Value.Min.Y));
        Assert.Equal(100, c.Bounds()!.Value.Max.X);
    }

    [Fact]
    public void Layouts_follow_tab_order_and_empty_ones_are_dropped()
    {
        var c = Parse(Sample());
        Assert.Equal(["A3", "Kesit"], c.Layouts.Select(l => l.Name));
        Assert.Contains("ANTET", c.AllLayerNames());
    }

    [Fact]
    public void Active_layout_has_its_paper_entities_and_viewports_but_not_the_paper_space_view()
    {
        var a3 = Parse(Sample()).Layouts[0];
        // Antet çizgisi, dikdörtgen pencerenin çerçevesi ve kırpma sınırı olan üçgen.
        Assert.Equal(["LINE", "LWPOLYLINE", "LWPOLYLINE"], a3.Content.Entities.Select(v => v.Type));
        Assert.Equal(2, a3.Viewports.Count);

        var v = a3.Viewports[0];
        Assert.Equal(
            (new Point(200, 150), 200.0, 100.0, new Point(50, 0), 2.0, 1),
            (v.Center, v.Width, v.Height, v.ViewCenter, v.Scale, v.Order)
        );
        Assert.Null(v.Clip);
        var frame = a3.Content.Entities[v.Order];
        Assert.Equal(("VP", true), (frame.Layer, frame.IsClosed));
        Assert.Equal(
            [new Point(100, 100), new Point(300, 100), new Point(300, 200), new Point(100, 200)],
            frame.Points
        );
        // Model (0, 0)–(100, 0) kâğıtta (100, 150)–(300, 150).
        Assert.Equal(new Point(100, 150), v.ModelToPaper.Apply(new Point(0, 0)));
        Assert.Equal(new Point(25, 0), v.ToModel(new Point(150, 150)));

        // Kırpılmış pencerenin çerçevesi eklenmez; kırpma çokgeni sınır varlığının noktalarıdır.
        var clipped = a3.Viewports[1];
        Assert.Equal([new Point(300, 0), new Point(400, 0), new Point(350, 80)], clipped.Clip!);
        Assert.Equal(3, clipped.Order);
        Assert.True(clipped.Contains(new Point(350, 20)));
        Assert.False(clipped.Contains(new Point(305, 70)));
    }

    [Fact]
    public void Paper_sheet_comes_from_paper_size_margins_and_rotation()
    {
        var c = Parse(Sample());
        // A3 yatay, kenar boşlukları sol 7,5 alt 20: düzenin başlangıcı yazdırılabilir alanın köşesinde.
        Assert.Equal((new Point(-7.5, -20), new Point(412.5, 277)), c.Layouts[0].Paper);
        // Dikey A3 90° döndürülmüş: düzenin solunda kâğıdın alt kenarı (10), altında sağ kenarı (15).
        Assert.Equal((new Point(-10, -15), new Point(410, 282)), c.Layouts[1].Paper);
    }

    [Fact]
    public void Inactive_layout_skips_its_first_viewport_and_maps_frozen_layers()
    {
        var kesit = Parse(Sample()).Layouts[1];
        Assert.Equal(["LWPOLYLINE", "LINE"], kesit.Content.Entities.Select(v => v.Type));
        var v = Assert.Single(kesit.Viewports);
        Assert.Equal((1.0, new Point(50, 10)), (v.Scale, v.ViewCenter));
        Assert.Equal(["MOBILYA"], v.FrozenLayers);
    }

    [Fact]
    public void Twisted_view_rotates_the_model_around_the_view_center()
    {
        // 90° dönük görünüm; görünüm merkezi görüntü koordinatında (hedef noktası 10, 0'dan).
        var c = Parse(
            Drawing(
                Line("100", "DUVAR", 0, 0, 100, 0)
                    + Viewport("A1", 1, 0, 0, 10, 10, 0, 0, 10)
                    + Viewport("A2", 2, 100, 100, 50, 50, 0, 5, 50, twist: 90, tx: 10)
            )
        );
        var v = Assert.Single(Assert.Single(c.Layouts).Viewports);
        Assert.Equal("Kağıt alanı", c.Layouts[0].Name);
        // Görüntü koordinatındaki (0, 5) modelde hedeften −90° döndürülmüş yönde: (10 + 5, 0).
        Near(15, v.ViewCenter.X);
        Near(0, v.ViewCenter.Y);
        // Modelde +X yönü kâğıtta +Y yönüne döner.
        var p = v.ModelToPaper.Apply(new Point(25, 0));
        Near(100, p.X);
        Near(110, p.Y);
        var back = v.ToModel(p);
        Near(25, back.X);
        Near(0, back.Y);
    }

    [Fact]
    public void Viewport_marked_off_is_not_shown()
    {
        var c = Parse(
            Drawing(
                Line("A0", "ANTET", 0, 0, 1, 0, paper: true, owner: "1E")
                    + Viewport("A1", 1, 0, 0, 10, 10, 0, 0, 10)
                    + Viewport("A2", 2, 100, 100, 50, 50, 0, 0, 50, flags: 32768 | 0x20000)
            )
        );
        Assert.Empty(Assert.Single(c.Layouts).Viewports);
    }

    [Fact]
    public void Attributes_follow_their_insert_into_paper_space()
    {
        var blocks =
            "0\nBLOCK\n5\n60\n330\n1F\n8\n0\n2\nANTET_BLOK\n70\n2\n10\n0\n20\n0\n"
            + Line("61", "0", 0, 0, 10, 0)
            + "0\nENDBLK\n5\n62\n8\n0\n";
        var entities =
            "0\nINSERT\n5\n70\n330\n1E\n100\nAcDbEntity\n67\n1\n8\nANTET\n100\nAcDbBlockReference\n66\n1\n2\nANTET_BLOK\n10\n5\n20\n5\n"
            + "0\nATTRIB\n5\n71\n330\n70\n100\nAcDbEntity\n8\nANTET\n100\nAcDbText\n10\n5\n20\n5\n40\n2\n1\nPAFTA 1\n100\nAcDbAttribute\n2\nNO\n70\n0\n"
            + "0\nSEQEND\n5\n72\n330\n70\n8\nANTET\n";
        var c = Parse(Drawing(entities, blocks));
        Assert.Empty(c.Entities);
        Assert.Equal(["LINE", "TEXT"], Assert.Single(c.Layouts).Content.Entities.Select(v => v.Type));
        Assert.Equal(1, c.Layouts[0].Content.BlockReferenceCount);
        Assert.Equal(0, c.BlockReferenceCount);
    }

    [Fact]
    public void Layouts_survive_the_disk_cache()
    {
        var original = Parse(Sample());
        var entry = new MemoryStream();
        DxfBinary.Write(original, entry);
        entry.Position = 0;
        var loaded = DxfBinary.Read(entry)!;
        Assert.Equal(
            original.Layouts.Select(l => (l.Name, l.TabOrder, l.Paper, l.Inches)),
            loaded.Layouts.Select(l => (l.Name, l.TabOrder, l.Paper, l.Inches))
        );
        for (var i = 0; i < original.Layouts.Count; i++)
        {
            Assert.Equal(original.Layouts[i].Content.Entities, loaded.Layouts[i].Content.Entities, (a, b) =>
                a.Type == b.Type && a.Points.SequenceEqual(b.Points)
            );
            Assert.Equal(original.Layouts[i].Content.Objects, loaded.Layouts[i].Content.Objects);
            Assert.Equal(original.Layouts[i].Viewports.Count, loaded.Layouts[i].Viewports.Count);
            for (var j = 0; j < original.Layouts[i].Viewports.Count; j++)
            {
                var (a, b) = (original.Layouts[i].Viewports[j], loaded.Layouts[i].Viewports[j]);
                Assert.Equal(
                    (a.Center, a.Width, a.Height, a.ViewCenter, a.Scale, a.Twist, a.Order),
                    (b.Center, b.Width, b.Height, b.ViewCenter, b.Scale, b.Twist, b.Order)
                );
                Assert.Equal(a.FrozenLayers, b.FrozenLayers);
                Assert.Equal(a.Clip, b.Clip);
            }
        }
    }

    [Fact]
    public void Pick_in_layout_prefers_paper_then_looks_through_the_viewport()
    {
        var view = new DxfView(Parse(Sample()));

        // Antet çizgisinin üstü: kağıttaki nesne.
        var (paper, none) = view.PickInLayout(0, 20, 0.5, 1)!.Value;
        Assert.Null(none);
        Assert.Equal("ANTET", paper.Entity.Layer);

        // Pencerenin içinde: model (25, 0,25) noktası; duvar çizgisi model koordinatında, uzunluğu model biriminde.
        var (wall, viewport) = view.PickInLayout(0, 150, 150.5, 1)!.Value;
        Assert.Equal(0, viewport);
        Assert.Equal("DUVAR", wall.Entity.Layer);
        Assert.Equal([new Point(0, 0), new Point(100, 0)], wall.Entity.Points);
        Assert.Equal(100, wall.Length);
        Assert.Equal(0x100UL, wall.Source!.Value.Handle);

        // "Kesit" düzeninin penceresinde MOBILYA dondurulmuş: model (25, 5) iki çizgiye eşit uzaklıkta; sonra çizilen
        // MOBILYA yerine duvar seçilir. Yalnızca MOBILYA'nın yakınında hiçbir şey seçilmez.
        var (picked, _) = view.PickInLayout(1, 75, 95, 6)!.Value;
        Assert.Equal("DUVAR", picked.Entity.Layer);
        Assert.Null(view.PickInLayout(1, 75, 100.2, 0.5));
    }
}
