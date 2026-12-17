using static DxfViewer.Api.Dxf.DxfWriter;

namespace DxfViewer.Api.Dxf;

public static partial class ViewerSamples
{
    private const double ArrowSize = 0.4,
        DimText = 0.45;

    /// <summary>Bloklar, ölçüler ve tablolar: blok eklemeleri, öznitelikler, ölçü türleri, öncüler, ACAD_TABLE ve OLE.</summary>
    private static SampleDrawing Blocks()
    {
        var s = new Sheet();
        var w = s.W;
        var m = s.M;
        w.Layer("BLOK", 7);
        w.Layer("KAPI", 3);
        w.Layer("OLCU", 140);
        w.Layer("NESNE", 7);
        w.Layer("TABLO", 7);
        w.DimStyle("OLCU", ArrowSize);

        var door = w.Block("KAPI");
        door.Line("0", 0, 0, 0, 0.9);
        door.Arc("0", 0, 0, 0.9, 0, 90);
        door.Line("0", 0, 0, 0.9, 0);
        var chair = w.Block("SANDALYE");
        chair.Rectangle("0", -0.225, -0.225, 0.225, 0.225);
        chair.Polyline("0", false, 0.05, (-0.225, 0.2), (0.225, 0.2));
        var table = w.Block("MASA");
        table.Rectangle("0", -0.8, -0.45, 0.8, 0.45);
        foreach (var cx in new[] { -0.4, 0.4 })
        {
            table.Insert("0", "SANDALYE", cx, -0.75);
            table.Insert("0", "SANDALYE", cx, 0.75, angle: 180);
        }
        var column = w.Block("KOLON");
        column.SolidHatch("0", HatchLoop.Rectangle(-0.2, -0.2, 0.2, 0.2));
        var tag = w.Block("MAHAL");
        tag.Rectangle("0", 0, 0, 4, 1.6);
        tag.AttributeDefinition("0", "AD", "Mahal adı", 0.2, 0.9, 0.45);
        tag.AttributeDefinition("0", "ALAN", "Alan", 0.2, 0.25, 0.4);

        // 1. Bloklar
        var (x, y) = s.Panel(
            "1 · BLOK EKLEME (INSERT)",
            "Aynı kapı bloğu normal, döndürülmüş, aynalanmış (X ölçeği eksi) ve eşit olmayan ölçekle (yay elipse döner) "
                + "eklenmiştir. Masa bloğunun içinde sandalye blokları vardır; kolonlar tek kayıtla dizi olarak eklenmiştir."
        );
        const double S = 2.5;
        m.Insert("KAPI", "KAPI", x + 2, y + 19.5, S, S);
        s.Label(x + 1.5, y + 17.8, "normal");
        m.Insert("KAPI", "KAPI", x + 10.5, y + 19.5, S, S, 90);
        s.Label(x + 7.5, y + 17.8, "90° döndürülmüş");
        m.Insert("KAPI", "KAPI", x + 16.5, y + 19.5, -S, S);
        s.Label(x + 13.5, y + 17.8, "aynalanmış");
        m.Insert("KAPI", "KAPI", x + 19, y + 19.5, 1.5 * S, S);
        s.Label(x + 18.5, y + 17.8, "1,5 × 1 ölçekli");
        m.Insert("BLOK", "MASA", x + 31.5, y + 21, 2, 2);
        s.Label(x + 27, y + 17.8, "iç içe: masa + 4 sandalye");
        m.Insert("BLOK", "KOLON", x + 3, y + 7, 1.5, 1.5, columns: 6, rows: 3, columnSpacing: 2.4, rowSpacing: 2.2);
        s.Label(x + 2, y + 4.8, "dizi (MINSERT 6 × 3)");
        m.Insert(
            "BLOK",
            "MAHAL",
            x + 23,
            y + 8,
            1.5,
            1.5,
            attributes: [("AD", "SALON", x + 23.3, y + 9.35, 0.68), ("ALAN", "32,40 m²", x + 23.3, y + 8.38, 0.6)]
        );
        s.Label(x + 23, y + 4.8, "öznitelikler (ATTRIB)");

        // 2. Ölçüler
        (x, y) = s.Panel(
            "2 · ÖLÇÜLER",
            "Ölçülerin çizilmiş hâli AutoCAD'de adsız bir bloktadır (*D…): ölçü ve uzatma çizgileri, oklar ve yazı. "
                + "Doğrusal (yatay, düşey), hizalı, açı, yarıçap ve çap ölçüleri."
        );
        m.Rectangle("NESNE", x + 5, y + 15, x + 19, y + 23);
        LinearDimension(w, m, (x + 5, y + 15), (x + 19, y + 15), 0, -2, aligned: false);
        LinearDimension(w, m, (x + 5, y + 15), (x + 5, y + 23), 90, 2, aligned: false);
        m.Line("NESNE", x + 24, y + 15, x + 36, y + 22);
        LinearDimension(
            w,
            m,
            (x + 24, y + 15),
            (x + 36, y + 22),
            Math.Atan2(7, 12) * 180 / Math.PI,
            1.5,
            aligned: true
        );
        m.Line("NESNE", x + 24, y + 5, x + 36, y + 5);
        m.Line(
            "NESNE",
            x + 24,
            y + 5,
            x + 24 + 10 * Math.Cos(35 * Math.PI / 180),
            y + 5 + 10 * Math.Sin(35 * Math.PI / 180)
        );
        AngularDimension(w, m, (x + 24, y + 5), 0, 35, 7);
        m.Circle("NESNE", x + 7, y + 8, 3);
        RadiusDimension(w, m, (x + 7, y + 8), 3, 45);
        m.Circle("NESNE", x + 16, y + 8, 2.5);
        DiameterDimension(w, m, (x + 16, y + 8), 2.5);

        // 3. Yay uzunluğu, kırık yarıçap, öncüler
        (x, y) = s.Panel(
            "3 · YAY UZUNLUĞU, KIRIK YARIÇAP VE ÖNCÜLER",
            "Yay uzunluğu (ARC_DIMENSION) ve merkezi çizimin dışında kalan büyük yayların kırık yarıçap ölçüsü "
                + "(LARGE_RADIAL_DIMENSION). Öncü (LEADER) ok boyunu ölçü stilinden alır; çoklu öncü (MULTILEADER) ok, kırık ve yazıdır."
        );
        m.Arc("NESNE", x + 10, y + 12, 6, 30, 150);
        ArcLengthDimension(w, m, (x + 10, y + 12), 6, 30, 150);
        m.Arc("NESNE", x + 30, y - 10, 24, 75, 105);
        JoggedRadiusDimension(w, m, (x + 30, y - 10), 24, 84, (x + 30, y + 5));
        m.Leader("OLCU", "OLCU", (x + 3, y + 5.5), (x + 6, y + 8.5), (x + 8, y + 8.5));
        m.MText("OLCU", x + 8.3, y + 8.5, 0.5, @"Islak hacim:\Psu yalıtımı", attachment: 4);
        m.MultiLeader(
            "OLCU",
            @"A1 sınıfı\Pısı yalıtımı",
            (x + 16, y + 5.5),
            (x + 18.5, y + 9),
            1.2,
            0.5,
            ArrowSize,
            s.StandardStyle
        );

        // 4. Tablolar
        (x, y) = s.Panel(
            "4 · TABLOLAR: ACAD_TABLE VE OLE",
            "AutoCAD tablosunun çizilmiş hâli adsız bir bloktadır (*T…); döndürülmüş tablo da yerine oturur. Excel'den "
                + "yapıştırılmış tablo (OLE nesnesi) içindeki önizleme resminden, AutoCAD'deki gibi beyaz zeminde çizilir."
        );
        string[,] rooms =
        {
            { "MAHAL LİSTESİ", "", "", "" },
            { "Mahal", "Alan (m²)", "Döşeme", "Duvar" },
            { "Salon", "32,40", "Laminat parke", "Saten boya" },
            { "Mutfak", "12,15", "Seramik", "Seramik" },
            { "Yatak odası", "14,60", "Laminat parke", "Saten boya" },
            { "Banyo", "6,80", "Seramik", "Seramik" },
            { "Antre", "5,25", "Seramik", "Saten boya" },
        };
        TableBlock(w, m, "*T1", x + 3, y + 24.5, [1.6, 1.2, 1, 1, 1, 1, 1], [8, 5.5, 7.5, 7], rooms, turned: false);
        string[,] floors =
        {
            { "Kat", "Alan (m²)" },
            { "Zemin", "182,40" },
            { "1. kat", "176,10" },
            { "Çatı", "38,00" },
        };
        TableBlock(w, m, "*T2", x + 33.5, y + 5.5, [1.2, 1, 1, 1], [6, 6], floors, turned: true);
        s.Label(x + 33.5, y + 4.4, "döndürülmüş", 0.45);
        var wmf = new OleData.Wmf()
            .Window(260, 90)
            .Brush(0x4472C4)
            .Brush(0xD9D9D9)
            .Pen(1, 0xA6A6A6)
            .Font(-13, 700, 162, "Arial")
            .Font(-13, 400, 162, "Arial")
            .Select(0)
            .Fill(0, 0, 260, 22)
            .Select(1)
            .Fill(0, 66, 260, 24)
            .Select(2)
            .Line(0, 0, 259, 0)
            .Line(0, 22, 259, 22)
            .Line(0, 44, 259, 44)
            .Line(0, 66, 259, 66)
            .Line(0, 89, 259, 89)
            .Line(0, 0, 0, 89)
            .Line(90, 0, 90, 89)
            .Line(160, 0, 160, 89)
            .Line(259, 0, 259, 89)
            .Select(3)
            .TextColor(0xFFFFFF)
            .Text(8, 4, "Kat")
            .Text(98, 4, "Daire")
            .Text(168, 4, "Alan (m²)")
            .Select(4)
            .TextColor(0x000000)
            .Text(8, 26, "Zemin kat")
            .Text(8, 48, "1. kat")
            .TextAlign(6)
            .Text(125, 26, "2")
            .Text(125, 48, "2")
            .TextAlign(2)
            .Text(252, 26, "182,40")
            .Text(252, 48, "176,10")
            .Select(3)
            .TextAlign(0)
            .Text(8, 70, "Toplam")
            .TextAlign(6)
            .Text(125, 70, "4")
            .TextAlign(2)
            .Text(252, 70, "358,50")
            .Build();
        m.Ole(
            "TABLO",
            x + 3,
            y + 14,
            x + 29,
            y + 5,
            "Microsoft Excel Çalışma Sayfası",
            OleData.Frame(x + 3, y + 14, x + 29, y + 5, wmf)
        );
        s.Label(x + 3, y + 14.6, "yapıştırılmış Excel tablosu (OLE)", 0.45);
        return s.Finish();
    }

