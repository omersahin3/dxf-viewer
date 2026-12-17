namespace DxfViewer.Api.Dxf;

public static partial class ViewerSamples
{
    /// <summary>Çizgiler ve renkler: çizgi tipleri ve ölçekleri, kalınlıklar, çoklu çizgi genişliği, ACI ve gerçek renk, saydamlık.</summary>
    private static SampleDrawing Lines()
    {
        var s = new Sheet();
        var w = s.W;
        var m = s.M;
        // Çizgi kalınlıkları çizimde açık ($LWDISPLAY); kalınlığı olmayan çizgiler varsayılanla ($LWDEFAULT, 0,25 mm) çizilir.
        w.Variable("$LTSCALE", 40, 1.0).Variable("$LWDISPLAY", 290, 1).Variable("$LWDEFAULT", 370, 25);
        w.Layer("CIZGI", 7);
        w.Layer("ISARET", 1);
        w.Layer("RENK", 7);
        w.Layer("BEJ", 7, rgb: 0xF1D2B3);
        w.Layer("KALIN_070", 7, lineweight: 70);
        w.Layer("CAM", 5, transparency: 60);

        // Karmaşık çizgi tiplerinin şekilleri ltypeshp.shx'tedir (adı boş, şekil dosyası bayraklı stil); yazıları LTYAZI stilinde.
        var shapes = w.Style("", "ltypeshp.shx", shapeFile: true);
        var ltText = w.Style("LTYAZI", "arial.ttf", "Arial");
        w.Linetype("DASHED", "Kesikli __ __ __", 0.6, -0.3);
        w.Linetype("HIDDEN", "Gizli _ _ _ _", 0.3, -0.15);
        w.Linetype("CENTER", "Eksen ____ _ ____", 1.5, -0.3, 0.3, -0.3);
        w.Linetype("DASHDOT", "Kesik nokta __ . __ .", 0.6, -0.3, 0, -0.3);
        w.Linetype("DOT", "Noktalı . . . .", 0, -0.3);
        w.Linetype("PHANTOM", "Hayalet ____ _ _ ____", 1.5, -0.3, 0.3, -0.3, 0.3, -0.3);
        w.Linetype("DIVIDE", "Bölme __ . . __", 0.6, -0.3, 0, -0.3, 0, -0.3);
        w.Linetype(
            "GAZ",
            "Gaz hattı ---GAZ---",
            1.5,
            new LinetypeElement(-0.6, Text: "GAZ", Style: ltText, Scale: 0.3, X: -0.45, Y: -0.15),
            -0.75
        );
        w.Linetype(
            "SICAK_SU",
            "Sıcak su ---SS---",
            1.5,
            new LinetypeElement(-0.6, Text: "SS", Style: ltText, Scale: 0.3, X: -0.4, Y: -0.15),
            -0.6
        );
        // AutoCAD'in acad.lin tanımları 1,5 kat büyütülmüş: BAT (134), ZIG (131), CIRC1 (133), BOX (132), TRACK1 (130).
        w.Linetype(
            "BATTING",
            "Yalıtım SSSS",
            0.00015,
            new LinetypeElement(-0.15, Shape: 134, Style: shapes, Scale: 0.15, X: -0.15),
            new LinetypeElement(-0.3, Shape: 134, Style: shapes, Scale: 0.15, Rotation: 180, X: 0.15),
            -0.15
        );
        w.Linetype(
            "ZIGZAG",
            "Zikzak /\\/\\/\\",
            0.00015,
            new LinetypeElement(-0.3, Shape: 131, Style: shapes, Scale: 0.3, X: -0.3),
            new LinetypeElement(-0.6, Shape: 131, Style: shapes, Scale: 0.3, Rotation: 180, X: 0.3),
            -0.3
        );
        w.Linetype(
            "FENCELINE1",
            "Çit ----0----0----",
            0.375,
            new LinetypeElement(-0.15, Shape: 133, Style: shapes, Scale: 0.15, X: -0.15),
            -0.15,
            1.5
        );
        w.Linetype(
            "FENCELINE2",
            "Çit ----[]----[]----",
            0.375,
            new LinetypeElement(-0.15, Shape: 132, Style: shapes, Scale: 0.15, X: -0.15),
            -0.15,
            1.5
        );
        w.Linetype(
            "TRACKS",
            "Raylar -|-|-|-",
            0.225,
            new LinetypeElement(0.225, Shape: 130, Style: shapes, Scale: 0.375)
        );

        // 1. Çizgi tipleri
        var (x, y) = s.Panel(
            "1 · ÇİZGİ TİPLERİ",
            "LTYPE desenleri: çizgi, boşluk ve noktalar. Karmaşık çizgi tiplerinin yazıları (GAZ, SS) ve şekilleri (yalıtım, "
                + "zikzak, çit, ray) boşluklara, çizginin yönünde yerleşir; ltypeshp.shx sunucuda yoksa standart şekiller kullanılır."
        );
        string[] linetypes =
        [
            "DASHED",
            "HIDDEN",
            "CENTER",
            "DASHDOT",
            "DOT",
            "PHANTOM",
            "DIVIDE",
            "GAZ",
            "SICAK_SU",
            "BATTING",
            "ZIGZAG",
            "FENCELINE1",
            "FENCELINE2",
            "TRACKS",
        ];
        for (var i = 0; i < linetypes.Length; i++)
        {
            var py = y + 24.6 - i * 1.48;
            s.Label(x + 1.5, py - 0.25, linetypes[i]);
            m.Line(new Pen("CIZGI", Linetype: linetypes[i]), x + 9.5, py, x + 38.5, py);
        }

        // 2. Çizgi tipi ölçeği ve eğriler
        (x, y) = s.Panel(
            "2 · ÇİZGİ TİPİ ÖLÇEĞİ VE EĞRİLER",
            "Desen uzunluğu $LTSCALE × nesnenin ölçeği (48) × blok ölçeğidir. Desen yay, daire ve çoklu çizgi boyunca sürer. "
                + "Desenin bir tekrarından kısa nesne düz çizilir."
        );
        double[] scales = [0.5, 1, 2, 4];
        for (var i = 0; i < scales.Length; i++)
        {
            var py = y + 24.3 - i * 1.9;
            s.Label(x + 1.5, py - 0.25, "ölçek " + DxfWriter.F(scales[i]).Replace('.', ','));
            m.Line(new Pen("CIZGI", Linetype: "DASHED", LinetypeScale: scales[i]), x + 9.5, py, x + 38.5, py);
        }
        var dashed = w.Block("KESIKLI");
        dashed.Line(new Pen("0", Linetype: "DASHED"), 0, 0, 7, 0);
        m.Insert("CIZGI", "KESIKLI", x + 9.5, y + 16.3);
        s.Label(x + 1.5, y + 16.05, "blok × 1");
        m.Insert("CIZGI", "KESIKLI", x + 9.5, y + 14.4, 2, 2);
        s.Label(x + 1.5, y + 14.15, "blok × 2");
        m.Line(new Pen("CIZGI", Linetype: "DASHED"), x + 30, y + 16.3, x + 30.5, y + 16.3);
        s.Label(x + 31.2, y + 16.05, "kısa: düz");
        m.Circle(new Pen("CIZGI", Linetype: "CENTER"), x + 6, y + 8.5, 3.6);
        m.Arc(new Pen("CIZGI", Linetype: "DASHDOT"), x + 17, y + 6.5, 4, 0, 180);
        m.Polyline(
            new Pen("CIZGI", Linetype: "HIDDEN"),
            false,
            (x + 23, y + 5.5),
            (x + 27, y + 11.5),
            (x + 31, y + 5.5),
            (x + 35, y + 11.5),
            (x + 38.5, y + 5.5)
        );

        // 3. Çizgi kalınlıkları
        (x, y) = s.Panel(
            "3 · ÇİZGİ KALINLIKLARI",
            "Nesnenin, katmanın ya da bloğun kalınlığı (370) AutoCAD model alanındaki gibi ekranda sabit genişlikte çizilir "
                + "(0,25 mm ≈ 1 piksel). Çizimde $LWDISPLAY açık; araç çubuğundaki Kalınlık düğmesiyle kapatılabilir."
        );
        int[] weights = [0, 13, 18, 25, 35, 50, 70, 100, 140, 200];
        for (var i = 0; i < weights.Length; i++)
        {
            var py = y + 24.4 - i * 1.75;
            s.Label(
                x + 1.5,
                py - 0.25,
                weights[i] == 0
                    ? "ince (0)"
                    : (weights[i] / 100.0)
                        .ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                        .Replace('.', ',') + " mm"
            );
            m.Line(new Pen("CIZGI", Lineweight: weights[i]), x + 9.5, py, x + 38.5, py);
        }
        m.Line("KALIN_070", x + 9.5, y + 6.6, x + 38.5, y + 6.6);
        s.Label(x + 1.5, y + 6.35, "katmandan");
        m.Line("CIZGI", x + 9.5, y + 4.8, x + 38.5, y + 4.8);
        s.Label(x + 1.5, y + 4.55, "varsayılan");

        // 4. Çoklu çizgi genişliği
        (x, y) = s.Panel(
            "4 · ÇOKLU ÇİZGİ GENİŞLİĞİ",
            "Sabit genişlik (43) ve köşe başına başlangıç/bitiş genişliği (40/41) dolu bant olarak çizilir: yaylar boyunca "
                + "sivrilir, köşelerde birleşir, blok ölçeğiyle büyür. Eski POLYLINE'da başlıktaki genişlik varsayılandır."
        );
        m.Polyline("CIZGI", false, 0.4, (x + 2, y + 21), (x + 8, y + 24), (x + 14, y + 21), (x + 18, y + 24));
        s.Label(x + 2, y + 18.8, "sabit genişlik 0,40");
        m.Polyline(
            "CIZGI",
            false,
            new Vertex(x + 22, y + 22.5, StartWidth: 0.5, EndWidth: 0.5),
            new Vertex(x + 32, y + 22.5, StartWidth: 2, EndWidth: 0),
            new Vertex(x + 36, y + 22.5)
        );
        s.Label(x + 22, y + 18.8, "ok: köşe genişlikleri");
        m.Polyline("CIZGI", false, new Vertex(x + 2, y + 11, -1, 0, 1.4), new Vertex(x + 12, y + 11));
        s.Label(x + 2, y + 9.4, "yay boyunca sivrilen");
        m.Polyline("CIZGI", true, 0.5, (x + 21, y + 11.5), (x + 31, y + 11.5), (x + 31, y + 16.5), (x + 21, y + 16.5));
        s.Label(x + 21, y + 10.3, "kapalı, köşeler birleşik");
        m.OldPolyline("CIZGI", false, 0.15, 0.9, (x + 2, y + 5.5), (x + 9, y + 8), (x + 16, y + 5.5));
        s.Label(x + 2, y + 4, "eski POLYLINE, 0,15 → 0,90");
        var band = w.Block("BANT");
        band.Polyline("0", false, 0.25, (0, 0), (5, 0), (5, 1.5));
        m.Insert("CIZGI", "BANT", x + 22, y + 5.5);
        m.Insert("CIZGI", "BANT", x + 29, y + 5.5, 1.6, 1.6);
        s.Label(x + 22, y + 4, "blok × 1 ve × 1,6");

        // 5. Renkler
        (x, y) = s.Panel(
            "5 · RENKLER: ACI PALETİ VE GERÇEK RENK",
            "Solda AutoCAD'in 255 renkli dizini (ACI 1–255, satır başına 16). Sağda 24 bit gerçek renkler (420) olduğu gibi "
                + "gösterilir; yalnızca zeminle neredeyse aynı siyah ve beyaz ters çevrilir. Katmanın ve bloğun gerçek rengi de geçer."
        );
        for (var i = 1; i < 256; i++)
        {
            m.Square(new Pen("RENK", Color: i), x + 1.5 + i % 16 * 1.15, y + 23.6 - i / 16 * 1.15, 1.0);
        }

        (int Rgb, string Label)[] colors =
        [
            (0xFF8000, "RGB 255, 128, 0"),
            (0x008080, "RGB 0, 128, 128"),
            (0x8000FF, "RGB 128, 0, 255"),
            (0x404040, "RGB 64, 64, 64"),
            (0x000000, "RGB 0, 0, 0: zemine göre"),
            (0xFFFFFF, "RGB 255, 255, 255: zemine göre"),
        ];
        for (var i = 0; i < colors.Length; i++)
        {
            var py = y + 23.4 - i * 2.4;
            m.Square(new Pen("RENK", Rgb: colors[i].Rgb), x + 21, py, 1.8);
            s.Label(x + 23.4, py + 0.6, colors[i].Label);
        }
        m.Square("BEJ", x + 21, y + 9, 1.8);
        s.Label(x + 23.4, y + 9.6, "katmanın gerçek rengi (BEJ)");
        var byBlock = w.Block("RENKLI");
        byBlock.Square(new Pen("0", Color: 0), 0, 0, 1.8);
        m.Insert(new Pen("RENK", Rgb: 0x00A0E0), "RENKLI", x + 21, y + 6.6);
        s.Label(x + 23.4, y + 7.2, "bloğa göre: eklemenin rengi");

        // 6. Saydamlık
        (x, y) = s.Panel(
            "6 · SAYDAMLIK",
            "Nesnenin (440), katmanın ve bloğun saydamlığı dolgu, çizgi, yazı ve noktalara uygulanır; örtüşen yerlerde renkler "
                + "karışır. Bloktaki \"bloğa göre\" nesneler eklemenin saydamlığını alır."
        );
        m.SolidHatch(new Pen("RENK", Color: 1, Transparency: 50), HatchLoop.Round(x + 7.5, y + 19.5, 4));
        m.SolidHatch(new Pen("RENK", Color: 3, Transparency: 50), HatchLoop.Round(x + 12.5, y + 19.5, 4));
        m.SolidHatch(new Pen("RENK", Color: 5, Transparency: 50), HatchLoop.Round(x + 10, y + 15.5, 4));
        for (var i = 0; i < 12; i++)
        {
            m.Line(new Pen("CIZGI", Lineweight: 50), x + 19.5 + i * 1.6, y + 13.5, x + 19.5 + i * 1.6, y + 24);
        }

        int[] percents = [0, 25, 50, 75, 90];
        for (var i = 0; i < percents.Length; i++)
        {
            var py = y + 22 - i * 2;
            m.SolidHatch(
                new Pen("RENK", Color: 30, Transparency: percents[i]),
                HatchLoop.Rectangle(x + 19, py, x + 38, py + 1.5)
            );
            s.Label(x + 35, py + 0.45, "%" + percents[i]);
        }
        m.Text("CIZGI", x + 3, y + 6.8, 0.8, "ALTTAKİ YAZI GÖRÜNÜR");
        m.SolidHatch("CAM", HatchLoop.Rectangle(x + 2, y + 5.2, x + 17, y + 9.2));
        s.Label(x + 2, y + 4.2, "CAM katmanı: %60 saydam");
        var glass = w.Block("CAMLI");
        glass.SolidHatch(new Pen("0", Color: 0, Transparency: -1), HatchLoop.Rectangle(0, 0, 10, 4));
        glass.Text(new Pen("0", Color: 0), 0.8, 1.7, 0.8, "BLOĞA GÖRE");
        m.Line(new Pen("CIZGI", Lineweight: 50), x + 20.5, y + 6.2, x + 38, y + 6.2);
        m.Insert(new Pen("RENK", Color: 6, Transparency: 70), "CAMLI", x + 22, y + 5.2);
        m.Text(new Pen("CIZGI", Transparency: 50), x + 33, y + 8.2, 0.6, "yarı saydam yazı");
        s.Label(x + 21, y + 4.2, "blok %70 saydam eklendi");
        return s.Finish();
    }
}
