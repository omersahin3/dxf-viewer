namespace DxfViewer.Api.Dxf;

public static partial class ViewerSamples
{
    /// <summary>
    /// Sürüm karşılaştırması için daire planı. İki sürüm aynı sırayla üretilir, bu yüzden ortak nesnelerin tanıtıcıları
    /// (AutoCAD'deki gibi) aynıdır: değişen nesne aynı tanıtıcıyla farklı geometri, silinen nesnenin tanıtıcısı ikinci
    /// sürümde boş, eklenen nesneler yeni tanıtıcılarla sondadır.
    /// </summary>
    private static SampleDrawing Flat(bool revised)
    {
        var w = new DxfWriter();
        w.Layer("PAFTA", 7);
        w.Style("Standard", "arial.ttf", "Arial");
        DrawFlat(w, w.Model, 0, 0, revised, frame: true);
        return new SampleDrawing(w.ToArray(), [new SamplePanel("DAİRE PLANI", -2, -3.4, 14, 11)]);
    }

    /// <summary>
    /// 12 × 9 m daire: dış duvarlar (taralı), bölme duvarları, kapılar, pencereler, furniture, mahal adları, banyo döşeme
    /// taraması ve genel ölçü. İkinci sürümde (<paramref name="revised"/>) salon ile yatak odası arasındaki bölme 60 cm
    /// kayar, yatak odası çalışma odası olur, dolap silinir, banyo taraması seyrekleşir, balkon ve balkon kapısı eklenir.
    /// Dönen: MOBILYA katmanının tanıtıcısı (kâğıt alanında pencerede dondurmak için).
    /// </summary>
    private static string DrawFlat(DxfWriter w, EntityList m, double x0, double y0, bool revised, bool frame)
    {
        w.Layer("DUVAR", 7, lineweight: 50);
        w.Layer("DUVAR_TARAMA", 8);
        w.Layer("KAPI", 3);
        w.Layer("PENCERE", 4);
        var furniture = w.Layer("MOBILYA", 30);
        w.Layer("MAHAL", 7);
        w.Layer("DOSEME", 9);
        w.Layer("OLCU", 140);
        w.DimStyle("OLCU", ArrowSize);

        var door = w.Block("D_KAPI");
        door.Line("0", 0, 0, 0, 0.9);
        door.Arc("0", 0, 0, 0.9, 0, 90);
        var window = w.Block("D_PENCERE");
        window.Rectangle("0", 0, 0, 1, 0.25);
        window.Line("0", 0, 0.125, 1, 0.125);
        var sofa = w.Block("D_KANEPE");
        sofa.Rectangle("0", 0, 0, 2.2, 0.9);
        sofa.Rectangle("0", 0.15, 0.15, 2.05, 0.7);
        var bed = w.Block("D_YATAK");
        bed.Rectangle("0", 0, 0, 1.6, 2.0);
        bed.Rectangle("0", 0.15, 1.55, 0.75, 1.9);
        bed.Rectangle("0", 0.85, 1.55, 1.45, 1.9);
        var wardrobe = w.Block("D_DOLAP");
        wardrobe.Rectangle("0", 0, 0, 2.0, 0.6);
        wardrobe.Line("0", 1.0, 0, 1.0, 0.6);
        wardrobe.Line("0", 0, 0, 2.0, 0.6);

        (double X, double Y) P(double x, double y) => (x0 + x, y0 + y);
        void Rect(Pen pen, double x1, double y1, double x2, double y2) =>
            m.Rectangle(pen, x0 + x1, y0 + y1, x0 + x2, y0 + y2);

        if (frame)
        {
            m.Rectangle("PAFTA", x0 - 2, y0 - 3.4, x0 + 14, y0 + 11);
            m.Text("PAFTA", x0 - 1.4, y0 + 10, 0.6, "DAİRE PLANI");
            m.Text("MAHAL", x0 + 10, y0 + 10, 0.4, revised ? "2. SÜRÜM" : "1. SÜRÜM");
        }

        // Dış duvarlar: iki halkalı tam dolgu ve kenar çizgileri.
        m.SolidHatch(
            "DUVAR_TARAMA",
            HatchLoop.Rectangle(x0, y0, x0 + 12, y0 + 9),
            HatchLoop.Rectangle(x0 + 0.25, y0 + 0.25, x0 + 11.75, y0 + 8.75)
        );
        Rect("DUVAR", 0, 0, 12, 9);
        Rect("DUVAR", 0.25, 0.25, 11.75, 8.75);
        // Bölmeler: salon/yatak odası bölmesi ikinci sürümde 60 cm sağa kayar (aynı tanıtıcı, farklı geometri).
        var shift = revised ? 0.6 : 0;
        Rect("DUVAR", 6 + shift, 0.25, 6.1 + shift, 5);
        Rect("DUVAR", 0.25, 5, 4.5, 5.1);
        Rect("DUVAR", 5.4, 5, 6.8, 5.1);
        Rect("DUVAR", 7.7, 5, 11.75, 5.1);
        Rect("DUVAR", 4, 5.1, 4.1, 6);
        Rect("DUVAR", 4, 6.9, 4.1, 8.75);
        Rect("DUVAR", 8, 5.1, 8.1, 6);
        Rect("DUVAR", 8, 6.9, 8.1, 8.75);

        m.Insert("KAPI", "D_KAPI", x0 + 4.5, y0 + 5, 1, -1);
        m.Insert("KAPI", "D_KAPI", x0 + 7.7, y0 + 5, -1, -1);
        m.Insert("KAPI", "D_KAPI", x0 + 4, y0 + 6, angle: 90);
        m.Insert("KAPI", "D_KAPI", x0 + 8.1, y0 + 6, 1, -1, 90);
        m.Insert("PENCERE", "D_PENCERE", x0 + 1.5, y0, 1.8);
        m.Insert("PENCERE", "D_PENCERE", x0 + 8.5, y0, 1.5);
        m.Insert("PENCERE", "D_PENCERE", x0 + 1.2, y0 + 8.75, 1.5);
        m.Insert("PENCERE", "D_PENCERE", x0 + 12, y0 + 6.5, 1.2, angle: 90);

        m.Insert("MOBILYA", "D_KANEPE", x0 + 1.2, y0 + 0.6);
        Rect("MOBILYA", 1.7, 2.1, 2.9, 2.8);
        m.Insert("MOBILYA", "D_YATAK", x0 + 8.2, y0 + 0.6);
        // Dolap ikinci sürümde silinir; tanıtıcısı boş kalır, sonraki nesnelerinki kaymaz.
        if (revised)
        {
            w.SkipHandle();
        }
        else
        {
            m.Insert("MOBILYA", "D_DOLAP", x0 + 9.4, y0 + 4.3);
        }

        m.Polyline("MOBILYA", false, P(0.25, 7.5), P(3.1, 7.5), P(3.1, 8.75));
        m.Polyline("MOBILYA", false, P(0.25, 5.1), P(0.85, 5.1), P(0.85, 7.5));
        Rect("MOBILYA", 10, 6.9, 11.6, 8.6);
        m.Circle("MOBILYA", x0 + 8.6, y0 + 8.2, 0.3);

        // Mahal adları ve alanları; bölme kayınca salon büyür, yatak odası çalışma odası olur.
        m.MText(
            "MAHAL",
            x0 + (0.25 + 6 + shift) / 2,
            y0 + 3.4,
            0.32,
            revised ? @"SALON\P30,16 m²" : @"SALON\P27,31 m²",
            attachment: 5
        );
        m.MText(
            "MAHAL",
            x0 + (6.1 + shift + 11.75) / 2,
            y0 + 3.4,
            0.32,
            revised ? @"ÇALIŞMA ODASI\P23,99 m²" : @"YATAK ODASI\P26,84 m²",
            attachment: 5
        );
        m.MText("MAHAL", x0 + 2.1, y0 + 6.6, 0.32, @"MUTFAK\P13,69 m²", attachment: 5);
        m.MText("MAHAL", x0 + 6.05, y0 + 7.3, 0.32, @"ANTRE\P14,24 m²", attachment: 5);
        m.MText("MAHAL", x0 + 10.6, y0 + 6.0, 0.32, @"BANYO\P13,32 m²", attachment: 5);
        // Banyo döşemesi: ikinci sürümde derz aralığı 30 cm'den 45 cm'ye çıkar.
        var joint = revised ? 0.45 : 0.3;
        m.PatternHatch(
            "DOSEME",
            "NET",
            [PatternLine.Family(0, joint), PatternLine.Family(90, joint)],
            HatchLoop.Rectangle(x0 + 8.1, y0 + 5.1, x0 + 11.75, y0 + 8.75)
        );
        LinearDimension(w, m, P(0, 0), P(12, 0), 0, -2.2, aligned: false);

        if (revised)
        {
            // Eklenenler: balkon (köşeleri yuvarlatılmış döşeme kenarı ve korkuluk) ve balkon kapısı. Çeyrek yayın
            // bombesi tan(90°/4).
            const double Round = 0.41421356;
            m.Polyline(
                "DUVAR",
                false,
                P(7, 0),
                new Vertex(x0 + 7, y0 - 1.1, Round),
                P(7.2, -1.3),
                new Vertex(x0 + 10.8, y0 - 1.3, Round),
                P(11, -1.1),
                P(11, 0)
            );
            m.Polyline(
                new Pen("DUVAR", Color: 8),
                false,
                0.05,
                P(7.15, -0.05),
                P(7.15, -1.15),
                P(10.85, -1.15),
                P(10.85, -0.05)
            );
            m.Insert("KAPI", "D_KAPI", x0 + 7.2, y0, 1, -1);
            m.MText("MAHAL", x0 + 9, y0 - 0.6, 0.28, "BALKON", attachment: 5);
        }
        return furniture;
    }
}