    /// <summary>Dolu ok başı: ucu <paramref name="tip"/>, gövdesi (<paramref name="ux"/>, <paramref name="uy"/>) birim yönünde.</summary>
    private static void Arrow(EntityList b, (double X, double Y) tip, double ux, double uy)
    {
        var (bx, by) = (tip.X + ux * ArrowSize, tip.Y + uy * ArrowSize);
        const double Half = ArrowSize / 6;
        b.Solid("0", tip, (bx - uy * Half, by + ux * Half), (bx + uy * Half, by - ux * Half));
    }

    private static string Number(double value) =>
        value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Okunur yazı açısı: ters dönmüş yazı 180° çevrilir.</summary>
    private static double Readable(double degrees)
    {
        var a = (degrees % 360 + 360) % 360;
        return a > 90 && a <= 270 ? a - 180 : a;
    }

    /// <summary>
    /// Doğrusal ölçü: <paramref name="angle"/> yönünde ölçülen uzaklık; ölçü çizgisi ilk noktanın çizgisinden normal
    /// yönünde <paramref name="offset"/> uzaklıkta. <paramref name="aligned"/> hizalı ölçü (70 = 1), değilse döndürülmüş (0).
    /// </summary>
    private static void LinearDimension(
        DxfWriter w,
        EntityList m,
        (double X, double Y) p1,
        (double X, double Y) p2,
        double angle,
        double offset,
        bool aligned
    )
    {
        var a = angle * Math.PI / 180;
        var (ux, uy) = (Math.Cos(a), Math.Sin(a));
        var (nx, ny) = (-uy, ux);
        var length = (p2.X - p1.X) * ux + (p2.Y - p1.Y) * uy;
        var d1 = (X: p1.X + nx * offset, Y: p1.Y + ny * offset);
        var d2 = (X: d1.X + ux * length, Y: d1.Y + uy * length);
        var side = Math.Sign(offset);
        var name = "*D" + w.NextHandle();
        var b = w.Block(name);
        foreach (var (p, d) in new[] { (p1, d1), (p2, d2) })
        {
            // Uzatma çizgisi nesneden biraz açıkta başlar, ölçü çizgisini biraz geçer.
            var (ex, ey) = (d.X - p.X, d.Y - p.Y);
            var span = Math.Sqrt(ex * ex + ey * ey);
            if (span > 1e-9)
            {
                (ex, ey) = (ex / span, ey / span);
            }
            else
            {
                (ex, ey) = (nx * side, ny * side);
            }

            b.Line("0", p.X + ex * 0.15, p.Y + ey * 0.15, d.X + ex * 0.25, d.Y + ey * 0.25);
        }
        b.Line("0", d1.X, d1.Y, d2.X, d2.Y);
        Arrow(b, d1, ux, uy);
        Arrow(b, d2, -ux, -uy);
        var middle = (X: (d1.X + d2.X) / 2 + nx * 0.15, Y: (d1.Y + d2.Y) / 2 + ny * 0.15);
        var turned = Readable(angle) != (angle % 360 + 360) % 360;
        b.MText(
            "0",
            middle.X,
            middle.Y,
            DimText,
            Number(Math.Abs(length)),
            attachment: turned ? 2 : 8,
            angle: Readable(angle)
        );
        m.Dimension(
            "OLCU",
            "DIMENSION",
            name,
            d2,
            middle,
            aligned ? 1 : 0,
            "100\nAcDbAlignedDimension\n"
                + $"13\n{F(p1.X)}\n23\n{F(p1.Y)}\n33\n0\n14\n{F(p2.X)}\n24\n{F(p2.Y)}\n34\n0\n"
                + (aligned ? "" : $"50\n{F(angle)}\n100\nAcDbRotatedDimension\n"),
            "OLCU"
        );
    }

