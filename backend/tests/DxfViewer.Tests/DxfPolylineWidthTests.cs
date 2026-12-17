using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Çoklu çizgi genişliği: sabit (43), köşe başına başlangıç/bitiş (40/41), yaylar, eski tip POLYLINE, bloklar.</summary>
public class DxfPolylineWidthTests
{
    private static DxfDrawing Read(string entities, string blocks = "") =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(blocks + "0\nSECTION\n2\nENTITIES\n" + entities + "0\nENDSEC\n0\nEOF\n")
            )
        );

    /// <summary>LWPOLYLINE; köşeler "x,y" ya da "x,y,ek gruplar" (ör. "0,0,40\n1\n41\n2\n").</summary>
    private static string LwPolyline(string header, params string[] vertices) =>
        $"0\nLWPOLYLINE\n5\nA1\n8\nSIVA\n90\n{vertices.Length}\n{header}"
        + string.Concat(
            vertices.Select(k =>
            {
                var parts = k.Split(',', 3);
                return $"10\n{parts[0]}\n20\n{parts[1]}\n" + (parts.Length > 2 ? parts[2] : "");
            })
        );

    [Fact]
    public void Constant_width_is_one_value()
    {
        var v = Read(LwPolyline("70\n0\n43\n0.5\n", "0,0", "10,0", "10,5")).Entities[0];
        Assert.Equal([0.5], v.Widths);
        Assert.Null(Read(LwPolyline("70\n0\n", "0,0", "10,0")).Entities[0].Widths); // genişliksiz: ince çizgi
    }

    [Fact]
    public void Vertex_widths_give_start_and_end_per_edge()
    {
        // Ok: gövde ince, uç 4 genişlikten sıfıra sivrilir. Son köşenin genişliği kullanılmaz.
        var arrow = Read(
            LwPolyline("70\n0\n", "0,0,40\n0\n41\n0\n", "10,0,40\n4\n41\n0\n", "14,0,40\n9\n41\n9\n")
        ).Entities[0];
        Assert.Equal([0.0, 0.0, 4.0, 0.0], arrow.Widths);

        // Bütün kenarlar aynı genişlikteyse sabit genişlik; köşe genişlikleri varken sabit genişlik (43) kullanılmaz.
        var even = Read(LwPolyline("70\n0\n43\n1\n", "0,0,40\n2\n41\n2\n", "10,0,40\n2\n41\n2\n", "10,5")).Entities[0];
        Assert.Equal([2.0], even.Widths);
    }

    [Fact]
    public void Closed_polyline_includes_the_closing_edge()
    {
        var v = Read(
            LwPolyline("70\n1\n", "0,0,40\n1\n41\n1\n", "10,0,40\n1\n41\n3\n", "10,5,40\n3\n41\n3\n")
        ).Entities[0];
        Assert.Equal(3, v.Points.Count);
        Assert.Equal([1.0, 1.0, 1.0, 3.0, 3.0, 3.0], v.Widths);
    }

    [Fact]
    public void Width_tapers_evenly_along_an_arc()
    {
        // Yarım daire (bulge 1) boyunca 0'dan 2'ye: her parça kendi payını alır, parçalar birbirine eklenir.
        var v = Read(LwPolyline("70\n0\n", "0,0,40\n0\n41\n2\n42\n1\n", "10,0")).Entities[0];
        var w = v.Widths!;
        Assert.True(v.Points.Count > 3);
        Assert.Equal(2 * (v.Points.Count - 1), w.Count);
        Assert.Equal((0.0, 2.0), (w[0], w[^1]));
        for (var e = 1; e < w.Count / 2; e++)
        {
            Assert.Equal(w[2 * e - 1], w[2 * e], 9);
        }

        Assert.Equal(2.0 / (v.Points.Count - 1), w[1], 9);
    }

    private static string Polyline(string header, params string[] vertices) =>
        $"0\nPOLYLINE\n5\nA1\n8\nSIVA\n66\n1\n10\n0\n20\n0\n{header}"
        + string.Concat(
            vertices.Select(k =>
            {
                var parts = k.Split(',', 3);
                return $"0\nVERTEX\n8\nSIVA\n10\n{parts[0]}\n20\n{parts[1]}\n" + (parts.Length > 2 ? parts[2] : "");
            })
        )
        + "0\nSEQEND\n";

    [Fact]
    public void Old_polyline_uses_its_default_widths_and_3d_polylines_have_none()
    {
        var v = Read(Polyline("70\n0\n40\n1.5\n41\n1.5\n", "0,0", "10,0,40\n3\n41\n0\n", "20,0")).Entities[0];
        Assert.Equal([1.5, 1.5, 3.0, 0.0], v.Widths);
        Assert.Null(Read(Polyline("70\n8\n40\n1.5\n41\n1.5\n", "0,0", "10,0")).Entities[0].Widths);
    }

    [Fact]
    public void Block_scale_scales_the_width()
    {
        var block =
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nKAPI\n70\n0\n10\n0\n20\n0\n"
            + LwPolyline("70\n0\n43\n0.5\n", "0,0", "10,0")
            + "0\nENDBLK\n8\n0\n0\nENDSEC\n";
        var v = Read("0\nINSERT\n5\nC1\n8\n0\n2\nKAPI\n10\n0\n20\n0\n41\n3\n42\n3\n", block).Entities[0];
        Assert.Equal([1.5], v.Widths);
    }

    [Fact]
    public void Widths_survive_the_cache_and_changing_one_is_a_change()
    {
        var c = Read(LwPolyline("70\n0\n", "0,0,40\n0\n41\n4\n", "10,0"));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        Assert.Equal([0.0, 4.0], DxfBinary.Read(entry)!.Entities[0].Widths);

        Assert.Empty(DxfCompare.Compare(c, Read(LwPolyline("70\n0\n", "0,0,40\n0\n41\n4\n", "10,0"))).Changes);
        var wider = Assert.Single(
            DxfCompare.Compare(c, Read(LwPolyline("70\n0\n", "0,0,40\n0\n41\n6\n", "10,0"))).Changes
        );
        Assert.Equal((DxfChangeKind.Changed, "LWPOLYLINE", true), (wider.Kind, wider.Type, wider.HasGeometry));
    }
}
