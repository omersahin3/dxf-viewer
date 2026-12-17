using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Tarama desenleri: çizgi aileleri (78, 53/43/44/45/46/49), tam dolgu, bloklarda dönüşüm, aynalama, önbellek.</summary>
public class DxfHatchPatternTests
{
    private static DxfDrawing Read(string entities, string blocks = "") =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(blocks + "0\nSECTION\n2\nENTITIES\n" + entities + "0\nENDSEC\n0\nEOF\n")
            )
        );

    private const double Step = 2.2450640303; // ANSI31: 45° çizgiler, 3,175 aralık

    /// <summary>0..10 karesini tarayan HATCH; desen tanımı halkalardan ve 75/76/52/41/77'den sonra gelir.</summary>
    private static string Hatch(string pattern, string families, string extra = "", bool solid = false) =>
        $"0\nHATCH\n5\nB1\n8\nTARAMA\n{extra}2\n{pattern}\n70\n{(solid ? 1 : 0)}\n71\n0\n91\n1\n"
        + "92\n3\n72\n0\n73\n1\n93\n4\n10\n0\n20\n0\n10\n10\n20\n0\n10\n10\n20\n10\n10\n0\n20\n10\n97\n0\n"
        + $"75\n0\n76\n1\n{(solid ? "" : "52\n0\n41\n1\n77\n0\n")}{families}47\n0.05\n98\n1\n10\n5\n20\n5\n";

    private static string Family(double angle, double bx, double by, double ox, double oy, params double[] dashes) =>
        FormattableString.Invariant($"53\n{angle}\n43\n{bx}\n44\n{by}\n45\n{ox}\n46\n{oy}\n79\n{dashes.Length}\n")
        + string.Concat(dashes.Select(x => FormattableString.Invariant($"49\n{x}\n")));

    private static readonly string Ansi31 = "78\n1\n" + Family(45, 0, 0, -Step, Step);

    [Fact]
    public void Pattern_families_are_read_after_the_boundary()
    {
        var line = Assert.Single(Read(Hatch("ANSI31", Ansi31)).Entities[0].PatternLines!);
        Assert.Equal((45.0, new Point(0, 0), new Point(-Step, Step)), (line.Angle, line.Base, line.Offset));
        Assert.Empty(line.Dashes);

        // ANSI33: ikinci aile kesikli; tohum noktası (10/20) desene karışmaz.
        var ansi33 = Read(
            Hatch(
                "ANSI33",
                "78\n2\n" + Family(45, 0, 0, -4.49, 4.49) + Family(45, 4.49, 0, -4.49, 4.49, 3.175, -1.5875)
            )
        ).Entities[0];
        Assert.Equal(2, ansi33.PatternLines!.Count);
        Assert.Equal(new Point(4.49, 0), ansi33.PatternLines[1].Base);
        Assert.Equal([3.175, -1.5875], ansi33.PatternLines[1].Dashes);
    }

    [Fact]
    public void Solid_fill_and_unusable_families_have_no_lines()
    {
        Assert.Null(Read(Hatch("SOLID", "", solid: true)).Entities[0].PatternLines);

        // Kaydırması çizgiye paralel olan ailenin çizgileri üst üste biner: alınmaz, kalan aile alınır.
        var v = Read(Hatch("_USER", "78\n2\n" + Family(0, 0, 0, 5, 0) + Family(90, 0, 0, -2, 0))).Entities[0];
        var line = Assert.Single(v.PatternLines!);
        Assert.Equal(90, line.Angle);
        Assert.Null(Read(Hatch("_USER", "78\n1\n" + Family(0, 0, 0, 5, 0))).Entities[0].PatternLines);
    }

    private static string Block(string content) =>
        "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nDOLGU\n70\n0\n10\n0\n20\n0\n"
        + content
        + "0\nENDBLK\n8\n0\n0\nENDSEC\n";

    [Fact]
    public void Block_rotation_and_scale_move_the_lines()
    {
        var blocks = Block(Hatch("ANSI33", "78\n1\n" + Family(45, 1, 0, -Step, Step, 3, -1)));
        var v = Read("0\nINSERT\n5\nC1\n8\n0\n2\nDOLGU\n10\n100\n20\n50\n41\n2\n42\n2\n50\n90\n", blocks).Entities[0];
        var line = Assert.Single(v.PatternLines!);
        Assert.Equal(135, line.Angle, 9);
        Assert.Equal(100, line.Base.X, 9);
        Assert.Equal(52, line.Base.Y, 9);
        Assert.Equal(-2 * Step, line.Offset.X, 9);
        Assert.Equal(-2 * Step, line.Offset.Y, 9);
        Assert.Equal([6.0, -2.0], line.Dashes);

        // Eşit olmayan ölçekte çizgiler yönleriyle birlikte eğilir, kesikler yöndeki uzama oranıyla büyür.
        var skew = Read("0\nINSERT\n5\nC2\n8\n0\n2\nDOLGU\n10\n0\n20\n0\n41\n2\n42\n1\n", blocks)
            .Entities[0]
            .PatternLines![0];
        Assert.Equal(Math.Atan2(1, 2) * 180 / Math.PI, skew.Angle, 9);
        Assert.Equal(3 * Math.Sqrt(2.5), skew.Dashes[0], 9);
        Assert.Equal(-2 * Step, skew.Offset.X, 9);
        Assert.Equal(Step, skew.Offset.Y, 9);
    }

    [Fact]
    public void Mirrored_hatch_mirrors_its_lines()
    {
        // Uzama yönü -Z: OCS'de X aynalıdır; 45° çizgiler 135° olur.
        var line = Read(Hatch("ANSI31", "78\n1\n" + Family(45, 2, 1, -Step, Step), extra: "210\n0\n220\n0\n230\n-1\n"))
            .Entities[0]
            .PatternLines![0];
        Assert.Equal(135, line.Angle, 9);
        Assert.Equal(new Point(-2, 1), line.Base);
        Assert.Equal(Step, line.Offset.X, 9);
        Assert.Equal(Step, line.Offset.Y, 9);
    }

    [Fact]
    public void Lines_survive_the_cache_and_changing_the_pattern_is_a_change()
    {
        var c = Read(Hatch("ANSI33", "78\n2\n" + Family(45, 0, 0, -Step, Step) + Family(45, 1, 0, -Step, Step, 3, -1)));
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        var lines = DxfBinary.Read(entry)!.Entities[0].PatternLines!;
        Assert.Equal(
            c.Entities[0].PatternLines!.Select(l => (l.Angle, l.Base, l.Offset)),
            lines.Select(l => (l.Angle, l.Base, l.Offset))
        );
        Assert.Empty(lines[0].Dashes);
        Assert.Equal([3.0, -1.0], lines[1].Dashes);

        var same = Read(
            Hatch("ANSI33", "78\n2\n" + Family(45, 0, 0, -Step, Step) + Family(45, 1, 0, -Step, Step, 3, -1))
        );
        Assert.Empty(DxfCompare.Compare(c, same).Changes);
        var denser = Read(
            Hatch(
                "ANSI33",
                "78\n2\n" + Family(45, 0, 0, -Step / 2, Step / 2) + Family(45, 1, 0, -Step / 2, Step / 2, 3, -1)
            )
        );
        var change = Assert.Single(DxfCompare.Compare(c, denser).Changes);
        Assert.Equal((DxfChangeKind.Changed, "HATCH", true), (change.Kind, change.Type, change.HasGeometry));
    }
}