    /// <summary>Açı ölçüsü (üç noktalı): tepe noktası, iki ışının açıları (derece) ve ölçü yayının yarıçapı.</summary>
    private static void AngularDimension(
        DxfWriter w,
        EntityList m,
        (double X, double Y) vertex,
        double a1,
        double a2,
        double radius
    )
    {
        (double X, double Y) At(double degrees, double r) =>
            (vertex.X + r * Math.Cos(degrees * Math.PI / 180), vertex.Y + r * Math.Sin(degrees * Math.PI / 180));
        var name = "*D" + w.NextHandle();
        var b = w.Block(name);
        b.Arc("0", vertex.X, vertex.Y, radius, a1, a2);
        var (s, e) = (At(a1, radius), At(a2, radius));
        // Oklar yaya teğet: başlangıçta saat yönünün tersine, bitişte saat yönüne bakan gövde.
        Arrow(b, s, -Math.Sin(a1 * Math.PI / 180), Math.Cos(a1 * Math.PI / 180));
        Arrow(b, e, Math.Sin(a2 * Math.PI / 180), -Math.Cos(a2 * Math.PI / 180));
        var mid = (a1 + a2) / 2;
        var text = At(mid, radius + 0.2);
        b.MText("0", text.X, text.Y, DimText, $"{a2 - a1:0}°", attachment: 8, angle: Readable(mid - 90));
        m.Dimension(
            "OLCU",
            "DIMENSION",
            name,
            At(mid, radius),
            text,
            5,
            $"100\nAcDb3PointAngularDimension\n13\n{F(At(a1, 10).X)}\n23\n{F(At(a1, 10).Y)}\n33\n0\n"
                + $"14\n{F(At(a2, 10).X)}\n24\n{F(At(a2, 10).Y)}\n34\n0\n15\n{F(vertex.X)}\n25\n{F(vertex.Y)}\n35\n0\n",
            "OLCU"
        );
    }

