using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Yazının ortasındaki biçim kodları: bölüm biçimleri (<see cref="DxfEntity.Spans"/>).</summary>
public class DxfTextSpanTests
{
    private const string Styles =
        "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nSTYLE\n"
        + "0\nSTYLE\n5\n11\n2\nStandard\n70\n0\n40\n0\n41\n1.0\n50\n0\n3\narial.ttf\n1001\nACAD\n1000\nArial\n1071\n34\n"
        + "0\nENDTAB\n0\nENDSEC\n";

    private static DxfDrawing Read(string entities, string blocks = "") =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(Styles + blocks + "0\nSECTION\n2\nENTITIES\n" + entities + "0\nENDSEC\n0\nEOF\n")
            )
        );

    private static string MText(string text, string extra = "", string layer = "YAZI") =>
        $"0\nMTEXT\n5\nB1\n8\n{layer}\n10\n0\n20\n0\n40\n2\n71\n1\n{extra}1\n{text}\n7\nStandard\n";

    private static DxfEntity First(string text, string extra = "") => Read(MText(text, extra)).Entities[0];

    /// <summary>
    /// Gerçek dosyadaki oda bitiş listesi: başlık kalın, sarı, altı çizili ve 1,0475 kat; gövde o anki yüksekliğin
    /// 0,8751 katı (tek satırlık etiketlerde yazan 0,91667'ye eşit), katmanın renginde; açıklamalar kalın değil.
    /// </summary>
    [Fact]
    public void Room_finish_list_gets_its_title_label_and_body_formats()
    {
        var v = First(
            "{\\fTimes New Roman|b1|i0|c162|p18;\\H1.0475x;\\L\\C2;KAZAN DAİRESİ\\P\\pi-5.31667,l5.31667,qj;\\H0.8751x;\\l\\C256;"
                + "Döşeme^I:\\fTimes New Roman|b0|i0|c162|p18;Tesviye}"
        );
        Assert.Equal("KAZAN DAİRESİ\nDöşeme\t:Tesviye", v.Text);
        Assert.Equal((2.095, "Times New Roman", true), (Math.Round(v.Height!.Value, 9), v.Font, v.Bold)); // grup yazının tamamını kapsar
        var s = v.Spans!;
        Assert.Equal([0, 14, 22], s.Select(x => x.Start));
        Assert.Equal(
            (2.095, "Times New Roman", true, 2, true),
            (Math.Round(s[0].Height, 9), s[0].Font, s[0].Bold, s[0].Color, s[0].Underline)
        );
        Assert.Equal(
            (2 * 1.0475 * 0.8751, true, (int?)null, false),
            (s[1].Height, s[1].Bold, s[1].Color, s[1].Underline)
        );
        Assert.Equal(2 * 0.91667, s[1].Height, 4);
        Assert.Equal((s[1].Height, false), (s[2].Height, s[2].Bold));
    }

    [Theory]
    [InlineData("Islak hacim")]
    [InlineData("{\\fArial|b0|i0|c162|p34;\\W0.5;Islak\\Phacim}")] // kodlar yazının tamamını kapsar
    [InlineData("\\C256;Islak hacim")] // katmanın rengi: yazının kendi rengi
    [InlineData("Islak {\\H1x;hacim}")] // görünümü değiştirmeyen kod
    [InlineData("{\\H2x;Islak} ")] // yalnızca boşluğun boyu farklı
    [InlineData("\\A1;Islak hacim")] // dikey hiza tek başına görünmez
    public void Codes_that_change_nothing_make_no_spans(string text) => Assert.Null(First(text).Spans);

    [Fact]
    public void Color_code_equal_to_the_entity_color_is_no_change()
    {
        Assert.Null(First("\\C1;A", "62\n1\n").Spans);
        Assert.Equal([null, 256], First("A\\C256;B", "62\n1\n").Spans!.Select(s => s.Color)); // kendi rengi varken katmanın rengi
        Assert.Null(First("A\\C0;B\\C3;C", "62\n3\n").Spans); // 0: bloğun rengi, yani kendi rengi
    }

    [Fact]
    public void Relative_codes_follow_the_current_value_and_groups_restore_it()
    {
        var s = First("A\\H2x;B{\\H0.5x;\\W0.8x;\\C1;\\LC}D").Spans!;
        Assert.Equal([0, 1, 2, 3], s.Select(x => x.Start));
        Assert.Equal([2.0, 4.0, 2.0, 4.0], s.Select(x => x.Height));
        Assert.Equal([1.0, 1.0, 0.8, 1.0], s.Select(x => x.WidthFactor));
        Assert.Equal([false, false, true, false], s.Select(x => x.Underline));
        Assert.Equal([null, null, 1, null], s.Select(x => x.Color));
    }

    [Fact]
    public void Mid_text_font_code_changes_only_its_part()
    {
        var v = First("Not: {\\fTimes New Roman|b1|i1|c162|p18;önemli}");
        Assert.Equal(("Arial", false), (v.Font, v.Bold));
        Assert.Equal(
            [("Arial", false, false), ("Times New Roman", true, true)],
            v.Spans!.Select(s => (s.Font, s.Bold, s.Italic))
        );
        Assert.Equal(["Arial", "romans.shx"], First("A{\\Fromans.shx;B}").Spans!.Select(s => s.Font)); // SHX: dosya adı
    }

    [Fact]
    public void Line_codes_toggle_and_text_underline_codes_work_too()
    {
        var m = First("\\LALT\\l \\OÜST\\o \\KÇİZİK\\k");
        Assert.Equal("ALT ÜST ÇİZİK", m.Text);
        Assert.Equal(
            [
                (true, false, false),
                (false, false, false),
                (false, true, false),
                (false, false, false),
                (false, false, true),
            ],
            m.Spans!.Select(s => (s.Underline, s.Overline, s.Strike))
        );

        var t = Read("0\nTEXT\n5\nA1\n8\nYAZI\n10\n0\n20\n0\n40\n2\n1\n%%uALT%%u ÇİZGİ %%c50\n7\nStandard\n").Entities[
            0
        ];
        Assert.Equal("ALT ÇİZGİ Ø50", t.Text);
        Assert.Equal([(0, true), (3, false)], t.Spans!.Select(s => (s.Start, s.Underline)));
    }

    [Fact]
    public void Oblique_tracking_and_vertical_alignment_are_read()
    {
        var s = First("A\\Q15;\\T2;\\A1;B\\T10;C").Spans!;
        Assert.Equal(
            [(0.0, 1.0, 0), (15.0, 2.0, 1), (15.0, 4.0, 1)],
            s.Select(x => (x.Oblique, x.Tracking, x.VerticalAlign))
        ); // harf aralığı en çok 4
    }

    [Theory]
    [InlineData("1\\S1/2; inç", "11/2 inç", '/', 1, 1)]
    [InlineData("\\S3#4;", "3/4", '#', 0, 1)]
    [InlineData("50\\S+0.1^ -0.2;", "50+0.1\u00A0-0.2", '^', 2, 4)] // tolerans: "^ " şapkanın kendisidir
    [InlineData("m\\S2^;", "m2", '^', 1, 1)] // üst simge
    [InlineData("\\S1 1/2;", "1\u00A01/2", '/', 0, 3)] // kısımlardaki boşluk bölünmez
    public void Stacked_text_is_one_span(string text, string plain, char stack, int start, int split)
    {
        var v = First(text);
        Assert.Equal(plain, v.Text);
        var s = Assert.Single(v.Spans!, x => x.Stack is not null);
        Assert.Equal((stack, start, split), (s.Stack!.Value, s.Start, s.Split));
        Assert.All(v.Spans!.Where(x => x.Start > start), x => Assert.Null(x.Stack)); // yığından sonra yeni bölüm
    }

    [Fact]
    public void Escapes_and_unknown_backslashes_stay_as_text()
    {
        var v = First("50\\~cm \\{not\\} C:\\\\temp A\\B");
        Assert.Equal("50\u00A0cm {not} C:\\temp A\\B", v.Text);
        Assert.Null(v.Spans);
    }

    [Fact]
    public void Column_break_is_a_paragraph_break()
    {
        var v = Read(MText("\\pxqc;A\\NB")).Entities[0];
        Assert.Equal(("A\nB", "cc"), (v.Text, v.Alignment));
    }

    [Fact]
    public void Block_scale_scales_span_heights_and_width_factors()
    {
        var block =
            "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nETIKET\n70\n0\n10\n0\n20\n0\n"
            + MText("A{\\H2x;B}", layer: "0")
            + "0\nENDBLK\n8\n0\n0\nENDSEC\n";
        var v = Read("0\nINSERT\n5\nC1\n8\nPAFTA\n2\nETIKET\n10\n0\n20\n0\n41\n3\n42\n1.5\n", block).Entities[0];
        Assert.Equal([(3.0, 2.0), (6.0, 2.0)], v.Spans!.Select(s => (s.Height, s.WidthFactor)));
        Assert.Equal((3.0, 2.0), (v.Height!.Value, v.WidthFactor!.Value));
    }

    [Fact]
    public void Text_box_grows_with_its_largest_span()
    {
        // 2 yükseklikte "AB" 2,4 birim; ikinci harf 20 yükseklikte olunca kutu 20 boyunda harflerle hesaplanır.
        Assert.Single(new DxfView(Read(MText("A{\\H10x;B}"))).Query(10, -1, 12, 0, 0.01, 100).Entities);
        Assert.Empty(new DxfView(Read(MText("AB"))).Query(10, -1, 12, 0, 0.01, 100).Entities);
    }

    [Fact]
    public void Spans_survive_the_cache_and_changing_one_is_a_change()
    {
        var c = Read(MText("A{\\fTimes New Roman|b1;\\C1;\\L\\Q10;\\T1.5;\\W0.8;\\A2;B}1\\S1/2;"));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        Assert.Equal(c.Entities[0].Spans!, DxfBinary.Read(entry)!.Entities[0].Spans!);

        Assert.Empty(
            DxfCompare
                .Compare(c, Read(MText("A{\\fTimes New Roman|b1;\\C1;\\L\\Q10;\\T1.5;\\W0.8;\\A2;B}1\\S1/2;")))
                .Changes
        );
        var recolored = Assert.Single(
            DxfCompare
                .Compare(c, Read(MText("A{\\fTimes New Roman|b1;\\C3;\\L\\Q10;\\T1.5;\\W0.8;\\A2;B}1\\S1/2;")))
                .Changes
        );
        Assert.Equal((DxfChangeKind.Changed, "MTEXT"), (recolored.Kind, recolored.Type));
    }
}
