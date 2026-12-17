using System.Globalization;
using System.Text;
using DxfViewer.Api.Dxf;
using DxfViewer.Api.Models;
using DxfViewer.Api.Services;

namespace DxfViewer.Tests;

public class DxfTests
{
    [Fact]
    public void Sample_dxf_is_parsed_and_area_is_computed()
    {
        var bytes = SampleFiles.Dxf(new DxfSampleOptions { BuildingWidth = 18, BuildingDepth = 20 });
        var c = DxfParser.Parse(new MemoryStream(bytes));

        Assert.Equal("AC1009", c.Version);
        Assert.Equal(6, c.Unit);
        Assert.Contains("CEKME", c.AllLayerNames());
        var building = Assert.Single(c.Entities, v => v.Layer == "YAPI");
        Assert.True(building.IsClosed);
        Assert.Equal(360, building.Area!.Value, 6);
        Assert.Equal(1200, c.Entities.Single(v => v.Layer == "PARSEL").Area!.Value, 6);
    }

    [Fact]
    public void Lwpolyline_and_circle_are_read()
    {
        const string DxfText =
            "0\nSECTION\n2\nENTITIES\n"
            + "0\nLWPOLYLINE\n8\nYAPI\n90\n4\n70\n1\n10\n0\n20\n0\n10\n10\n20\n0\n10\n10\n20\n5\n10\n0\n20\n5\n"
            + "0\nCIRCLE\n8\nAGAC\n10\n3\n20\n4\n40\n2\n"
            + "0\nINSERT\n8\n0\n2\nBLOK\n"
            + "0\nENDSEC\n0\nEOF\n";
        var c = DxfParser.Parse(new MemoryStream(Encoding.ASCII.GetBytes(DxfText)));
        Assert.Equal(50, c.Entities[0].Area!.Value, 6);
        Assert.Equal(Math.PI * 4, c.Entities[1].Area!.Value, 6);
        Assert.Equal(1, c.UnsupportedEntityCount);
    }

    [Fact]
    public void Invalid_dxf_gives_clear_error()
    {
        var e = Assert.Throws<DxfException>(() =>
            DxfParser.Parse(new MemoryStream("bu bir dxf degil\nx\n"u8.ToArray()))
        );
        Assert.Contains("ASCII DXF", e.Message);
    }

    [Fact]
    public void Unclosed_section_throws()
    {
        var e = Assert.Throws<DxfException>(() =>
            DxfParser.Parse(new MemoryStream("0\nSECTION\n2\nENTITIES\n0\nLINE\n8\nA\n"u8.ToArray()))
        );
        Assert.Contains("ENTITIES bölümü kapatılmamış", e.Message);
    }