    /// <summary>Yarıçap ölçüsü: merkezden <paramref name="angle"/> yönündeki noktaya çizgi, uçta ok ve "R" yazısı.</summary>
    private static void RadiusDimension(
        DxfWriter w,
        EntityList m,
        (double X, double Y) center,
        double radius,
        double angle
    )
    {
        var a = angle * Math.PI / 180;
        var (ux, uy) = (Math.Cos(a), Math.Sin(a));
        var p = (X: center.X + ux * radius, Y: center.Y + uy * radius);
        var name = "*D" + w.NextHandle();
        var b = w.Block(name);
        b.Line("0", center.X, center.Y, p.X, p.Y);
        Arrow(b, p, -ux, -uy);
        var text = (X: center.X + ux * radius * 0.5 - uy * 0.15, Y: center.Y + uy * radius * 0.5 + ux * 0.15);
        b.MText("0", text.X, text.Y, DimText, "R" + Number(radius), attachment: 8, angle: angle);
        m.Dimension(
            "OLCU",
            "DIMENSION",
            name,
            center,
            text,
            4,
            $"100\nAcDbRadialDimension\n15\n{F(p.X)}\n25\n{F(p.Y)}\n35\n0\n40\n0\n",
            "OLCU"
        );
    }

    /// <summary>Çap ölçüsü: dairenin iki ucu arasında yatay çizgi, iki uçta ok ve çap işaretli yazı (%%c).</summary>
    private static void DiameterDimension(DxfWriter w, EntityList m, (double X, double Y) center, double radius)
    {
        var name = "*D" + w.NextHandle();
        var b = w.Block(name);
        var (left, right) = ((X: center.X - radius, Y: center.Y), (X: center.X + radius, Y: center.Y));
        b.Line("0", left.X, left.Y, right.X, right.Y);
        Arrow(b, left, 1, 0);
        Arrow(b, right, -1, 0);
        var text = (X: center.X, Y: center.Y + 0.15);
        b.MText("0", text.X, text.Y, DimText, "%%c" + Number(2 * radius), attachment: 8);
        m.Dimension(
            "OLCU",
            "DIMENSION",
            name,
            right,
            text,
            3,
            $"100\nAcDbDiametricDimension\n15\n{F(left.X)}\n25\n{F(left.Y)}\n35\n0\n40\n0\n",
            "OLCU"
        );
    }

