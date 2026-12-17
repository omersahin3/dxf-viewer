using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Tıklanan nesnenin seçimi (REQ-M05-23): kenar uzaklığı, yazı kutusu, dolgu içi, gizli katman, kaynak nesne ve ölçüler.</summary>
public class DxfPickTests
{
    private static DxfView Parse(string entities, string blocks = "") =>
        new(
            DxfParser.Parse(
                new MemoryStream(
                    Encoding.UTF8.GetBytes(blocks + "0\nSECTION\n2\nENTITIES\n" + entities + "0\nENDSEC\n0\nEOF\n")
                )
            )
        );

    private const string Shapes =
        "0\nLINE\n5\n1A\n8\nDUVAR\n10\n0\n20\n0\n11\n10\n21\n0\n"
        + "0\nCIRCLE\n5\n1B\n8\nKOLON\n10\n20\n20\n0\n40\n2\n"
        + "0\nARC\n5\n1C\n8\nKAPI\n10\n40\n20\n0\n40\n3\n50\n0\n51\n90\n"
        + "0\nLWPOLYLINE\n5\n1D\n8\nMAHAL\n90\n4\n70\n1\n10\n50\n20\n0\n10\n60\n20\n0\n10\n60\n20\n10\n10\n50\n20\n10\n"
        + "0\nTEXT\n5\n1E\n8\nYAZI\n10\n0\n20\n20\n40\n1\n1\nSALON\n";

    [Fact]
    public void Nearest_edge_within_tolerance_is_picked_with_its_measures()
    {
        var v = Parse(Shapes);

        var line = v.Pick(5, 0.05, 0.2)!;
        Assert.Equal(("LINE", "DUVAR"), (line.Entity.Type, line.Entity.Layer));
        Assert.Equal(10, line.Length!.Value, 6);
        Assert.Null(line.Area);
        Assert.Equal(("LINE", 0x1AUL), (line.Source!.Value.Type, line.Source.Value.Handle));

        var circle = v.Pick(22.05, 0, 0.1)!;
        Assert.Equal("CIRCLE", circle.Entity.Type);
        Assert.Equal(4 * Math.PI, circle.Length!.Value, 6);
        Assert.Equal(4 * Math.PI, circle.Area!.Value, 6);

        // Yay yalnızca kendi açı aralığında; dışındaki açıda uç noktalarına uzaklık sayılır.
        var arc = v.Pick(40 + 3 * Math.Cos(Math.PI / 4), 3 * Math.Sin(Math.PI / 4), 0.05)!;
        Assert.Equal("ARC", arc.Entity.Type);
        Assert.Equal(1.5 * Math.PI, arc.Length!.Value, 6);
        Assert.Null(v.Pick(37, 0, 0.05));

        // Kapalı çoklu çizgi kenarından seçilir; içine tıklamak (dolgu değil) seçmez.
        var room = v.Pick(50.05, 5, 0.1)!;
        Assert.Equal(("LWPOLYLINE", 40d, 100d), (room.Entity.Type, room.Length!.Value, room.Area!.Value));
        Assert.Null(v.Pick(55, 5, 0.1));

        // Toleransın dışında hiçbir şey seçilmez.
        Assert.Null(v.Pick(5, 1, 0.2));
    }

    [Fact]
    public void Text_is_picked_inside_its_box_and_hidden_layers_are_skipped()
    {
        var v = Parse(Shapes);
        Assert.Equal("SALON", v.Pick(1.5, 20.5, 0.01)?.Entity.Text);
        Assert.Null(v.Pick(1.5, 20.5, 0.01, new HashSet<string>(["yazi"], StringComparer.OrdinalIgnoreCase)));
        Assert.Null(v.Pick(1.5, 25, 0.01));
    }

    [Fact]
    public void Fill_interior_is_picked_after_edges_and_islands_are_excluded()
    {
        var drawing = new DxfDrawing();
        // 10 × 10 kare, ortasında 4 × 4 ada; üstünden geçen bir çizgi.
        drawing.Entities.Add(
            new DxfEntity
            {
                Type = "HATCH",
                Layer = "TARAMA",
                Pattern = "SOLID",
                Rings = [0, 4],
                Points = [new(0, 0), new(10, 0), new(10, 10), new(0, 10), new(3, 3), new(7, 3), new(7, 7), new(3, 7)],
            }
        );
        drawing.Entities.Add(
            new DxfEntity
            {
                Type = "LINE",
                Layer = "AKS",
                Points = [new(0, 1), new(10, 1)],
            }
        );
        var v = new DxfView(drawing);

        var hatch = v.Pick(1.5, 5, 0.1)!;
        Assert.Equal("HATCH", hatch.Entity.Type);
        Assert.Equal(100 - 16, hatch.Area!.Value, 6);
        Assert.Null(hatch.Length);
        Assert.Null(v.Pick(5, 5, 0.1)); // adanın içi boştur
        Assert.Equal("LINE", v.Pick(5, 1.05, 0.1)!.Entity.Type); // kenar dolgudan önce gelir
        Assert.Equal("HATCH", v.Pick(5, 1.05, 0.01)!.Entity.Type);
    }

