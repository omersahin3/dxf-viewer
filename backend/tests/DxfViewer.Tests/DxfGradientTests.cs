using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>Degrade dolgular: HATCH 450/460/461/462/463/63/421/470, bloklarda dönüş ve aynalama, önbellek, karşılaştırma.</summary>
public class DxfGradientTests
{
    private static DxfDrawing Read(string entities, string blocks = "") =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.UTF8.GetBytes(blocks + "0\nSECTION\n2\nENTITIES\n" + entities + "0\nENDSEC\n0\nEOF\n")
            )
        );

    /// <summary>
    /// 0..10 karesini dolduran degrade HATCH. Degrade grupları AutoCAD'in yazdığı sırayla tohum noktalarından sonra gelir;
    /// her renk 463 ile başlar, 63 ACI ve 421 gerçek renk.
    /// </summary>
    private static string Hatch(
        string colors,
        string name = "LINEAR",
        double radians = 0,
        double shift = 0,
        double tint = 0,
        string extra = "",
        string handle = "D1"
    ) =>
        $"0\nHATCH\n5\n{handle}\n8\nDOLGU\n{extra}2\nSOLID\n70\n1\n71\n0\n91\n1\n"
        + "92\n3\n72\n0\n73\n1\n93\n4\n10\n0\n20\n0\n10\n10\n20\n0\n10\n10\n20\n10\n10\n0\n20\n10\n97\n0\n"
        + "75\n0\n76\n1\n98\n1\n10\n5\n20\n5\n"
        + FormattableString.Invariant($"450\n1\n451\n0\n460\n{radians}\n461\n{shift}\n452\n0\n462\n{tint}\n453\n2\n")
        + colors
        + $"470\n{name}\n";

    private static string Color(int index, int aci, int? rgb = null) =>
        $"463\n{index}\n63\n{aci}\n" + (rgb is { } t ? $"421\n{t}\n" : "");

    private static readonly string BlueToYellow = Color(0, 5, 0x0000FF) + Color(1, 2, 0xFFFF00);

    [Fact]
    public void Gradient_is_read_with_true_colors_angle_and_shift()
    {
        var v = Assert.Single(Read(Hatch(BlueToYellow, "CYLINDER", Math.PI / 6, shift: 1)).Entities);
        Assert.Equal("SOLID", v.Pattern);
        var g = v.Gradient!;
        Assert.Equal(
            ("CYLINDER", DxfColor.FromRgb(0x0000FF), (int?)DxfColor.FromRgb(0xFFFF00)),
            (g.Name, g.Color1, g.Color2)
        );
        Assert.Equal(30, g.Angle, 9);
        Assert.Equal((1.0, false), (g.Shift, g.Mirrored));
    }

    [Fact]
    public void Aci_colors_one_color_gradients_and_names_are_normalized()
    {
        // Gerçek renk yazılmamışsa ACI; adın GR_ öneki ve küçük harfi tanınır.
        var g = Read(Hatch(Color(0, 1) + Color(1, 7), "gr_spherical")).Entities[0].Gradient!;
        Assert.Equal(("SPHERICAL", 1, (int?)7), (g.Name, g.Color1, g.Color2));

        // Tek renk yazılmış: ikinci renk görüntüleyicide açıklıktan (462) üretilir.
        var one = Read(Hatch(Color(0, 3, 0x00AA00), "INVCURVED", tint: 0.75)).Entities[0].Gradient!;
        Assert.Equal((DxfColor.FromRgb(0x00AA00), (int?)null, 0.75), (one.Color1, one.Color2, one.Tint));

        // 463 yazılmamış dosyada renkler yinelenen kodlardan ayrılır; eksi açı 0–360'a çevrilir.
        var bare = Read(Hatch("63\n5\n421\n255\n63\n2\n421\n16776960\n", radians: -Math.PI / 2)).Entities[0].Gradient!;
        Assert.Equal((DxfColor.FromRgb(0xFF), (int?)DxfColor.FromRgb(0xFFFF00)), (bare.Color1, bare.Color2));
        Assert.Equal(270, bare.Angle, 9);
    }

    [Fact]
    public void Plain_solid_and_pattern_hatches_have_no_gradient()
    {
        var solid =
            "0\nHATCH\n8\n0\n2\nSOLID\n70\n1\n91\n1\n92\n3\n72\n0\n73\n1\n93\n3\n10\n0\n20\n0\n10\n5\n20\n0\n10\n0\n20\n5\n98\n0\n";
        Assert.Null(Read(solid).Entities[0].Gradient);
        // 450 = 0: tam dolgu (degrade grupları yazılmış ama kullanılmaz).
        Assert.Null(
            Read(solid + "450\n0\n451\n0\n460\n0\n461\n0\n452\n0\n462\n0\n453\n0\n470\nLINEAR\n").Entities[0].Gradient
        );
    }

    private static string Block(string content) =>
        "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nDEGRADE\n70\n0\n10\n0\n20\n0\n"
        + content
        + "0\nENDBLK\n8\n0\n0\nENDSEC\n";

    [Fact]
    public void Block_rotation_turns_and_mirroring_flips_the_gradient()
    {
        var blocks = Block(Hatch(BlueToYellow, radians: Math.PI / 6));
        var turned = Read("0\nINSERT\n8\n0\n2\nDEGRADE\n10\n100\n20\n50\n50\n90\n", blocks).Entities[0].Gradient!;
        Assert.Equal((120.0, false), (Math.Round(turned.Angle, 9), turned.Mirrored));

        // X'te aynalanan blok: yön (cos 30°, sin 30°) → (-cos 30°, sin 30°), "yukarı" yönü de aynalanır.
        var mirrored = Read("0\nINSERT\n8\n0\n2\nDEGRADE\n10\n0\n20\n0\n41\n-1\n", blocks).Entities[0].Gradient!;
        Assert.Equal((150.0, true), (Math.Round(mirrored.Angle, 9), mirrored.Mirrored));

        // İki kez aynalama aynasızdır; uzama yönü -Z de aynalar.
        var twice = Read("0\nINSERT\n8\n0\n2\nDEGRADE\n10\n0\n20\n0\n41\n-1\n42\n-1\n", blocks).Entities[0].Gradient!;
        Assert.Equal((210.0, false), (Math.Round(twice.Angle, 9), twice.Mirrored));
        var ocs = Read(Hatch(BlueToYellow, extra: "210\n0\n220\n0\n230\n-1\n")).Entities[0].Gradient!;
        Assert.Equal((180.0, true), (Math.Round(ocs.Angle, 9), ocs.Mirrored));
    }

    [Fact]
    public void Gradient_survives_the_cache_and_changing_it_is_a_change()
    {
        var c = Read(
            Hatch(BlueToYellow, "HEMISPHERICAL", 1, shift: 0.5) + Hatch(Color(0, 3), tint: 0.25, handle: "D2")
        );
        using var entry = new MemoryStream();
        DxfBinary.Write(c, entry);
        entry.Position = 0;
        var loaded = DxfBinary.Read(entry)!;
        Assert.Equal(c.Entities.Select(v => v.Gradient), loaded.Entities.Select(v => v.Gradient));

        Assert.Empty(
            DxfCompare
                .Compare(
                    c,
                    Read(
                        Hatch(BlueToYellow, "HEMISPHERICAL", 1, shift: 0.5)
                            + Hatch(Color(0, 3), tint: 0.25, handle: "D2")
                    )
                )
                .Changes
        );
        var recolored = Read(
            Hatch(Color(0, 5, 0x0000FF) + Color(1, 1, 0xFF0000), "HEMISPHERICAL", 1, shift: 0.5)
                + Hatch(Color(0, 3), tint: 0.25, handle: "D2")
        );
        var change = Assert.Single(DxfCompare.Compare(c, recolored).Changes);
        Assert.Equal((DxfChangeKind.Changed, "HATCH"), (change.Kind, change.Type));
    }
}