    /// <summary>
    /// Yay uzunluğu ölçüsü (ARC_DIMENSION): yayla eş merkezli ölçü yayı, uçlarında oklar, ışınsal uzatma çizgileri ve
    /// üstünde yay simgesiyle uzunluk.
    /// </summary>
    private static void ArcLengthDimension(
        DxfWriter w,
        EntityList m,
        (double X, double Y) center,
        double radius,
        double a1,
        double a2
    )
    {
        (double X, double Y) At(double degrees, double r) =>
            (center.X + r * Math.Cos(degrees * Math.PI / 180), center.Y + r * Math.Sin(degrees * Math.PI / 180));
        var r = radius + 1.4;
        var name = "*D" + w.NextHandle();
        var b = w.Block(name);
        b.Arc("0", center.X, center.Y, r, a1, a2);
        foreach (var a in new[] { a1, a2 })
        {
            var (from, to) = (At(a, radius + 0.15), At(a, r + 0.25));
            b.Line("0", from.X, from.Y, to.X, to.Y);
        }
        Arrow(b, At(a1, r), -Math.Sin(a1 * Math.PI / 180), Math.Cos(a1 * Math.PI / 180));
        Arrow(b, At(a2, r), Math.Sin(a2 * Math.PI / 180), -Math.Cos(a2 * Math.PI / 180));
        var mid = (a1 + a2) / 2;
        var text = At(mid, r + 0.2);
        var length = radius * (a2 - a1) * Math.PI / 180;
        b.MText("0", text.X, text.Y, DimText, Number(length), attachment: 8, angle: Readable(mid - 90));
        // Yay simgesi yazının üstünde küçük bir yay.
        var symbol = At(mid, r + 0.2 + DimText * 1.6);
        b.Arc("0", symbol.X, symbol.Y - 0.25, 0.4, 40, 140);
        m.Dimension(
            "OLCU",
            "ARC_DIMENSION",
            name,
            At(mid, r),
            text,
            5,
            $"100\nAcDbArcDimension\n13\n{F(At(a1, radius).X)}\n23\n{F(At(a1, radius).Y)}\n33\n0\n14\n{F(At(a2, radius).X)}\n24\n{F(At(a2, radius).Y)}\n34\n0\n"
                + $"15\n{F(center.X)}\n25\n{F(center.Y)}\n35\n0\n40\n{F(a1 * Math.PI / 180)}\n41\n{F(a2 * Math.PI / 180)}\n70\n0\n71\n0\n",
            "OLCU"
        );
    }

