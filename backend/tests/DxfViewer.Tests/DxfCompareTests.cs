using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

public class DxfCompareTests
{
    private static DxfDrawing Read(string entities, string blocks = "") =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(blocks + "0\nSECTION\n2\nENTITIES\n" + entities + "0\nENDSEC\n0\nEOF\n")
            )
        );

    private static string Line(string handle, double x1, double y1, double x2, double y2, string layer = "DUVAR") =>
        $"0\nLINE\n5\n{handle}\n330\n1F\n100\nAcDbEntity\n8\n{layer}\n100\nAcDbLine\n10\n{x1}\n20\n{y1}\n11\n{x2}\n21\n{y2}\n";

    private static string Text(string handle, double x, double y, string text) =>
        $"0\nTEXT\n5\n{handle}\n8\nYAZI\n10\n{x}\n20\n{y}\n40\n2.5\n1\n{text}\n";

    /// <summary>Ölçü (DIMENSION) görüntüsü anonim bloktadır; AutoCAD her kayıtta bu blokları yeniden numaralandırır.</summary>
    private static string DimensionBlock(string name, double x) =>
        $"0\nBLOCK\n8\n0\n2\n{name}\n70\n1\n10\n0\n20\n0\n0\nLINE\n8\n0\n10\n{x}\n20\n0\n11\n{x + 10}\n21\n0\n0\nENDBLK\n";

    private static string Dimension(string handle, string block) =>
        $"0\nDIMENSION\n5\n{handle}\n8\nOLCU\n2\n{block}\n10\n0\n20\n0\n70\n32\n";

    [Fact]
    public void Parser_records_model_space_objects_with_handles_and_entity_ranges()
    {
        // BLOCKS bölümü ENTITIES'ten sonra: blok referansı dosya sonunda açılır, aralığı yine de doğru olmalı.
        var dxf =
            "0\nSECTION\n2\nENTITIES\n"
            + Line("A1", 0, 0, 1, 0)
            + "0\nINSERT\n5\nA2\n8\nKAPILAR\n2\nKAPI\n10\n10\n20\n0\n"
            + "0\nCIRCLE\n5\nA3\n8\nDUVAR\n10\n5\n20\n5\n40\n1\n"
            + "0\n3DSOLID\n5\nA4\n8\nKATI\n"
            + "0\nENDSEC\n"
            + "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nKAPI\n70\n0\n10\n0\n20\n0\n"
            + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n1\n21\n0\n0\nLINE\n8\n0\n10\n0\n20\n0\n11\n0\n21\n1\n0\nENDBLK\n0\nENDSEC\n0\nEOF\n";
        var c = DxfParser.Parse(new MemoryStream(Encoding.ASCII.GetBytes(dxf)));

        Assert.Equal(["LINE", "INSERT", "CIRCLE", "3DSOLID"], c.Objects.Select(o => o.Type));
        Assert.Equal([0xA1UL, 0xA2UL, 0xA3UL, 0xA4UL], c.Objects.Select(o => o.Handle));
        Assert.Equal([1, 2, 1, 0], c.Objects.Select(o => o.Count));
        var insert = c.Objects[1];
        Assert.All(c.Entities.Skip(insert.Start).Take(insert.Count), v => Assert.Equal("KAPILAR", v.Layer));
        Assert.Equal(10, c.Entities[insert.Start].Points[0].X);
        Assert.Equal("CIRCLE", c.Entities[c.Objects[2].Start].Type);
        Assert.Equal(1, c.UnsupportedEntityCount);
    }

    [Fact]
    public void Added_deleted_and_changed_objects_are_found_by_handle()
    {
        var v1 = Read(
            Line("10", 0, 0, 10, 0) + Line("11", 0, 0, 0, 10) + Line("12", 50, 50, 60, 50) + Text("13", 0, 20, "SALON")
        );
        // 11 taşındı, 12 silindi, 13'ün yazısı değişti, 14 eklendi; 10 aynı (sahip işaretçisi 330 değişse bile).
        var v2 = Read(
            Line("10", 0, 0, 10, 0).Replace("330\n1F", "330\n2A")
                + Line("11", 1, 0, 1, 10)
                + Text("13", 0, 20, "SALON 2")
                + Line("14", 100, 100, 110, 100)
        );

        var r = DxfCompare.Compare(v1, v2);
        Assert.Equal(1, r.Unchanged);
        var added = Assert.Single(r.Changes, c => c.Kind == DxfChangeKind.Added);
        Assert.Equal(0x14UL, added.After!.Value.Handle);
        Assert.Equal(new Point(100, 100), added.Min);
        var deleted = Assert.Single(r.Changes, c => c.Kind == DxfChangeKind.Deleted);
        Assert.Equal(0x12UL, deleted.Before!.Value.Handle);
        var changed = r.Changes.Where(c => c.Kind == DxfChangeKind.Changed).ToList();
        Assert.Equal([0x11UL, 0x13UL], changed.Select(c => c.After!.Value.Handle).Order());
        // Taşınan nesnenin kutusu eski ve yeni konumu birlikte kapsar.
        var moved = changed.Single(c => c.Type == "LINE");
        Assert.Equal((new Point(0, 0), new Point(1, 10)), (moved.Min, moved.Max));
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void Renumbered_anonymous_blocks_are_not_changes_but_their_content_is()
    {
        // Aynı ölçü: v2'de blok adı *D1 → *D7 (AutoCAD yeniden kaydetti). İkinci ölçünün değeri (geometrisi) değişti.
        var v1 = Read(
            Dimension("20", "*D1") + Dimension("21", "*D2"),
            "0\nSECTION\n2\nBLOCKS\n" + DimensionBlock("*D1", 0) + DimensionBlock("*D2", 50) + "0\nENDSEC\n"
        );
        var v2 = Read(
            Dimension("20", "*D7") + Dimension("21", "*D8"),
            "0\nSECTION\n2\nBLOCKS\n" + DimensionBlock("*D7", 0) + DimensionBlock("*D8", 55) + "0\nENDSEC\n"
        );

        var r = DxfCompare.Compare(v1, v2);
        Assert.Equal(1, r.Unchanged);
        var changed = Assert.Single(r.Changes);
        Assert.Equal(
            (DxfChangeKind.Changed, "DIMENSION", 0x21UL),
            (changed.Kind, changed.Type, changed.After!.Value.Handle)
        );
    }

    [Fact]
    public void Changed_block_reference_shows_only_the_differing_part()
    {
        // Kat planı bloğunda yalnızca bir çizgi 5'ten 7'ye kaydı; referansın kendisi aynı.
        static string Plan(double x) =>
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nPLAN\n70\n0\n10\n0\n20\n0\n"
            + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n10\n21\n0\n0\nLINE\n8\n0\n10\n0\n20\n0\n11\n0\n21\n10\n"
            + $"0\nLINE\n8\n0\n10\n{x}\n20\n5\n11\n{x}\n21\n6\n0\nENDBLK\n0\nENDSEC\n";
        const string InsertEntity = "0\nINSERT\n5\n40\n8\nPLANLAR\n2\nPLAN\n10\n100\n20\n0\n";

        var c = Assert.Single(DxfCompare.Compare(Read(InsertEntity, Plan(5)), Read(InsertEntity, Plan(7))).Changes);
        Assert.Equal((DxfChangeKind.Changed, "INSERT"), (c.Kind, c.Type));
        Assert.Equal(3, c.After!.Value.Count);
        Assert.Single(c.BeforeEntities);
        Assert.Single(c.AfterEntities);
        Assert.Equal((new Point(105, 5), new Point(107, 6)), (c.Min, c.Max));
    }

    [Fact]
    public void Recreated_object_with_a_new_handle_is_a_change_showing_only_its_difference()
    {
        // Ölçü grubu bloğu kopyalanıp düzenlenmiş, eskisi silinmiş: tanıtıcı 50 → 51, dört çizgiden biri değişmiş.
        static string Group(double x) =>
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nOLCULER\n70\n0\n10\n0\n20\n0\n"
            + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n10\n21\n0\n0\nLINE\n8\n0\n10\n0\n20\n1\n11\n10\n21\n1\n0\nLINE\n8\n0\n10\n0\n20\n2\n11\n10\n21\n2\n"
            + $"0\nLINE\n8\n0\n10\n{x}\n20\n3\n11\n10\n21\n3\n0\nENDBLK\n0\nENDSEC\n";
        var v1 = Read("0\nINSERT\n5\n50\n8\nOLCU\n2\nOLCULER\n10\n0\n20\n0\n", Group(0));
        var v2 = Read("0\nINSERT\n5\n51\n8\nOLCU\n2\nOLCULER\n10\n0\n20\n0\n", Group(4));

        var c = Assert.Single(DxfCompare.Compare(v1, v2).Changes);
        Assert.Equal((DxfChangeKind.Changed, 0x50UL, 0x51UL), (c.Kind, c.Before!.Value.Handle, c.After!.Value.Handle));
        Assert.Single(c.AfterEntities);
        Assert.Equal((new Point(0, 3), new Point(10, 3)), (c.Min, c.Max));

        // Ortak varlığı yarıdan az olan yeni nesne eklenmiş, eskisi silinmiş sayılır.
        static string Other() =>
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nOLCULER\n70\n0\n10\n0\n20\n0\n"
            + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n10\n21\n0\n0\nLINE\n8\n0\n10\n5\n20\n5\n11\n9\n21\n9\n0\nLINE\n8\n0\n10\n6\n20\n6\n11\n9\n21\n8\n"
            + "0\nLINE\n8\n0\n10\n7\n20\n7\n11\n9\n21\n7\n0\nENDBLK\n0\nENDSEC\n";
        var r = DxfCompare.Compare(v1, Read("0\nINSERT\n5\n51\n8\nOLCU\n2\nOLCULER\n10\n0\n20\n0\n", Other()));
        Assert.Equal([DxfChangeKind.Added, DxfChangeKind.Deleted], r.Changes.Select(x => x.Kind).Order());
    }

    [Fact]
    public void Coordinate_drift_from_resaving_is_not_a_change()
    {
        // Çizim 100 birim; tolerans milyonda biri (0,0001). Bloktaki ve tek başına duran çizgide 0,00002'lik kayma
        // yeniden kaydetmenin sayısal gürültüsüdür; 0,01'lik kayma gerçek değişikliktir.
        static string Plan(double drift) =>
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nPLAN\n70\n0\n10\n0\n20\n0\n"
            + $"0\nLINE\n8\n0\n10\n{0.3333333 + drift}\n20\n0\n11\n10\n21\n0\n0\nENDBLK\n0\nENDSEC\n";
        var v1 = Read("0\nINSERT\n5\n40\n8\nP\n2\nPLAN\n10\n0\n20\n0\n" + Line("41", 0.1234567, 0, 100, 100), Plan(0));
        var drifted = Read(
            "0\nINSERT\n5\n40\n8\nP\n2\nPLAN\n10\n0\n20\n0\n" + Line("41", 0.1234567 + 2e-5, 0, 100, 100),
            Plan(2e-5)
        );
        var r = DxfCompare.Compare(v1, drifted);
        Assert.Empty(r.Changes);
        Assert.Equal(2, r.Unchanged);

        var moved = Read(
            "0\nINSERT\n5\n40\n8\nP\n2\nPLAN\n10\n0\n20\n0\n" + Line("41", 0.1234567, 0, 100, 100),
            Plan(0.01)
        );
        Assert.Equal("INSERT", Assert.Single(DxfCompare.Compare(v1, moved).Changes).Type);
    }

    [Fact]
    public void Simplify_drops_points_closer_than_tolerance_to_the_line()
    {
        // 1 birim yarıçaplı yarım çember, 5°'lik 37 nokta: 0,01 toleransta yarısından azı yeter, uçlar korunur.
        var arc = Enumerable
            .Range(0, 37)
            .Select(i => new Point(Math.Cos(i * Math.PI / 36), Math.Sin(i * Math.PI / 36)))
            .ToArray();
        var light = DxfGeometry.Simplify(arc, 0.01);
        Assert.InRange(light.Count, 8, 18);
        Assert.Equal(arc[0], light[0]);
        Assert.Equal(arc[^1], light[^1]);
        // Her özgün nokta seyreltilmiş çizgiye toleranstan yakın.
        static double Distance(Point p, Point a, Point b)
        {
            double dx = b.X - a.X,
                dy = b.Y - a.Y;
            var t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / (dx * dx + dy * dy), 0, 1);
            return Math.Sqrt(Math.Pow(p.X - a.X - t * dx, 2) + Math.Pow(p.Y - a.Y - t * dy, 2));
        }
        Assert.All(arc, p => Assert.True(light.Zip(light.Skip(1)).Min(s => Distance(p, s.First, s.Second)) <= 0.01));
        Assert.Same(arc, DxfGeometry.Simplify(arc, 0));
        Assert.Equal(
            [new Point(0, 0), new Point(10, 0)],
            DxfGeometry.Simplify([new(0, 0), new(5, 0.001), new(10, 0)], 0.01)
        );
    }

    [Fact]
    public void Change_of_a_property_that_is_not_drawn_has_no_geometry()
    {
        // Gölge modu (kod 284) görüntüleyicide çizilmez: değişiklik sayılır ama gösterilecek varlık yoktur.
        var c = Assert.Single(
            DxfCompare
                .Compare(
                    Read(Line("10", 0, 0, 10, 0)),
                    Read(Line("10", 0, 0, 10, 0).Replace("8\nDUVAR", "8\nDUVAR\n284\n1"))
                )
                .Changes
        );
        Assert.Equal(DxfChangeKind.Changed, c.Kind);
        Assert.False(c.HasGeometry);
        Assert.Empty(c.AfterEntities);
    }

    [Fact]
    public void Objects_without_matching_handles_are_matched_by_content()
    {
        // Tanıtıcısız (eski ya da başka programla üretilmiş) DXF: aynı içerik aynı sayılır, yalnızca yeni çizgi eklenmiştir.
        const string HorizontalLine = "0\nLINE\n8\nDUVAR\n10\n0\n20\n0\n11\n5\n21\n0\n",
            VerticalLine = "0\nLINE\n8\nDUVAR\n10\n0\n20\n0\n11\n0\n21\n5\n";
        var r = DxfCompare.Compare(
            Read(HorizontalLine + VerticalLine),
            Read(VerticalLine + HorizontalLine + "0\nLINE\n8\nDUVAR\n10\n9\n20\n9\n11\n9\n21\n12\n")
        );
        Assert.Equal(2, r.Unchanged);
        Assert.Equal(DxfChangeKind.Added, Assert.Single(r.Changes).Kind);
    }

    [Fact]
    public void Identical_drawings_have_no_changes_and_unsupported_changes_have_no_geometry()
    {
        var drawing = Line("10", 0, 0, 10, 0) + "0\n3DSOLID\n5\n30\n8\nKATI\n1\nACIS 1\n";
        Assert.Empty(DxfCompare.Compare(Read(drawing), Read(drawing)).Changes);

        var r = DxfCompare.Compare(Read(drawing), Read(drawing.Replace("ACIS 1", "ACIS 2")));
        var change = Assert.Single(r.Changes);
        Assert.Equal(("3DSOLID", false), (change.Type, change.HasGeometry));
        Assert.Empty(r.Areas);
    }

    [Fact]
    public void Nearby_changes_form_areas_and_distant_ones_stay_apart()
    {
        var v1 = Read(Line("1", 0, 0, 1, 0));
        // Sol altta birbirine yakın üç ekleme, sağ üstte bir ekleme.
        var v2 = Read(
            Line("1", 0, 0, 1, 0)
                + Line("2", 0, 2, 1, 2)
                + Line("3", 2, 0, 3, 0)
                + Line("4", 2, 2, 3, 2)
                + Line("5", 1000, 1000, 1001, 1000)
        );
        var r = DxfCompare.Compare(v1, v2);
        Assert.Equal(2, r.Areas.Count);
        Assert.Equal([3, 1], r.Areas.OrderBy(a => a.MinX).Select(a => a.Added));
        // Sıralama: üstteki alan önce.
        Assert.Equal(1000, r.Areas[0].MinX);
    }

    [Fact]
    public void Unit_change_and_disjoint_extents_are_reported()
    {
        const string MillimetreHeader = "0\nSECTION\n2\nHEADER\n9\n$INSUNITS\n70\n4\n0\nENDSEC\n",
            MetreHeader = "0\nSECTION\n2\nHEADER\n9\n$INSUNITS\n70\n6\n0\nENDSEC\n";
        var r = DxfCompare.Compare(
            Read(Line("1", 0, 0, 1, 0), MillimetreHeader),
            Read(Line("1", 5000, 5000, 5001, 5000), MetreHeader)
        );
        Assert.Equal(2, r.Warnings.Count);
        Assert.Contains("birimleri farklı (mm / m)", r.Warnings[0]);
        Assert.Contains("örtüşmüyor", r.Warnings[1]);
    }

    [Fact]
    public void Binary_record_keeps_objects()
    {
        var c = Read(Line("A1", 0, 0, 1, 0) + "0\n3DSOLID\n5\nA4\n8\nKATI\n");
        var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        var loaded = DxfBinary.Read(entry)!;
        Assert.Equal(c.Objects, loaded.Objects);
        Assert.Empty(DxfCompare.Compare(c, loaded).Changes);
    }
}