    private static DxfDrawing Read(string dxf) => DxfParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(dxf)));

    private static void AssertNear(double expected, double actual, double tol = 1e-9) =>
        Assert.InRange(actual, expected - tol, expected + tol);

    private static void AssertPoint(DxfEntity v, int i, double x, double y)
    {
        AssertNear(x, v.Points[i].X);
        AssertNear(y, v.Points[i].Y);
    }

    /// <summary>Tarama halkalarının alanları (her halka ayrı).</summary>
    private static double[] RingAreas(DxfEntity v)
    {
        var start = v.Rings ?? [0];
        return start
            .Select(
                (b, i) =>
                    DxfGeometry.PolygonArea(
                        v.Points.Skip(b).Take((i + 1 < start.Count ? start[i + 1] : v.Points.Count) - b).ToList()
                    )
            )
            .ToArray();
    }

    private const string DoorBlocks =
        "0\nSECTION\n2\nBLOCKS\n"
        +
        // KAPI: taban (1,0); 0 katmanında BYBLOCK renkli kanat ve yay, sabit katmanda kasa.
        "0\nBLOCK\n8\n0\n2\nKAPI\n70\n0\n10\n1\n20\n0\n"
        + "0\nLINE\n8\n0\n62\n0\n10\n1\n20\n0\n11\n2\n21\n0\n"
        + "0\nARC\n8\n0\n10\n1\n20\n0\n40\n1\n50\n0\n51\n90\n"
        + "0\nLINE\n8\nSABIT\n62\n3\n10\n1\n20\n0\n11\n1\n21\n1\n"
        + "0\nENDBLK\n"
        +
        // IKI: iç içe iki KAPI; biri 0 katmanında (dıştakinin katmanını alır), biri OZEL katmanında ve dönük.
        "0\nBLOCK\n8\n0\n2\nIKI\n70\n0\n10\n0\n20\n0\n"
        + "0\nINSERT\n8\n0\n2\nKAPI\n10\n10\n20\n0\n"
        + "0\nINSERT\n8\nOZEL\n2\nKAPI\n10\n20\n20\n0\n50\n90\n"
        + "0\nENDBLK\n"
        + "0\nBLOCK\n8\n0\n2\n*D1\n70\n1\n10\n0\n20\n0\n0\nLINE\n8\n0\n10\n5\n20\n5\n11\n9\n21\n5\n0\nENDBLK\n"
        + "0\nBLOCK\n8\n0\n2\nANTET\n70\n2\n10\n0\n20\n0\n0\nATTDEF\n8\n0\n10\n0\n20\n0\n40\n1\n1\n\n2\nAD\n0\nENDBLK\n"
        + "0\nENDSEC\n";

    [Fact]
    public void Block_references_expand_with_transform_layer_and_color()
    {
        var c = Read(
            DoorBlocks
                + "0\nSECTION\n2\nENTITIES\n"
                + "0\nINSERT\n8\nKAPILAR\n62\n5\n2\nKAPI\n10\n100\n20\n50\n41\n2\n42\n2\n50\n90\n"
                + // dönük, 2 kat
                "0\nINSERT\n8\nA\n2\nKAPI\n10\n0\n20\n0\n41\n-1\n"
                + // aynalı
                "0\nINSERT\n8\nB\n2\nIKI\n10\n0\n20\n100\n70\n2\n44\n50\n"
                + // 2 sütunlu dizi
                "0\nINSERT\n8\nPAFTA\n66\n1\n2\nANTET\n10\n0\n20\n0\n"
                + "0\nATTRIB\n8\nPAFTA\n10\n3\n20\n4\n40\n1.5\n1\nZEMIN KAT\n2\nAD\n70\n0\n"
                + "0\nATTRIB\n8\nPAFTA\n10\n3\n20\n4\n40\n1\n1\ngizli\n2\nGIZLI\n70\n1\n0\nSEQEND\n"
                + "0\nDIMENSION\n8\nOLCU\n2\n*D1\n"
                + "0\nINSERT\n8\n0\n2\nYOK\n10\n0\n20\n0\n"
                + "0\nENDSEC\n0\nEOF\n"
        );

        // Dönük ve ölçekli referans: yerel (1,0)-(2,0) → tabana göre (0,0)-(1,0) → ×2 → 90° → +(100,50).
        var leaf = c.Entities[0];
        Assert.Equal(("LINE", "KAPILAR", 5), (leaf.Type, leaf.Layer, leaf.Color));
        AssertPoint(leaf, 0, 100, 50);
        AssertPoint(leaf, 1, 100, 52);
        var arc = c.Entities[1];
        Assert.Equal(("KAPILAR", (int?)null), (arc.Layer, arc.Color));
        AssertNear(2, arc.Radius!.Value);
        AssertNear(90, arc.StartAngle!.Value);
        AssertNear(180, arc.EndAngle!.Value);
        var frame = c.Entities[2];
        Assert.Equal(("SABIT", 3), (frame.Layer, frame.Color));
        AssertPoint(frame, 1, 98, 50);

        // Aynalı referansta yay ters döner: 0–90° → 90–180°.
        var mirroredArc = c.Entities[4];
        AssertPoint(mirroredArc, 0, 0, 0);
        AssertNear(90, mirroredArc.StartAngle!.Value);
        AssertNear(180, mirroredArc.EndAngle!.Value);

        // İç içe dizi: 2 hücre × 2 KAPI × 3 varlık; 0 katmanındakiler dıştaki referansın (B) katmanını alır.
        var arrayEntities = c.Entities.Skip(6).Take(12).ToList();
        Assert.Equal(4, arrayEntities.Count(v => v.Layer == "B"));
        Assert.Equal(4, arrayEntities.Count(v => v.Layer == "OZEL"));
        Assert.Equal(4, arrayEntities.Count(v => v.Layer == "SABIT"));
        AssertPoint(arrayEntities[0], 0, 10, 100);
        AssertPoint(arrayEntities[6], 0, 60, 100);

        var text = Assert.Single(c.Entities, v => v.Type == "TEXT");
        Assert.Equal(("ZEMIN KAT", "PAFTA"), (text.Text, text.Layer));
        var dimension = Assert.Single(c.Entities, v => v.Layer == "OLCU");
        AssertPoint(dimension, 0, 5, 5);

        Assert.Equal(1, c.UnsupportedEntityCount); // tanımsız YOK bloğu
        Assert.Equal(1 + 1 + 2 + 4 + 1 + 1, c.BlockReferenceCount);
    }

    private static string TurkishDxf(string codePage) =>
        "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n9\n$DWGCODEPAGE\n3\n"
        + codePage
        + "\n0\nENDSEC\n"
        + "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nLAYER\n0\nLAYER\n2\nDUVAR_ÇİZGİ\n70\n0\n62\n7\n0\nENDTAB\n0\nENDSEC\n"
        + "0\nSECTION\n2\nENTITIES\n0\nTEXT\n8\nDUVAR_ÇİZGİ\n10\n0\n20\n0\n40\n1\n1\nŞİŞLİ ğüşıöç\n0\nENDSEC\n0\nEOF\n";

    [Fact]
    public void Legacy_files_are_decoded_with_code_page()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        // AutoCAD 2007 öncesi Türkçe Windows: metinler 1254 kod sayfasıyla yazılır.
        var ansi = DxfParser.Parse(new MemoryStream(Encoding.GetEncoding(1254).GetBytes(TurkishDxf("ANSI_1254"))));
        Assert.Equal("DUVAR_ÇİZGİ", Assert.Single(ansi.Layers).Name);
        Assert.Equal(("ŞİŞLİ ğüşıöç", "DUVAR_ÇİZGİ"), (ansi.Entities[0].Text, ansi.Entities[0].Layer));
        Assert.Single(ansi.AllLayerNames());

        // Eski biçimde UTF-8 yazan programlar (bildirilen kod sayfası ne olursa olsun) ve BOM'lu dosya.
        var utf8 = DxfParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(TurkishDxf("ANSI_1252"))));
        Assert.Equal("ŞİŞLİ ğüşıöç", utf8.Entities[0].Text);
        var bom = DxfParser.Parse(
            new MemoryStream([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(TurkishDxf("ANSI_1254"))])
        );
        Assert.Equal("DUVAR_ÇİZGİ", bom.Entities[0].Layer);

        // Kod sayfası bildirilmemişse Türkçe Windows varsayılır.
        var withoutCodePage = DxfParser.Parse(
            new MemoryStream(
                Encoding
                    .GetEncoding(1254)
                    .GetBytes("0\nSECTION\n2\nENTITIES\n0\nTEXT\n8\nA\n10\n0\n20\n0\n40\n1\n1\nİŞ\n0\nENDSEC\n0\nEOF\n")
            )
        );
        Assert.Equal("İŞ", withoutCodePage.Entities[0].Text);
    }

    [Fact]
    public void Unicode_escapes_and_text_codes_are_converted()
    {
        var c = Read(
            "0\nSECTION\n2\nENTITIES\n"
                + "0\nTEXT\n8\nKAT_\\U+015ePLANI\n10\n0\n20\n0\n40\n1\n1\nKAT \\U+0130\\U+015e %%c12 %%d45 %%p0,05 %%uALT%%u 100%%%\n"
                + "0\nMTEXT\n8\nA\n10\n0\n20\n0\n40\n1\n1\n{\\fArial|b1;SALON\\P}\\U+00C7ATI\n"
                + "0\nENDSEC\n0\nEOF\n"
        );
        Assert.Equal("KAT_ŞPLANI", c.Entities[0].Layer);
        Assert.Equal("KAT İŞ Ø12 °45 ±0,05 ALT 100%", c.Entities[0].Text);
        Assert.Equal("SALON\nÇATI", c.Entities[1].Text); // paragraf sonu (\P) satır sonudur
    }

    [Fact]
    public void Self_referencing_block_throws()
    {
        var e = Assert.Throws<DxfException>(() =>
            Read(
                "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n2\nA\n10\n0\n20\n0\n0\nINSERT\n8\n0\n2\nA\n10\n1\n20\n0\n0\nENDBLK\n0\nENDSEC\n"
                    + "0\nSECTION\n2\nENTITIES\n0\nINSERT\n8\n0\n2\nA\n10\n0\n20\n0\n0\nENDSEC\n0\nEOF\n"
            )
        );
        Assert.Contains("kendini içeriyor", e.Message);
    }

    [Fact]
    public void Hatch_rings_arcs_and_islands_are_read()
    {
        var c = Read(
            "0\nSECTION\n2\nENTITIES\n"
                +
                // Tam dolu: dış halka çoklu çizgi (10×10), ada kenar yolu (2×2 kare, 4 çizgi kenar).
                "0\nHATCH\n8\nT\n10\n0\n20\n0\n30\n0\n2\nSOLID\n70\n1\n71\n0\n91\n2\n"
                + "92\n3\n72\n0\n73\n1\n93\n4\n10\n0\n20\n0\n10\n10\n20\n0\n10\n10\n20\n10\n10\n0\n20\n10\n97\n0\n"
                + "92\n16\n93\n4\n72\n1\n10\n2\n20\n2\n11\n4\n21\n2\n72\n1\n10\n4\n20\n2\n11\n4\n21\n4\n"
                + "72\n1\n10\n4\n20\n4\n11\n2\n21\n4\n72\n1\n10\n2\n20\n4\n11\n2\n21\n2\n97\n0\n"
                + "75\n0\n76\n1\n98\n0\n"
                +
                // Desenli: bulge = 1 olan iki köşe → yarıçapı 1 olan çember.
                "0\nHATCH\n8\nT\n2\nANSI31\n70\n0\n91\n1\n92\n2\n72\n1\n73\n1\n93\n2\n10\n0\n20\n0\n42\n1\n10\n2\n20\n0\n42\n1\n97\n0\n"
                + "75\n0\n76\n1\n52\n0\n41\n1\n77\n0\n78\n1\n53\n45\n43\n0\n44\n0\n45\n0\n46\n1\n79\n0\n98\n0\n"
                +
                // Saat yönünde yay kenarı (73 = 0, açılar ters işaretli): üst yarım daire.
                "0\nHATCH\n8\nT\n2\nSOLID\n70\n1\n91\n1\n92\n0\n93\n2\n"
                + "72\n2\n10\n0\n20\n0\n40\n1\n50\n180\n51\n360\n73\n0\n72\n1\n10\n1\n20\n0\n11\n-1\n21\n0\n97\n0\n75\n0\n76\n1\n98\n0\n"
                + "0\nENDSEC\n0\nEOF\n"
        );

        Assert.Equal(3, c.Entities.Count);
        var solid = c.Entities[0];
        Assert.Equal(("HATCH", "SOLID"), (solid.Type, solid.Pattern));
        Assert.Equal(2, solid.Rings!.Count);
        Assert.Equal(new double[] { 100, 4 }, RingAreas(solid));
        Assert.Null(solid.Area); // tarama alanı yapı alanına (K-DXF-004) karışmaz

        var circle = c.Entities[1];
        Assert.Equal("ANSI31", circle.Pattern);
        AssertNear(Math.PI, RingAreas(circle)[0], 0.01);

        var half = c.Entities[2];
        AssertNear(Math.PI / 2, RingAreas(half)[0], 0.01);
        Assert.All(half.Points, n => Assert.True(n.Y >= -1e-9));
    }

    [Fact]
    public void Bulge_ellipse_solid_and_reversed_extrusion_are_read()
    {
        var c = Read(
            "0\nSECTION\n2\nENTITIES\n"
                + "0\nLWPOLYLINE\n8\nYAPI\n90\n2\n70\n1\n10\n0\n20\n0\n42\n1\n10\n2\n20\n0\n42\n1\n"
                + "0\nELLIPSE\n8\nE\n10\n0\n20\n0\n11\n2\n21\n0\n40\n0.5\n41\n0\n42\n6.283185307179586\n"
                + "0\nSOLID\n8\nS\n10\n0\n20\n0\n11\n1\n21\n0\n12\n0\n22\n1\n13\n1\n23\n1\n"
                + "0\nARC\n8\nA\n10\n1\n20\n0\n40\n1\n50\n0\n51\n90\n210\n0\n220\n0\n230\n-1\n"
                + "0\nTEXT\n8\nM\n10\n0\n20\n0\n40\n1\n50\n30\n1\nDONUK\n"
                + "0\nENDSEC\n0\nEOF\n"
        );

        AssertNear(Math.PI, c.Entities[0].Area!.Value, 0.01);
        var ellipse = c.Entities[1];
        Assert.True(ellipse.IsClosed);
        AssertNear(2 * Math.PI, ellipse.Area!.Value, 0.02); // π·a·b = π·2·1
        var solid = c.Entities[2];
        AssertPoint(solid, 2, 1, 1); // köşe sırası 1-2-4-3
        AssertPoint(solid, 3, 0, 1);
        // Uzama yönü -Z: merkez X'te aynalanır, yay 90–180°'ye döner.
        var arc = c.Entities[3];
        AssertPoint(arc, 0, -1, 0);
        AssertNear(90, arc.StartAngle!.Value);
        AssertNear(180, arc.EndAngle!.Value);
        AssertNear(30, c.Entities[4].Angle!.Value);
    }

    private static string Square(string layer, double x, double y, double a) =>
        $"0\nLWPOLYLINE\n8\n{layer}\n70\n1\n10\n{x}\n20\n{y}\n10\n{x + a}\n20\n{y}\n10\n{x + a}\n20\n{y + a}\n10\n{x}\n20\n{y + a}\n";

    private static string TextEntity(string layer, double x, double y, double h, string text) =>
        $"0\nTEXT\n8\n{layer}\n10\n{x}\n20\n{y}\n40\n{h}\n1\n{text}\n";

    [Fact]
    public void Sheets_are_found_from_frame_and_title()
    {
        // İki kat paftası; her birinde iç çerçeve ve antet (elenmeli), büyük başlık ve küçük ölçek yazısı.
        var dxf =
            "0\nSECTION\n2\nENTITIES\n"
            + Square("PAFTA", 0, 0, 100)
            + Square("PAFTA", 1, 1, 98)
            + Square("PAFTA", 70, 1, 20)
            + TextEntity("PAFTA", 5, 3, 0.6, "OLCEK 1/50")
            + TextEntity("PAFTA", 5, 5, 1.5, "ZEMIN KAT PLANI")
            + Square("PAFTA", 120, 0, 100)
            + TextEntity("PAFTA", 125, 5, 1.5, "1. KAT PLANI")
            + Square("DUVAR", 10, 10, 5)
            + "0\nENDSEC\n0\nEOF\n";
        var g = new DxfView(DxfParser.Parse(new MemoryStream(Encoding.ASCII.GetBytes(dxf))));

        Assert.Equal(["ZEMIN KAT PLANI", "1. KAT PLANI"], g.Regions.Select(b => b.Name));
        Assert.Equal(120, g.Regions[1].MinX);
        Assert.Equal(7, g.LayerEntityCounts["pafta"]);
    }

    [Fact]
    public void View_query_respects_area_and_scale()
    {
        var sb = new StringBuilder("0\nSECTION\n2\nENTITIES\n");
        sb.Append(Square("A", 0, 0, 50)); // büyük
        for (var i = 0; i < 100; i++)
        {
            sb.Append(Square("B", i * 0.5, 1, 0.01)); // 1 cm'lik küçük kareler
        }

        sb.Append(Square("C", 500, 500, 10)); // alan dışı
        sb.Append("0\nENDSEC\n0\nEOF\n");
        var g = new DxfView(DxfParser.Parse(new MemoryStream(Encoding.ASCII.GetBytes(sb.ToString()))));

        var near = g.Query(-1, -1, 60, 60, pixel: 0.001, max: 1000);
        Assert.Equal(101, near.Entities.Count);
        Assert.False(near.Simplified);

        // Uzaktan bakınca 1 cm'lik kareler yarım pikselden küçük kalır.
        var far = g.Query(-1, -1, 60, 60, pixel: 0.1, max: 1000);
        Assert.Equal("A", Assert.Single(far.Entities).Layer);
        Assert.Equal(101, far.Total);
        Assert.True(far.Simplified);

        // Sayı sınırında en büyük varlık korunur.
        var limited = g.Query(-1, -1, 60, 60, pixel: 0.001, max: 10);
        Assert.Equal(10, limited.Entities.Count);
        Assert.Contains(limited.Entities, v => v.Layer == "A");
    }

    [Fact]
    public void Bounds_of_large_radius_arc_cover_only_the_drawn_part()
    {
        // Gerçek projedeki gibi: merkezi çizimin çok üstünde, 88,5 m yarıçaplı, 0,002°'lik (≈3 mm) neredeyse düz yay
        // (çemberin alt ucu, y = 5) ve 10 × 10'luk bir kare.
        var dxf =
            "0\nSECTION\n2\nENTITIES\n"
            + Square("DUVAR", 0, 0, 10)
            + "0\nARC\n8\nKORKULUK\n10\n5\n20\n88544\n40\n88539\n50\n269.999\n51\n270.001\n"
            + "0\nENDSEC\n0\nEOF\n";
        var g = new DxfView(Read(dxf));
        var (min, max) = g.Bounds!.Value;
        AssertNear(0, min.X, 1e-6);
        AssertNear(0, min.Y, 1e-6);
        AssertNear(10, max.X, 1e-6);
        AssertNear(10, max.Y, 1e-6); // merkez ± yarıçap olsaydı 177 083'e çıkardı
        // Görünür alan sorgusu da yayı yalnızca çizildiği yerde bulur.
        Assert.Empty(g.Query(-100, 1000, 100, 2000, pixel: 0.01, max: 100).Entities);
    }

    [Theory]
    [InlineData(0, 90, 0, 0, 1, 1)] // ilk çeyrek
    [InlineData(45, 135, -0.7071, 0.7071, 0.7071, 1)] // 90°'yi geçer: tepe noktası dahil
    [InlineData(350, 10, 0.9848, -0.1736, 1, 0.1736)] // 0°'yi (360°) geçer
    [InlineData(0, 0, -1, -1, 1, 1)] // aynı açılar tam çemberdir
    public void Circular_extent_includes_crossed_axes(
        double a1,
        double a2,
        double minX,
        double minY,
        double maxX,
        double maxY
    )
    {
        var (min, max) = DxfGeometry.CircularExtent(new Point(0, 0), 1, a1, a2);
        AssertNear(minX, min.X, 1e-4);
        AssertNear(minY, min.Y, 1e-4);
        AssertNear(maxX, max.X, 1e-4);
        AssertNear(maxY, max.Y, 1e-4);
    }

    [Fact]
    public void Spline_is_read_from_control_points_and_fit_points()
    {
        // Derece 2, üç kontrol noktalı (0,0)-(5,10)-(10,0) eğri: tepe noktası (5, 5); ikincisi yalnızca uydurma noktalı.
        var dxf =
            "0\nSECTION\n2\nENTITIES\n"
            + "0\nSPLINE\n8\nAGAC\n70\n8\n71\n2\n72\n6\n73\n3\n74\n0\n40\n0\n40\n0\n40\n0\n40\n1\n40\n1\n40\n1\n"
            + "10\n0\n20\n0\n30\n0\n10\n5\n20\n10\n30\n0\n10\n10\n20\n0\n30\n0\n"
            + "0\nSPLINE\n8\nAGAC\n70\n0\n71\n3\n72\n0\n73\n0\n74\n3\n11\n0\n21\n0\n31\n0\n11\n1\n21\n1\n31\n0\n11\n2\n21\n0\n31\n0\n"
            + "0\nENDSEC\n0\nEOF\n";
        var c = Read(dxf);
        Assert.Equal(0, c.UnsupportedEntityCount);
        Assert.Equal(2, c.Entities.Count);
        var curve = c.Entities[0];
        Assert.Equal("SPLINE", curve.Type);
        AssertPoint(curve, 0, 0, 0);
        AssertPoint(curve, curve.Points.Count - 1, 10, 0);
        AssertNear(5, curve.Points.Max(n => n.Y), 1e-6);
        Assert.Equal([new Point(0, 0), new Point(1, 1), new Point(2, 0)], c.Entities[1].Points);
    }

    [Fact]
    public void Structure_check_catches_truncated_binary_and_non_dxf_files()
    {
        var valid = SampleFiles.Dxf(new DxfSampleOptions());
        Assert.Null(DxfParser.CheckStructure(new MemoryStream(valid)));
        // Sondaki boşluk ve Ctrl+Z kabul edilir.
        Assert.Null(DxfParser.CheckStructure(new MemoryStream([.. valid, .. "\r\n\x1a"u8])));
        Assert.Null(
            DxfParser.CheckStructure(
                new MemoryStream("999\nezdxf\n0\nSECTION\n2\nHEADER\n0\nENDSEC\n0\nEOF\n"u8.ToArray())
            )
        );

        var truncated = DxfParser.CheckStructure(new MemoryStream(valid[..(valid.Length / 2)]));
        Assert.Contains("yarıda kesilmiş", truncated);
        Assert.Contains(
            "İkili",
            DxfParser.CheckStructure(new MemoryStream("AutoCAD Binary DXF\r\n\x1a\0"u8.ToArray()))
        );
        Assert.Contains(
            "geçerli bir DXF değil",
            DxfParser.CheckStructure(new MemoryStream("bu bir dxf degil\nx\n0\nEOF\n"u8.ToArray()))
        );
    }
}