    /// <summary>
    /// Kırık yarıçap ölçüsü (LARGE_RADIAL_DIMENSION): merkez çizimin dışında kaldığında ölçü, yerine konan merkezden
    /// (<paramref name="shown"/>) zikzakla yayın üzerindeki noktaya gider.
    /// </summary>
    private static void JoggedRadiusDimension(
        DxfWriter w,
        EntityList m,
        (double X, double Y) center,
        double radius,
        double angle,
        (double X, double Y) shown
    )
    {
        var a = angle * Math.PI / 180;
        var p = (X: center.X + radius * Math.Cos(a), Y: center.Y + radius * Math.Sin(a));
        var (dx, dy) = (p.X - shown.X, p.Y - shown.Y);
        var length = Math.Sqrt(dx * dx + dy * dy);
        var (ux, uy) = (dx / length, dy / length);
        var (nx, ny) = (-uy, ux);
        var j1 = (X: shown.X + ux * length * 0.4, Y: shown.Y + uy * length * 0.4);
        var j2 = (X: j1.X + ux * 0.5 + nx * 0.7, Y: j1.Y + uy * 0.5 + ny * 0.7);
        var j3 = (X: j2.X + ux * 0.5 - nx * 0.7, Y: j2.Y + uy * 0.5 - ny * 0.7);
        var name = "*D" + w.NextHandle();
        var b = w.Block(name);
        b.Polyline("0", false, shown, j1, j2, j3, p);
        Arrow(b, p, -ux, -uy);
        b.MText("0", shown.X + 1, shown.Y + 1.6, DimText, "R" + Number(radius), attachment: 7);
        m.Dimension(
            "OLCU",
            "LARGE_RADIAL_DIMENSION",
            name,
            center,
            (shown.X + 1, shown.Y + 1.6),
            9,
            $"100\nAcDbRadialDimensionLarge\n13\n{F(shown.X)}\n23\n{F(shown.Y)}\n33\n0\n14\n{F(j2.X)}\n24\n{F(j2.Y)}\n34\n0\n"
                + $"15\n{F(p.X)}\n25\n{F(p.Y)}\n35\n0\n",
            "OLCU"
        );
    }

    /// <summary>
    /// AutoCAD tablosu: hücre çizgileri ve yazıları adsız bloğa (sol üst köşe yerel 0, 0; satırlar aşağı), ACAD_TABLE
    /// kaydı ekleme noktasına. İlk satır başlıktır (bütün sütunlara yayılır). <paramref name="turned"/> tablo 90°
    /// döndürülmüştür: blok yatay çizilir, kaydın yönü (11/21) yukarı bakar.
    /// </summary>
    private static void TableBlock(
        DxfWriter w,
        EntityList m,
        string name,
        double x,
        double y,
        double[] rows,
        double[] columns,
        string[,] cells,
        bool turned
    )
    {
        var b = w.Block(name);
        var width = columns.Sum();
        var top = 0.0;
        b.Line("0", 0, 0, width, 0);
        for (var r = 0; r < rows.Length; r++)
        {
            var bottom = top - rows[r];
            b.Line("0", 0, bottom, width, bottom);
            // Döndürülmemiş tabloda ilk satır bütün sütunlara yayılan başlık, ikincisi sütun adlarıdır.
            var title = r == 0 && !turned;
            var header = turned ? r == 0 : r == 1;
            var left = 0.0;
            for (var c = 0; c < columns.Length; c++)
            {
                if (c == 0 || !title)
                {
                    b.Line("0", left, top, left, bottom);
                }

                var text = cells[r, c];
                if (text.Length > 0)
                {
                    var height =
                        title ? 0.7
                        : header ? 0.5
                        : 0.45;
                    // Sayılar sağa, yazılar ("1. kat" dahil) sola yaslanır.
                    var numeric = text.All(ch => char.IsDigit(ch) || ch == ',') && !header;
                    var (tx, attachment) =
                        title ? (width / 2, 5)
                        : numeric ? (left + columns[c] - 0.3, 6)
                        : (left + 0.3, 4);
                    b.MText(
                        "0",
                        tx,
                        (top + bottom) / 2,
                        height,
                        title || header ? @"{\fArial|b1|i0|c162|p34;" + text + "}" : text,
                        attachment: attachment
                    );
                }
                left += columns[c];
            }
            b.Line("0", width, top, width, bottom);
            top = bottom;
        }
        m.Table("TABLO", name, x, y, rows, columns, cells, turned ? 0 : 1, turned ? 1 : 0);
    }
}
