using System.Text.RegularExpressions;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>
/// Görüntüleyici örnekleri (<see cref="ViewerSamples"/>): her örnek desteklenmeyen kayıt bırakmadan açılmalı, gösterdiği
/// özellikler çizimde olmalı, panoları pafta listesinde adıyla görünmeli ve proje dosyası içine gömülü DXF'iyle
/// yüklemenin beklediği PDF/A-3 olmalı.
/// </summary>
public class ViewerSampleTests
{
    public static TheoryData<string> Names => [.. ViewerSamples.All.Select(s => s.FileName)];

    private static ViewerSample Sample(string fileName) => ViewerSamples.All.Single(s => s.FileName == fileName);

    private static DxfDrawing Parse(byte[] dxf) => DxfParser.Parse(new MemoryStream(dxf));

    private static DxfDrawing Parse(string fileName) => Parse(Sample(fileName).Build().Dxf);

    private static HashSet<string> Types(DxfDrawing d) => [.. d.Objects.Select(o => o.Type)];

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_sample_opens_without_unsupported_records_and_lists_its_panels(string fileName)
    {
        var drawing = Sample(fileName).Build();
        var d = Parse(drawing.Dxf);

        Assert.Equal("AC1024", d.Version);
        Assert.Equal(6, d.Unit);
        Assert.Equal(0, d.UnsupportedEntityCount);
        Assert.NotEmpty(d.Entities);
        // Panolar PAFTA katmanındaki çerçeveleriyle pafta listesinde, başlıklarıyla ve çizimdeki sırayla görünür.
        var regions = new DxfView(d).Regions;
        Assert.Equal(drawing.Panels.Select(p => p.Title), regions.Select(r => r.Name));
        Assert.Equal(
            drawing.Panels.Select(p => (p.MinX, p.MinY, p.MaxX, p.MaxY)),
            regions.Select(r => (r.MinX, r.MinY, r.MaxX, r.MaxY))
        );
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_sample_is_a_pdfa3_project_file_with_its_dxf_embedded(string fileName)
    {
        var sample = Sample(fileName);
        Assert.Matches(new Regex(@"^MIM-\d{2}(-R\d{1,2})?\.pdf$"), sample.FileName);
        var pdf = sample.ProjectPdf("DXF Görüntüleyici Örnekleri");
        var r = ProjectPdf.Inspect(new MemoryStream(pdf));

        Assert.Null(r.Problem);
        Assert.Equal("PDF/A-3b", r.PdfAName);
        Assert.Equal(sample.DxfName, r.Dxf!.Name);
        using var embedded = r.Document!.OpenEmbeddedFile(r.Dxf);
        var bytes = new MemoryStream();
        embedded.CopyTo(bytes);
        // Üretim belirlenimcidir: aynı örnek her seferinde aynı baytları verir.
        Assert.Equal(sample.Build().Dxf, bytes.ToArray());
    }

    [Fact]
    public void Text_sample_has_styles_flags_attachments_and_inline_formatting()
    {
        var d = Parse("MIM-02.pdf");
        Assert.Contains(d.Entities, v => v.Type == "TEXT" && v.Backward);
        Assert.Contains(d.Entities, v => v.Type == "TEXT" && v.WidthFactor is < 1);
        Assert.Contains(d.Entities, v => v.Type == "TEXT" && v.WidthFactor is > 1);
        Assert.Contains(d.Entities, v => v.Bold);
        Assert.Contains(d.Entities, v => v.Italic);
        Assert.Equal(
            Enumerable.Range(1, 9),
            d.Entities.Where(v => v.Type == "MTEXT" && v.Attachment is not null)
                .Select(v => v.Attachment!.Value)
                .Distinct()
                .Order()
        );
        Assert.Contains(d.Entities, v => v.Spans is { Count: > 3 });
        Assert.Contains(d.Entities, v => v.Paragraphs?.Any(p => p.Tabs.Count > 0) == true);
        Assert.Contains(d.Entities, v => v.Paragraphs?.Any(p => p.Indent != 0) == true);
    }

    [Fact]
    public void Line_sample_has_linetypes_lineweights_widths_colors_and_transparency()
    {
        var d = Parse("MIM-03.pdf");
        Assert.True(d.LineweightDisplay);
        foreach (var name in new[] { "DASHED", "CENTER", "HIDDEN", "PHANTOM", "DOT", "DASHDOT" })
        {
            Assert.True(d.Linetypes.ContainsKey(name), name);
        }

        foreach (var name in new[] { "GAZ", "SICAK_SU", "ZIGZAG", "BATTING", "TRACKS" })
        {
            Assert.True(d.LinetypeShapes.ContainsKey(name), name);
        }

        Assert.Contains(d.Entities, v => v.Lineweight is >= 100);
        Assert.Contains(d.Entities, v => v.Widths is { Count: > 0 });
        Assert.True(d.Entities.Select(v => v.Color).Distinct().Count() > 255);
        Assert.Contains(d.Entities, v => v.Alpha is > 0 and < 255);
    }

    [Fact]
    public void Fill_sample_has_patterns_islands_gradients_wipeout_and_draw_order()
    {
        var d = Parse("MIM-04.pdf");
        var hatches = d.Entities.Where(v => v.Type == "HATCH").ToList();
        Assert.Contains(hatches, v => v.PatternLines is { Count: > 1 });
        Assert.Contains(hatches, v => v.Rings is { Count: > 1 });
        Assert.Equal(9, hatches.Where(v => v.Gradient is not null).Select(v => v.Gradient!.Name).Distinct().Count());
        Assert.Contains("WIPEOUT", Types(d));
        Assert.Contains("SOLID", Types(d));
    }

    [Fact]
    public void Block_sample_has_every_dimension_kind_leaders_tables_and_ole()
    {
        var d = Parse("MIM-05.pdf");
        var types = Types(d);
        foreach (
            var type in new[]
            {
                "INSERT",
                "DIMENSION",
                "ARC_DIMENSION",
                "LARGE_RADIAL_DIMENSION",
                "LEADER",
                "MULTILEADER",
                "ACAD_TABLE",
                "OLE2FRAME",
            }
        )
        {
            Assert.Contains(type, types);
        }
        // Her kayıt çizime açılır (boş kalan yok): ölçü blokları, tablolar, öncüler, OLE resmi.
        Assert.All(d.Objects, o => Assert.True(o.Count > 0, $"{o.Type} {o.Handle:X}"));
        Assert.Contains(d.Entities, v => v.Text == "SALON");
        Assert.Contains(d.Entities, v => v.Text == "MAHAL LİSTESİ");
        Assert.Contains(d.Entities, v => v.Text == "358,50");
        Assert.Contains(d.Entities, v => v.Text?.StartsWith('Ø') == true);
    }

    [Fact]
    public void Curve_sample_has_curves_sat_edges_and_a_paper_layout()
    {
        var d = Parse("MIM-06.pdf");
        var types = Types(d);
        foreach (var type in new[] { "SPLINE", "ELLIPSE", "REGION", "3DSOLID" })
        {
            Assert.Contains(type, types);
        }
        // Üstten bakışta düşey kenarlar noktaya iner ve çizilmez: bölge 4 doğru + çember, kutu 8 doğru, silindir 2 çember.
        Assert.Equal([5, 8, 2], d.Objects.Where(o => o.Type is "REGION" or "3DSOLID").Select(o => o.Count));

        var layout = Assert.Single(d.Layouts);
        Assert.Equal("A3 PAFTA", layout.Name);
        Assert.Equal(2, layout.Viewports.Count);
        var plan = layout.Viewports.Single(v => v.Clip is null);
        Assert.Equal(10, plan.Scale, 6);
        Assert.Equal(["MOBILYA"], plan.FrozenLayers);
        var detail = layout.Viewports.Single(v => v.Clip is not null);
        Assert.Equal(20, detail.Scale, 6);
        Assert.Equal(8, detail.Clip!.Count);
    }

    [Fact]
    public void Flat_versions_differ_by_added_deleted_and_changed_objects()
    {
        var before = Parse("MIM-07.pdf");
        var after = Parse("MIM-07-R1.pdf");
        var c = DxfCompare.Compare(before, after);

        // Eklenen: balkon kenarı, korkuluk, balkon kapısı, BALKON yazısı. Silinen: dolap.
        Assert.Equal(4, c.Count(DxfChangeKind.Added));
        var deleted = Assert.Single(c.Changes, x => x.Kind == DxfChangeKind.Deleted);
        Assert.Equal("D_DOLAP", deleted.Before!.Value.BlockName);
        // Değişen: kaydırılan bölme, iki mahal yazısı, banyo taraması, sürüm yazısı.
        Assert.Equal(
            ["HATCH", "LWPOLYLINE", "MTEXT", "MTEXT", "TEXT"],
            c.Changes.Where(x => x.Kind == DxfChangeKind.Changed).Select(x => x.Type).Order()
        );
        Assert.Empty(c.Warnings);
        Assert.NotEmpty(c.Areas);
    }
}
