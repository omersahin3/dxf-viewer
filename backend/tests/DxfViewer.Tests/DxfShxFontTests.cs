using System.Text;
using DxfViewer.Api.Dxf;
using DxfViewer.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace DxfViewer.Tests;

/// <summary>
/// SHX yazı tipleri: dosyalar testte şekil tanımlarından derlenir (Autodesk'in yazı tipleri depoda bulunamaz).
/// Şekil baytları AutoCAD'in "Shape Descriptions" belgesindeki kodlardır.
/// </summary>
public class DxfShxFontTests
{
    private static readonly Encoding Turkish = CodePages(1254);
    private static readonly Encoding Western = CodePages(1252);

    private static Encoding CodePages(int number)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(number);
    }

    private static byte[] Def(string name, params int[] bytes) =>
        [.. Encoding.ASCII.GetBytes(name), 0, .. bytes.Select(b => (byte)b)];

    /// <summary>"AutoCAD-86 shapes 1.0": 0 numaralı şekil yazı tipi bilgisidir (üst 8, alt 2).</summary>
    private static byte[] Shapes(params (int Number, int[] Bytes)[] shapes)
    {
        var all = shapes
            .Prepend((Number: 0, Bytes: new[] { 8, 2, 0, 0 }))
            .OrderBy(s => s.Number)
            .Select(s => (s.Number, Def: Def(s.Number == 0 ? "TEST" : "", s.Bytes)))
            .ToArray();
        var b = new List<byte>(Encoding.ASCII.GetBytes("AutoCAD-86 shapes 1.0\r\n\x1A"));
        void U16(int v)
        {
            b.Add((byte)v);
            b.Add((byte)(v >> 8));
        }
        U16(all.Min(s => s.Number));
        U16(all.Max(s => s.Number));
        U16(all.Length);
        foreach (var (number, def) in all)
        {
            U16(number);
            U16(def.Length);
        }
        foreach (var (_, def) in all)
        {
            b.AddRange(def);
        }

        return [.. b];
    }

    /// <summary>"AutoCAD-86 unifont 1.0": şekil sayısı, yazı tipi bilgisi (üst 8, alt 2), sonra şekiller.</summary>
    private static byte[] Unifont(params (int Number, int[] Bytes)[] shapes)
    {
        var b = new List<byte>(Encoding.ASCII.GetBytes("AutoCAD-86 unifont 1.0\r\n\x1A"));
        void U16(int v)
        {
            b.Add((byte)v);
            b.Add((byte)(v >> 8));
        }
        var count = shapes.Length + 1;
        b.AddRange(BitConverter.GetBytes(count));
        var info = Def("UNITEST", 8, 2, 0, 0, 0, 0);
        U16(info.Length);
        b.AddRange(info);
        foreach (var (number, bytes) in shapes)
        {
            var def = Def("", bytes);
            U16(number);
            U16(def.Length);
            b.AddRange(def);
        }
        return [.. b];
    }

    // L: kalem kalkık yukarı 8, kalem iner, aşağı 8, sağa 4, kalem kalkar, sağa 2.
    private static readonly int[] L = [2, 0x84, 1, 0x8C, 0x40, 2, 0x20, 0];

    // S yerine basit bir çizgi: sağa 6.
    private static readonly int[] S = [0x60, 0];

    private static ShxGlyph Glyph(int[] bytes, int number = 'A') =>
        ShxFont.Read(Shapes((number, bytes)))!.Glyph(number)!;

    private static (double X, double Y) Last(ShxGlyph g) => (g.Strokes[^1][^2], g.Strokes[^1][^1]);

    [Fact]
    public void Reads_the_font_info_and_vector_shapes()
    {
        var font = ShxFont.Read(Shapes(('L', L)))!;
        Assert.Equal(("TEST", 8.0, 2.0, false, 1), (font.Name, font.Above, font.Below, font.Unicode, font.ShapeCount));
        var g = font.Glyph(new Rune('L'), Turkish)!;
        Assert.Equal(6, g.Advance);
        Assert.Equal([0.0, 8, 0, 0, 4, 0], Assert.Single(g.Strokes));
    }

    [Fact]
    public void Scale_codes_offsets_and_saved_positions_move_the_pen()
    {
        // Ölçek: 2'ye böl, yukarı 8 (= 4), 3 ile çarp, sağa 2 (= 3).
        Assert.Equal([0.0, 0, 0, 4, 3, 4], Assert.Single(Glyph([3, 2, 0x84, 4, 3, 0x20, 0]).Strokes));
        // 8: (-3, 5); 9: (2, 0), (0, -2), (0, 0) ile biter.
        Assert.Equal(
            [0.0, 0, -3, 5, -1, 5, -1, 3],
            Assert.Single(Glyph([8, 0xFD, 5, 9, 2, 0, 0, 0xFE, 0, 0, 0]).Strokes)
        );
        // Konum saklanır, yukarı çizilir, saklanan konuma dönülür (yeni çizgi), sağa çizilir.
        var saved = Glyph([5, 0x84, 6, 0x40, 0]);
        Assert.Equal(
            [
                [0.0, 0, 0, 8],
                [0.0, 0, 4, 0],
            ],
            saved.Strokes
        );
        Assert.Equal(4, saved.Advance);
    }

    [Fact]
    public void Vertical_only_commands_are_skipped()
    {
        var g = Glyph([14, 8, 5, 5, 0x40, 14, 0x84, 0]);
        Assert.Equal([0.0, 0, 4, 0], Assert.Single(g.Strokes));
        Assert.Equal(4, g.Advance);
    }

    [Fact]
    public void Octant_arcs_turn_both_ways()
    {
        // (4, 0) noktasından, merkez (0, 0), 0. sekizliden 4 sekizli: saat yönünün tersine yarım daire (0, 4) üstünden.
        var ccw = Glyph([2, 0x40, 1, 10, 4, 0x04, 0]);
        Assert.Equal(-4, ccw.Advance, 3);
        Assert.Contains(Points(ccw), p => Math.Abs(p.X) < 1e-3 && Math.Abs(p.Y - 4) < 1e-3);
        var cw = Glyph([2, 0x40, 1, 10, 4, unchecked((byte)(sbyte)-0x04), 0]);
        Assert.Equal(-4, cw.Advance, 3);
        Assert.Contains(Points(cw), p => Math.Abs(p.X) < 1e-3 && Math.Abs(p.Y + 4) < 1e-3);
        // Sekizli sayısı 0: tam daire, başladığı yerde biter.
        var circle = Glyph([10, 2, 0x00, 0]);
        Assert.Equal((0.0, 0.0), Last(circle));
        Assert.Equal(-4, Points(circle).Min(p => p.X), 3);
    }

    [Fact]
    public void Fractional_arc_follows_the_documented_example()
    {
        // Belgedeki örnek: yarıçap 3, 55°'den 170°'ye: 11,(56,199,0,3,013).
        var g = Glyph([11, 56, 199, 0, 3, 0x13, 0]);
        double a0 = 45 + 56 * 45.0 / 256,
            a1 = 135 + 199 * 45.0 / 256;
        static double Rad(double d) => d * Math.PI / 180;
        var (cx, cy) = (-3 * Math.Cos(Rad(a0)), -3 * Math.Sin(Rad(a0)));
        var (x, y) = Last(g);
        Assert.Equal(cx + 3 * Math.Cos(Rad(a1)), x, 2);
        Assert.Equal(cy + 3 * Math.Sin(Rad(a1)), y, 2);
    }

    [Fact]
    public void Bulge_arcs_and_their_sequences()
    {
        // (8, 0)'a şişkinlik 127: yarım daire, saat yönünün tersine; kirişin sağında (aşağıda) (4, -4)'ten geçer.
        var half = Glyph([12, 8, 0, 127, 0]);
        Assert.Equal(8, half.Advance);
        Assert.Equal(-4, Points(half).Min(p => p.Y), 3);
        // Şişkinliği 0 olan düz çizgi, sonra eksi şişkinlikli yarım daire (yukarıda); (0, 0) ile biter.
        var sequence = Glyph([13, 4, 0, 0, 8, 0, 0x81, 0, 0, 0]);
        Assert.Equal(12, sequence.Advance);
        Assert.Equal(4, Points(sequence).Max(p => p.Y), 3);
    }

    [Fact]
    public void Old_fonts_find_letters_by_the_drawing_code_page()
    {
        // Ş Türkçe Windows'ta 0xDE: S ve altına bir çengel (alt şekil ve kısa çizgi).
        var font = ShxFont.Read(Shapes(('S', S), (0xDE, [7, 'S', 2, 0x8C, 1, 0x1C, 0])))!;
        var turkish = font.Glyph(new Rune('Ş'), Turkish)!;
        Assert.Equal(2, turkish.Strokes.Count);
        // Batı Avrupa kod sayfasında Ş yok: aksansız S çizilir.
        Assert.Single(font.Glyph(new Rune('Ş'), Western)!.Strokes);
        // Noktasız ı için i, o da yoksa soru işareti; o da yoksa harf yok.
        Assert.Null(font.Glyph(new Rune('ı'), Turkish));
        var withQuestion = ShxFont.Read(Shapes(('?', L)))!;
        Assert.Equal(6, withQuestion.Glyph(new Rune('ı'), Turkish)!.Advance);
    }

    [Fact]
    public void Special_symbols_use_the_autocad_shape_numbers()
    {
        var font = ShxFont.Read(Shapes((127, [0x10, 0]), (128, [0x20, 0]), (129, [0x30, 0]), (' ', [2, 0x50, 0])))!;
        Assert.Equal(1, font.Glyph(new Rune('°'), Turkish)!.Advance);
        Assert.Equal(2, font.Glyph(new Rune('±'), Turkish)!.Advance);
        Assert.Equal(3, font.Glyph(new Rune('Ø'), Turkish)!.Advance); // %%c
        Assert.Equal(5, font.Glyph(new Rune(' '), Turkish)!.Advance); // bölünmez boşluk: boşluk
    }

    [Fact]
    public void Unicode_fonts_use_code_points_and_two_byte_subshapes()
    {
        var font = ShxFont.Read(Unifont(('S', S), (0x015E, [7, 0, 'S', 2, 0x8C, 1, 0x1C, 0]), (0x2205, [0x70, 0])))!;
        Assert.Equal(("UNITEST", 8.0, true), (font.Name, font.Above, font.Unicode));
        Assert.Equal(2, font.Glyph(new Rune('Ş'), Western)!.Strokes.Count); // kod sayfasından bağımsız
        Assert.Equal(7, font.Glyph(new Rune('Ø'), Western)!.Advance); // çap U+2205
    }

    [Fact]
    public void Big_fonts_and_broken_files_are_not_read_and_shape_files_are_not_fonts()
    {
        Assert.Null(ShxFont.Read(Encoding.ASCII.GetBytes("AutoCAD-86 bigfont 1.0\r\n\x1A\0\0\0\0")));
        Assert.Null(ShxFont.Read(Encoding.ASCII.GetBytes("not a font")));
        Assert.Null(ShxFont.Read(Encoding.ASCII.GetBytes("AutoCAD-86 shapes 1.0\r\n\x1A\x01"))); // kısa
        // Yazı tipi bilgisi olmayan şekil dosyası (ltypeshp.shx gibi): okunur ama yazı tipi değildir.
        var shapeFile = Shapes(('L', L));
        shapeFile[30] = 1; // 0 numaralı şeklin numarası 1 olur
        Assert.Equal((false, 6.0), (ShxFont.Read(shapeFile)!.IsFont, ShxFont.Read(shapeFile)!.Glyph('L')!.Advance));
        // Yarım kalmış tanım: o ana dek çizilen kalır.
        Assert.Single(ShxFont.Read(Shapes(('A', [0x40, 8])))!.Glyph('A')!.Strokes);
    }

    [Fact]
    public void Drawing_lists_its_shx_fonts_and_characters()
    {
        const string DxfText =
            "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nSTYLE\n"
            + "0\nSTYLE\n5\n11\n2\nStandard\n70\n0\n40\n0\n41\n1.0\n50\n0\n3\narial.ttf\n"
            + "0\nSTYLE\n5\n12\n2\nNOT\n70\n0\n40\n0\n41\n1.0\n50\n0\n3\nROMANS.SHX\n"
            + "0\nENDTAB\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n"
            + "0\nTEXT\n5\nA1\n8\n0\n10\n0\n20\n0\n40\n2\n1\nKAT\n7\nNOT\n"
            + "0\nTEXT\n5\nA2\n8\n0\n10\n0\n20\n0\n40\n2\n1\nArial\n7\nStandard\n"
            + "0\nMTEXT\n5\nA3\n8\n0\n10\n0\n20\n0\n40\n2\n71\n1\n1\nab{\\Fsimplex;ÇŞ}\\Pc\n7\nStandard\n"
            + "0\nENDSEC\n0\nEOF\n";
        var drawing = DxfParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(DxfText)));
        var usage = ShxFont.Usage(drawing);
        Assert.Equal(["romans.shx", "simplex.shx"], usage.Keys.Order());
        Assert.Equal(" /AKT", string.Concat(usage["romans.shx"]));
        Assert.Equal(" /ÇŞ", string.Concat(usage["simplex.shx"]));
    }

    [Fact]
    public void Store_finds_fonts_case_insensitively_and_falls_back_to_the_alternate()
    {
        var folder = Directory.CreateTempSubdirectory("shx-").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "Simplex.SHX"), Shapes(('L', L)));
            File.WriteAllBytes(
                Path.Combine(folder, "bigfont.shx"),
                Encoding.ASCII.GetBytes("AutoCAD-86 bigfont 1.0\r\n\x1A\0\0")
            );
            var store = new ShxFontStore(NullLogger<ShxFontStore>.Instance, [Path.Combine(folder, "yok"), folder]);
            Assert.Equal("simplex.shx", store.Find("simplex.shx")!.Value.File);
            // İstenen yok ya da okunamıyor: yedek (simplex).
            Assert.Equal("simplex.shx", store.Find("romans.shx")!.Value.File);
            Assert.Equal("simplex.shx", store.Find("bigfont.shx")!.Value.File);
            // Çizimden gelen ad klasör yolu içeremez.
            Assert.Equal("simplex.shx", store.Find("../simplex.shx")!.Value.File);

            var custom = new ShxFontStore(NullLogger<ShxFontStore>.Instance, [folder], alternate: "yok");
            Assert.Equal("simplex.shx", custom.Find("romans.shx")!.Value.File); // ayardaki yedek de yoksa simplex
            Assert.Null(
                new ShxFontStore(NullLogger<ShxFontStore>.Instance, [Path.Combine(folder, "yok")]).Find("simplex.shx")
            );
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static IEnumerable<(double X, double Y)> Points(ShxGlyph g) =>
        g.Strokes.SelectMany(s => Enumerable.Range(0, s.Length / 2).Select(k => (s[2 * k], s[2 * k + 1])));
}
