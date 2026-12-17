using System.Text;
using DxfViewer.Api.Dxf;
using DxfViewer.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace DxfViewer.Tests;

/// <summary>Karmaşık çizgi tipleri: şekil ve yazı öğeleri, stillerin çözülmesi, önbellek, şekil dosyası ve yedek şekiller.</summary>
public class DxfComplexLinetypeTests
{
    /// <summary>
    /// Örnek dosyalardaki BATTING (ltypeshp.shx'in 134 numaralı BAT şekli, ikincisi 180° döndürülmüş) ve acad.lin'deki
    /// GAS_LINE ("GAS" yazısı). AutoCAD'in yazdığı sırayla: LTYPE tablosu STYLE tablosundan öncedir, şekil ve yazı
    /// stilleri tanıtıcıyla (340) bağlanır. Açı (50) derecedir.
    /// </summary>
    private static string Tables(
        string textStyle = "0\nSTYLE\n5\n31\n2\nStandard\n70\n0\n40\n0\n41\n0.8\n3\nromans.shx\n"
    ) =>
        "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nLTYPE\n"
        + "0\nLTYPE\n5\n21\n2\nBATTING\n70\n0\n3\nBatting SSSS\n72\n65\n73\n4\n40\n10.16254\n"
        + "49\n0.00254\n74\n0\n"
        + "49\n-2.54\n74\n4\n75\n134\n340\n30\n46\n2.54\n50\n0.0\n44\n-2.54\n45\n0.0\n"
        + "49\n-5.08\n74\n4\n75\n134\n340\n30\n46\n2.54\n50\n180.0\n44\n2.54\n45\n0.0\n"
        + "49\n-2.54\n74\n0\n"
        + "0\nLTYPE\n5\n22\n2\nGAS_LINE\n70\n0\n3\nGas line ----GAS----\n72\n65\n73\n3\n40\n0.95\n"
        + "49\n0.5\n74\n0\n49\n-0.2\n74\n3\n75\n0\n340\n31\n46\n0.1\n50\n0.0\n44\n-0.1\n45\n-0.05\n9\nGAS\n49\n-0.25\n74\n0\n"
        + "0\nENDTAB\n0\nTABLE\n2\nSTYLE\n"
        + "0\nSTYLE\n5\n30\n2\n\n70\n1\n40\n0\n41\n1\n3\nltypeshp.shx\n"
        + textStyle
        + "0\nENDTAB\n0\nENDSEC\n";

    private static DxfDrawing Read(string tables) =>
        DxfParser.Parse(
            new MemoryStream(Encoding.UTF8.GetBytes(tables + "0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n"))
        );

    [Fact]
    public void Shape_elements_find_their_shape_file_through_the_style()
    {
        var d = Read(Tables());
        Assert.Equal([0.00254, -2.54, -5.08, -2.54], d.Linetypes["batting"]);
        var shapes = d.LinetypeShapes["BATTING"];
        Assert.Equal(2, shapes.Length);
        Assert.Equal(new DxfLinetypeShape(1, -2.54, 0, 0, false, 2.54, 134, "ltypeshp.shx"), shapes[0]);
        Assert.Equal(new DxfLinetypeShape(2, 2.54, 0, 180, false, 2.54, 134, "ltypeshp.shx"), shapes[1]);
    }

    [Fact]
    public void Text_elements_take_the_style_font_width_and_height()
    {
        var gas = Assert.Single(Read(Tables()).LinetypeShapes["GAS_LINE"]);
        // 74 = 3: yazı, mutlak açı. Stilin yüksekliği 0: S yüksekliktir.
        Assert.Equal(
            new DxfLinetypeShape(
                1,
                -0.1,
                -0.05,
                0,
                true,
                0.1,
                Text: "GAS",
                Height: 0.1,
                WidthFactor: 0.8,
                Font: "romans.shx"
            ),
            gas
        );
        // Sabit yükseklikli stilde S çarpandır.
        var fixedHeight = Read(
            Tables("0\nSTYLE\n5\n31\n2\nSabit\n70\n0\n40\n2.5\n41\n1\n3\narial.ttf\n")
        ).LinetypeShapes["GAS_LINE"][0];
        Assert.Equal((0.25, "Arial"), (fixedHeight.Height, fixedHeight.Font));
    }

    [Fact]
    public void Shapes_on_a_continuous_pattern_are_kept()
    {
        // acad.lin'deki TRACKS: boşluksuz desen (A,.15,[TRACK1,ltypeshp.shx,s=.25],.15); düz çizgi üzerinde traversler.
        var tracks =
            "0\nLTYPE\n5\n23\n2\nTRACKS\n70\n0\n3\nTracks -|-|-|-\n72\n65\n73\n2\n40\n0.3\n"
            + "49\n0.15\n74\n4\n75\n130\n340\n30\n46\n0.25\n50\n0.0\n44\n0.0\n45\n0.0\n49\n0.15\n74\n0\n";
        var d = Read(Tables().Replace("0\nENDTAB\n0\nTABLE\n2\nSTYLE\n", tracks + "0\nENDTAB\n0\nTABLE\n2\nSTYLE\n"));
        Assert.Equal([0.15, 0.15], d.Linetypes["TRACKS"]);
        Assert.Equal(
            new DxfLinetypeShape(0, 0, 0, 0, false, 0.25, 130, "ltypeshp.shx"),
            Assert.Single(d.LinetypeShapes["TRACKS"])
        );
        // Şekilsiz boşluksuz desen düz çizgidir.
        var plain = Read(
            Tables()
                .Replace(
                    "0\nENDTAB\n0\nTABLE\n2\nSTYLE\n",
                    tracks.Replace("74\n4\n", "74\n0\n") + "0\nENDTAB\n0\nTABLE\n2\nSTYLE\n"
                )
        );
        Assert.False(plain.Linetypes.ContainsKey("TRACKS"));
    }