    [Fact]
    public void Block_reference_is_reported_as_the_source_and_survives_the_cache()
    {
        const string BlocksSection =
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nKAPI-90\n70\n0\n10\n0\n20\n0\n"
            + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n0.9\n21\n0\n0\nARC\n8\n0\n10\n0\n20\n0\n40\n0.9\n50\n0\n51\n90\n"
            + "0\nENDBLK\n8\n0\n0\nENDSEC\n";
        var v = Parse("0\nINSERT\n5\n2F\n8\nKAPILAR\n2\nKAPI-90\n10\n100\n20\n50\n", BlocksSection);

        var pick = v.Pick(100.45, 50.02, 0.05)!;
        Assert.Equal(("LINE", "KAPILAR"), (pick.Entity.Type, pick.Entity.Layer));
        Assert.Equal(
            ("INSERT", 0x2FUL, "KAPI-90"),
            (pick.Source!.Value.Type, pick.Source.Value.Handle, pick.Source.Value.BlockName)
        );
        Assert.Equal("KAPI-90", v.Pick(100, 50.9, 0.05)!.Source!.Value.BlockName); // bloğun öbür varlığı da aynı nesnedir

        var stream = new MemoryStream();
        DxfBinary.Write(v.Drawing, stream);
        stream.Position = 0;
        var cached = new DxfView(DxfBinary.Read(stream)!);
        Assert.Equal("KAPI-90", cached.Pick(100.45, 50.02, 0.05)!.Source!.Value.BlockName);
    }

    [Fact]
    public void Block_name_is_decoded_like_other_texts()
    {
        // AutoCAD 2007 ve sonrası UTF-8 yazar; ayrıştırıcı satırları Latin-1 okur ve adları sonradan çözer.
        var blocks =
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nÇATI ÖLÇÜ\n70\n0\n10\n0\n20\n0\n"
            + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n1\n21\n0\n0\nENDBLK\n8\n0\n0\nENDSEC\n";
        var v = Parse("0\nINSERT\n5\n30\n8\nOLCU\n2\nÇATI ÖLÇÜ\n10\n0\n20\n0\n", blocks);
        Assert.Equal("ÇATI ÖLÇÜ", v.Pick(0.5, 0, 0.01)!.Source!.Value.BlockName);
    }
}

/// <summary>Disiplin örnekleri (statik, elektrik) mimari çizimle aynı koordinat sisteminde: üst üste açılınca yapının üzerine oturur.</summary>
public class DisciplineSampleTests
{
    [Fact]
    public void Structural_and_electrical_samples_sit_on_the_building()
    {
        var o = new DxfSampleOptions();
        var site = DxfParser.Parse(new MemoryStream(SampleFiles.Dxf(o)));
        var structure = DxfParser.Parse(new MemoryStream(SampleFiles.StructuralDxf(o)));
        var electric = DxfParser.Parse(new MemoryStream(SampleFiles.ElectricalDxf(o)));

        Assert.Equal(["AKS", "KIRIS", "KOLON", "YAZI"], structure.Layers.Select(k => k.Name).Order());
        Assert.Equal(20, structure.Entities.Count(v => v.Layer == "KOLON")); // 4 × 5 aks kesişimi
        Assert.Equal(["ARMATUR", "PANO", "PRIZ", "TESISAT", "YAZI"], electric.Layers.Select(k => k.Name).Order());
        Assert.Equal(0, structure.UnsupportedEntityCount + electric.UnsupportedEntityCount);

        // Kolonlar yapının köşelerinde: vaziyet planındaki YAPI çokgeniyle aynı köşe.
        var building = site.Entities.Single(v => v.Layer == "YAPI");
        var corner = building.Points[0];
        Assert.Contains(structure.Entities, v =>
            v.Layer == "KOLON"
            && v.Points.Any(p => Math.Abs(p.X - (corner.X - 0.25)) < 1e-9 && Math.Abs(p.Y - (corner.Y - 0.25)) < 1e-9)
        );
        // Armatürler yapının içinde.
        var (min, max) = (building.Points.MinBy(p => p.X + p.Y), building.Points.MaxBy(p => p.X + p.Y));
        Assert.All(electric.Entities.Where(v => v.Type == "CIRCLE"), v =>
            Assert.True(
                v.Points[0].X > min.X && v.Points[0].X < max.X && v.Points[0].Y > min.Y && v.Points[0].Y < max.Y
            )
        );
    }
}