public class PdfTests
{
    [Fact]
    public void PdfA_marker_is_recognized()
    {
        var b = PdfInspector.Inspect(new MemoryStream(SampleFiles.Pdf("Test", "Pafta")));
        Assert.True(b.HasValidHeader);
        Assert.Equal(2, b.PdfAPart);
        Assert.Equal("B", b.PdfAConformance);
        Assert.False(b.IsEncrypted);
        Assert.True(b.HasEof);
        Assert.Equal(1, b.EstimatedPageCount);
    }

    [Fact]
    public void Non_PdfA_pdf_is_detected()
    {
        var b = PdfInspector.Inspect(new MemoryStream(SampleFiles.Pdf("Test", "Pafta", pdfA: false)));
        Assert.True(b.HasValidHeader);
        Assert.Null(b.PdfAPart);
    }

    [Fact]
    public void Sample_pdf_xref_offsets_are_correct()
    {
        // Üretilen PDF'in çapraz başvuru tablosu, nesnelerin gerçek bayt konumlarını göstermelidir.
        var bytes = SampleFiles.Pdf("Test", "Pafta");
        var text = Encoding.Latin1.GetString(bytes);
        var xref = int.Parse(
            text[(text.LastIndexOf("startxref", StringComparison.Ordinal) + 10)..].Split('\n')[0],
            CultureInfo.InvariantCulture
        );
        Assert.StartsWith("xref", text[xref..]);
        var rows = text[xref..].Split('\n').Skip(3).Take(6).ToList();
        for (var i = 0; i < rows.Count; i++)
        {
            Assert.StartsWith($"{i + 1} 0 obj", text[int.Parse(rows[i][..10], CultureInfo.InvariantCulture)..]);
        }
    }
}