    [Fact]
    public void Elements_without_a_shape_file_or_text_leave_a_gap()
    {
        // Stil tanımsız (şekil dosyası bilinmiyor) ve yazısız yazı öğesi: desen kalır, şekil yok.
        var d = Read(Tables().Replace("340\n30\n", "340\nFF\n").Replace("9\nGAS\n", ""));
        Assert.True(d.Linetypes.ContainsKey("BATTING"));
        Assert.Empty(d.LinetypeShapes);
    }

    [Fact]
    public void Linetype_shapes_survive_the_cache_and_texts_need_their_shx_font()
    {
        var d = Read(Tables());
        using var entry = new MemoryStream();
        DxfBinary.Write(d, entry);
        entry.Position = 0;
        var loaded = DxfBinary.Read(entry)!;
        Assert.Equal(d.LinetypeShapes["BATTING"], loaded.LinetypeShapes["batting"]);
        Assert.Equal(d.LinetypeShapes["GAS_LINE"], loaded.LinetypeShapes["GAS_LINE"]);
        // Yazının SHX yazı tipindeki harfleri de istenir.
        Assert.Equal(" /AGS", string.Concat(ShxFont.Usage(loaded)["romans.shx"]));
    }

    [Fact]
    public void Standard_shapes_stand_in_for_a_missing_ltypeshp()
    {
        var store = new ShxFontStore(NullLogger<ShxFontStore>.Instance, []);
        // BAT: sola yukarı, üstten yarım daire, sola aşağı: (0, 0)'dan (2, 0)'a, 4 birim yükseklikte.
        var bat = store.Shape("ltypeshp.shx", 134)!;
        var points = Points(bat).ToArray();
        Assert.Equal(2, bat.Advance, 6);
        Assert.Equal((-1.0, 4.0), (points.Min(p => p.X), Math.Round(points.Max(p => p.Y), 6)));
        Assert.Equal((2.0, 0.0), points[^1]);
        Assert.Equal([0.0, 0, 1, 1, 2, 0], Assert.Single(store.Shape("ltypeshp.shx", 131)!.Strokes)); // ZIG
        var circle = Points(store.Shape("ltypeshp.shx", 133)!).ToArray(); // CIRC1
        Assert.Equal((0.0, 2.0), (Math.Round(circle.Min(p => p.X), 6), Math.Round(circle.Max(p => p.X), 6)));
        Assert.Equal(2, store.Shape("ltypeshp.shx", 132)!.Advance); // BOX
        Assert.Equal([0.0, -1, 0, 1], Assert.Single(store.Shape("LTYPESHP.SHX", 130)!.Strokes)); // TRACK1
        Assert.Null(store.Shape("ltypeshp.shx", 999));
        Assert.Null(store.Shape("baska.shx", 134));
    }

    [Fact]
    public void Shape_file_on_the_server_wins_and_is_not_used_as_a_font()
    {
        var folder = Directory.CreateTempSubdirectory("ltype-").FullName;
        try
        {
            // Yazı tipi bilgisi olmayan şekil dosyası: 134 yalnızca sağa 3 birimlik çizgi.
            var b = new List<byte>(Encoding.ASCII.GetBytes("AutoCAD-86 shapes 1.0\r\n\x1A"));
            byte[] def = [.. Encoding.ASCII.GetBytes("BAT"), 0, 0x30, 0];
            b.AddRange([134, 0, 134, 0, 1, 0, 134, 0, (byte)def.Length, 0, .. def]);
            File.WriteAllBytes(Path.Combine(folder, "ltypeshp.shx"), [.. b]);
            var store = new ShxFontStore(NullLogger<ShxFontStore>.Instance, [folder]);
            Assert.Equal([0.0, 0, 3, 0], Assert.Single(store.Shape("ltypeshp.shx", 134)!.Strokes));
            Assert.Equal([0.0, 0, 1, 1, 2, 0], Assert.Single(store.Shape("ltypeshp.shx", 131)!.Strokes)); // dosyada yok: standart
            Assert.False(ShxFont.Read(File.ReadAllBytes(Path.Combine(folder, "ltypeshp.shx")))!.IsFont);
            Assert.Null(store.Find("ltypeshp.shx"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static IEnumerable<(double X, double Y)> Points(ShxGlyph g) =>
        g.Strokes.SelectMany(s => Enumerable.Range(0, s.Length / 2).Select(k => (s[2 * k], s[2 * k + 1])));
}
