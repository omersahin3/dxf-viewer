using static DxfViewer.Api.Dxf.PatternLine;

namespace DxfViewer.Api.Dxf;

public static partial class ViewerSamples
{
    /// <summary>Tarama desenleri (metre ölçeğinde): ANSI ve tuğla desenlerinin çizgi aileleri.</summary>
    private static readonly (string Name, PatternLine[] Lines)[] Patterns =
    [
        ("ANSI31", [Family(45, 0.35)]),
        ("ANSI37", [Family(45, 0.35), Family(135, 0.35)]),
        ("ANSI33", [Family(45, 0.5), Family(45, 0.5, baseX: 0.3536, dashes: [0.25, -0.125])]),
        ("AR-B816", [Family(0, 0.2), Family(90, 0.2, shift: 0.2, dashes: [0.2, -0.2])]),
        ("NET", [Family(0, 0.5), Family(90, 0.5)]),
        ("NOKTA", [Family(0, 0.35, shift: 0.175, dashes: [0, -0.35])]),
    ];

    private static PatternLine[] Pattern(string name) => Array.Find(Patterns, p => p.Name == name).Lines;

    /// <summary>Taramalar ve dolgular: desenler, adalar, eğri sınırlar, degradeler, SOLID, örtü ve çizim sırası.</summary>
    private static SampleDrawing Fills()
    {
        var s = new Sheet();
        var w = s.W;
        var m = s.M;
        w.Layer("TARAMA", 7);
        w.Layer("SINIR", 8);
        w.Layer("DOLGU", 7);
        w.Layer("CIZGI", 7);

        // 1. Desenler
        var (x, y) = s.Panel(
            "1 · TARAMA DESENLERİ",
            "Desen çizgileri PAT tanımındaki çizgi aileleriyle (açı, taban, kaydırma, kesikler) çizilir ve sınıra kırpılır. "
                + "Uzaklaştıkça desen ekranda çok sıklaşırsa alan yarı saydam doldurulur; AutoCAD'de de uzaktan dolu görünür."
        );
        for (var i = 0; i < Patterns.Length; i++)
        {
            double px = x + 2 + i % 3 * 12.5,
                py = y + 15 - i / 3 * 10;
            m.PatternHatch(
                "TARAMA",
                Patterns[i].Name,
                Patterns[i].Lines,
                HatchLoop.Rectangle(px, py, px + 10, py + 7.5)
            );
            m.Rectangle("SINIR", px, py, px + 10, py + 7.5);
            s.Label(px, py + 8, Patterns[i].Name);
        }

        // 2. Adalar ve eğri sınırlar
        (x, y) = s.Panel(
            "2 · ADALAR VE EĞRİ SINIRLAR",
            "İlk halka dış sınırdır, içindekiler adadır ve boş kalır (daire ve dikdörtgen). Sınırlar yay ve bombeli kenarlarla "
                + "da çizilebilir; desen eğik kenarlarda da sınıra kırpılır."
        );
        m.PatternHatch(
            "TARAMA",
            "ANSI31",
            Pattern("ANSI31"),
            HatchLoop.Rectangle(x + 2, y + 12, x + 18, y + 25),
            HatchLoop.Round(x + 11, y + 19, 3),
            HatchLoop.Rectangle(x + 3.5, y + 13.5, x + 7.5, y + 16)
        );
        m.Rectangle("SINIR", x + 2, y + 12, x + 18, y + 25);
        m.Circle("SINIR", x + 11, y + 19, 3);
        m.Rectangle("SINIR", x + 3.5, y + 13.5, x + 7.5, y + 16);
        s.Label(x + 2, y + 10.6, "ada: daire ve dikdörtgen");
        Vertex[] balcony = [(x + 24, y + 13), (x + 34, y + 13), new Vertex(x + 34, y + 18, 1), (x + 24, y + 18)];
        m.PatternHatch("TARAMA", "ANSI37", Pattern("ANSI37"), HatchLoop.Polygon(balcony));
        m.Polyline("SINIR", true, balcony);
        s.Label(x + 24, y + 10.6, "bombeli (yay) kenar");
        m.SolidHatch(
            new Pen("DOLGU", Color: 30),
            HatchLoop.Round(x + 8, y + 6.8, 2.8),
            HatchLoop.Round(x + 8, y + 6.8, 1.4)
        );
        s.Label(x + 12, y + 6.5, "halka: daire içinde daire");
        Vertex[] triangle = [(x + 22, y + 4.5), (x + 38, y + 4.5), (x + 30, y + 10)];
        m.PatternHatch("TARAMA", "AR-B816", Pattern("AR-B816"), HatchLoop.Polygon(triangle));
        m.Polyline("SINIR", true, triangle);

        // 3. Degradeler
        (x, y) = s.Panel(
            "3 · DEGRADE DOLGULAR",
            "AutoCAD'in dokuz degradesi iki rengi, açısı ve ortalanmamışlığıyla çizilir. Renkler 24 bit gerçek renktir (421)."
        );
        Gradient[] gradients =
        [
            new("LINEAR", 0x1F4E9C, 0xF5C518),
            new("CYLINDER", 0x1F4E9C, 0xFFFFFF),
            new("INVCYLINDER", 0x1F4E9C, 0xFFFFFF),
            new("SPHERICAL", 0xC0392B, 0xF5C518),
            new("INVSPHERICAL", 0xC0392B, 0xF5C518),
            new("HEMISPHERICAL", 0x2E7D32, 0xFFFFFF),
            new("INVHEMISPHERICAL", 0x2E7D32, 0xFFFFFF),
            new("CURVED", 0x6A1B9A, 0xF8BBD0, 45),
            new("INVCURVED", 0x6A1B9A, 0xF8BBD0, 0, Centered: false),
        ];
        for (var i = 0; i < gradients.Length; i++)
        {
            double px = x + 2 + i % 3 * 12.2,
                py = y + 19.3 - i / 3 * 7;
            m.GradientHatch("DOLGU", gradients[i], HatchLoop.Rectangle(px, py, px + 10.5, py + 4.6));
            var g = gradients[i];
            s.Label(
                px,
                py + 5,
                g.Name + (g.Angle != 0 ? $", {g.Angle}°" : "") + (g.Centered ? "" : ", ortalanmamış"),
                0.45
            );
        }

        // 4. Tam dolgu, SOLID ve örtü
        (x, y) = s.Panel(
            "4 · TAM DOLGU, SOLID VE ÖRTÜ (WIPEOUT)",
            "Tam dolgulu tarama ve SOLID dolu çizilir. Örtü (WIPEOUT) zemin rengiyle doldurulur: altındaki çizgileri gizler, "
                + "üstüne yazılan yazı okunur kalır."
        );
        m.SolidHatch(
            new Pen("DOLGU", Color: 140),
            HatchLoop.Polygon(
                (x + 2, y + 13),
                (x + 12, y + 13),
                (x + 12, y + 17),
                (x + 6, y + 17),
                (x + 6, y + 24),
                (x + 2, y + 24)
            )
        );
        s.Label(x + 2, y + 11.7, "tam dolgu (HATCH)");
        m.Solid(new Pen("DOLGU", Color: 40), (x + 15, y + 14), (x + 23, y + 13), (x + 16, y + 22), (x + 22, y + 23));
        s.Label(x + 15, y + 11.7, "SOLID (dörtgen)");
        m.Solid(new Pen("DOLGU", Color: 200), (x + 27, y + 13), (x + 37, y + 13), (x + 32, y + 23));
        s.Label(x + 27, y + 11.7, "SOLID (üçgen)");
        for (var i = 0; i <= 22; i++)
        {
            m.Line(new Pen("CIZGI", Color: 8), x + 3 + i * 1.5, y + 4.5, x + 3 + i * 1.5, y + 10.5);
        }

        for (var i = 0; i <= 5; i++)
        {
            m.Line(new Pen("CIZGI", Color: 8), x + 3, y + 4.5 + i * 1.2, x + 36, y + 4.5 + i * 1.2);
        }

        m.Wipeout("DOLGU", x + 10, y + 6.2, x + 29, y + 8.8);
        m.Text("CIZGI", x + 10.8, y + 7.05, 0.8, "ÖRTÜ (WIPEOUT) ALTINI GİZLER");

        // 5. Çizim sırası
        (x, y) = s.Panel(
            "5 · ÇİZİM SIRASI",
            "Nesneler AutoCAD'deki sırayla çizilir: sonra gelen üstte kalır. Çizim sırası tablosu (SORTENTSTABLE) bu sırayı "
                + "değiştirir. Opak dolgu altındaki yazıyı örter, saydam dolgu altındakileri renklendirir."
        );
        m.SolidHatch(new Pen("DOLGU", Color: 5), HatchLoop.Rectangle(x + 3, y + 15, x + 11, y + 23));
        m.SolidHatch(new Pen("DOLGU", Color: 1), HatchLoop.Rectangle(x + 7, y + 12, x + 15, y + 20));
        s.Label(x + 3, y + 10.6, "dosya sırası: kırmızı sonra, üstte");
        var blue = m.SolidHatch(new Pen("DOLGU", Color: 5), HatchLoop.Rectangle(x + 21, y + 15, x + 29, y + 23));
        m.SolidHatch(new Pen("DOLGU", Color: 1), HatchLoop.Rectangle(x + 25, y + 12, x + 33, y + 20));
        // Mavinin sıralama tanıtıcısı kırmızınınkinden büyük: mavi sonra çizilir.
        w.SortEntities(DxfWriter.ModelSpaceRecord, (blue, w.NextHandle()));
        s.Label(x + 21, y + 10.6, "SORTENTSTABLE: mavi öne alındı");
        m.Text("CIZGI", x + 3, y + 6.6, 1.0, "ALTTAKİ YAZI");
        m.SolidHatch(new Pen("DOLGU", Color: 2), HatchLoop.Rectangle(x + 8.5, y + 5.6, x + 14, y + 8.6));
        s.Label(x + 3, y + 4.3, "opak dolgu yazıyı örter");
        for (var i = 0; i <= 9; i++)
        {
            m.Line(new Pen("CIZGI", Lineweight: 35), x + 22 + i * 1.5, y + 5, x + 22 + i * 1.5, y + 9.2);
        }

        m.SolidHatch(
            new Pen("DOLGU", Color: 4, Transparency: 50),
            HatchLoop.Rectangle(x + 21, y + 5.6, x + 37, y + 8.6)
        );
        s.Label(x + 21, y + 4.3, "saydam dolgu renklendirir");
        return s.Finish();
    }
}