public class MiscTests
{
    [Theory]
    [InlineData("MIM-01.pdf", "MIM-01")]
    [InlineData("MIM-01-R2.pdf", "MIM-01")]
    [InlineData("vaz-01-r10.dxf", "VAZ-01")]
    [InlineData("UYGULAMA_GK BLOK (B+Z+5)-Revize.dxf", "UYGULAMA_GK BLOK (B+Z+5)")]
    [InlineData("UYGULAMA_GK BLOK (B+Z+5).dxf", "UYGULAMA_GK BLOK (B+Z+5)")]
    [InlineData("Plan_rev2.dxf", "PLAN")]
    [InlineData("Plan Rev.3.dxf", "PLAN")]
    [InlineData("Plan (Revize).dxf", "PLAN")]
    [InlineData("Plan-REVİZE.dxf", "PLAN")]
    [InlineData("Plan-Revizyon 2.dxf", "PLAN")]
    [InlineData("A-R1-Revize.pdf", "A")]
    [InlineData("PLANREV.dxf", "PLANREV")]
    [InlineData("KAT-R.dxf", "KAT-R")]
    [InlineData("PLAN-REVIEW.dxf", "PLAN-REVIEW")]
    [InlineData("Revize.dxf", "REVIZE")]
    public void Sheet_key_drops_revision_suffix(string name, string key) =>
        Assert.Equal(key, FileService.SheetKey(name));

    [Theory]
    [InlineData("MIM-01.pdf", "MIM")]
    [InlineData("sta_02-R1.pdf", "STA")]
    [InlineData("VAZ 01.dxf", "VAZ")]
    [InlineData("ELK.dxf", "ELK")]
    [InlineData("UYGULAMA_GK BLOK (B+Z+5).dxf", "DIG")]
    [InlineData("MIMARI-01.pdf", "DIG")]
    public void Discipline_comes_from_file_name_prefix(string name, string code) =>
        Assert.Equal(code, Disciplines.FromFileName(name));
}
