using System.Globalization;
using System.Text;

namespace DxfViewer.Api.Dxf;

public static partial class ViewerSamples
{
    /// <summary>Eğriler, katılar ve kâğıt alanı: spline, elips, bombeli kenar; SAT'lı bölge ve katılar; ölçekli düzen pencereleri.</summary>
    private static SampleDrawing Curves()
    {
        var s = new Sheet();
        var w = s.W;
        var m = s.M;
        w.Layer("EGRI", 7);
        w.Layer("YARDIMCI", 8);
        w.Layer("KATI", 4);

        // 1. Eğriler
        var (x, y) = s.Panel(
            "1 · EĞRİLER: SPLINE, ELİPS VE BOMBELİ KENARLAR",
            "SPLINE kontrol noktalarından (gri çokgen) NURBS eğrisi olarak hesaplanır. Elips tam ya da parametre aralığıyla "
                + "yay olarak; çoklu çizgi kenarları bombe (bulge) değeriyle yay olarak çizilir."
        );
        (double X, double Y)[] control =
        [
            (x + 2, y + 17),
            (x + 7, y + 25),
            (x + 12, y + 14),
            (x + 19, y + 24),
            (x + 25, y + 15),
            (x + 31, y + 23),
            (x + 38, y + 17),
        ];
        m.Polyline("YARDIMCI", false, [.. control.Select(p => (Vertex)p)]);
        foreach (var (px, py) in control)
        {
            m.Circle("YARDIMCI", px, py, 0.2);
        }

        m.Spline(new Pen("EGRI", Lineweight: 50), 3, control);
        m.Ellipse("EGRI", x + 7, y + 8.5, 4.2, 1.6, 0.45);
        s.Label(x + 2, y + 4.6, "tam elips (döndürülmüş)");
        m.Ellipse("EGRI", x + 19, y + 7.5, 5, 0, 0.5, 0, 1.25 * Math.PI);
        s.Label(x + 14, y + 4.6, "elips yayı (0 … 1,25π)");
        m.Polyline(
            "EGRI",
            true,
            (x + 27, y + 5.5),
            new Vertex(x + 37, y + 5.5, 0.6),
            (x + 37, y + 11.5),
            new Vertex(x + 27, y + 11.5, -0.4)
        );
        s.Label(x + 27, y + 4.6, "bombeli kenarlar");

        // 2. Bölge ve katılar
        (x, y) = s.Panel(
            "2 · BÖLGE VE KATILAR (SAT)",
            "AutoCAD 2010 ve öncesinde bölge (REGION) ve katıların (3DSOLID) geometrisi kaydın içinde şifreli SAT metnidir; "
                + "kenarları üstten bakışla çizilir. Kutu 30° döndürülmüş (gövde dönüşümü), silindirin alt ve üst çemberi üst üstedir."
        );
        var region = new Sat(0, x + 3, y + 14);
        region.Rectangle(0, 0, 12, 8, 0);
        region.Circle(6, 4, 0, 2);
        m.Modeler("KATI", "REGION", region.ToString());
        s.Label(x + 3, y + 12.6, "bölge: delikli dikdörtgen");
        var box = new Sat(30, x + 27, y + 13);
        box.Rectangle(0, 0, 7, 5, 0);
        box.Rectangle(0, 0, 7, 5, 4);
        foreach (var (cx, cy) in new[] { (0.0, 0.0), (7.0, 0.0), (7.0, 5.0), (0.0, 5.0) })
        {
            box.Line(cx, cy, 0, cx, cy, 4);
        }

        m.Modeler("KATI", "3DSOLID", box.ToString());
        s.Label(x + 22, y + 12.6, "katı: kutu, 30° döndürülmüş");
        var cylinder = new Sat(0, x + 10, y + 7.5);
        cylinder.Circle(0, 0, 0, 3);
        cylinder.Circle(0, 0, 5, 3);
        cylinder.Line(3, 0, 0, 3, 0, 5);
        m.Modeler("KATI", "3DSOLID", cylinder.ToString());
        s.Label(x + 15, y + 7.3, "katı: silindir");

        // 3. Kat planı ve kâğıt alanı düzeni
        (x, y) = s.Panel(
            "3 · KAT PLANI VE KÂĞIT ALANI DÜZENİ",
            "Çizimin altındaki \"A3 PAFTA\" sekmesi bu planı kâğıtta iki pencereyle gösterir: genel plan 1/100 ölçekte ve "
                + "MOBILYA katmanı o pencerede dondurulmuş; yatak odası detayı 1/50 ölçekte, sekizgen sınıra kırpılmış."
        );
        var (px0, py0) = (x + 14, y + 9);
        var furniture = DrawFlat(w, m, px0, py0, revised: false, frame: false);

        // Kâğıt alanı (mm): kenarlık, antet, iki görünüm penceresi.
        w.Layer("ANTET", 7);
        w.Layer("VP", 8);
        var paper = w.Paper;
        paper.Viewport("VP", 1, 210, 148.5, 520, 360, 210, 148.5, 360);
        paper.Rectangle(new Pen("ANTET", Lineweight: 50), 10, 10, 410, 287);
        paper.Rectangle("ANTET", 290, 10, 410, 52);
        paper.Line("ANTET", 290, 38, 410, 38);
        paper.Line("ANTET", 290, 24, 410, 24);
        paper.Text("ANTET", 295, 42.5, 5, "DXF GÖRÜNTÜLEYİCİ ÖRNEK PAFTA");
        paper.Text("ANTET", 295, 29, 3.5, "Kat planı ve yatak odası detayı");
        paper.Text("ANTET", 295, 15, 3, "Genel plan 1/100 · Detay 1/50");
        paper.Text("ANTET", 40, 240, 4, "GENEL PLAN 1/100 (MOBILYA bu pencerede dondurulmuş)");
        paper.Text("ANTET", 285, 240, 4, "DETAY 1/50");
        // Genel plan: 170 × 140 mm pencere, 14 m görünüm yüksekliği → 1 m = 10 mm (1/100).
        paper.Viewport("VP", 2, 125, 160, 170, 140, px0 + 6, py0 + 3.2, 14, frozen: furniture);
        // Detay: sekizgen sınır; 110 mm pencere, 5,5 m görünüm → 1 m = 20 mm (1/50).
        var octagon = Enumerable
            .Range(0, 8)
            .Select(i =>
                (Vertex)(340 + 55 * Math.Cos((i + 0.5) * Math.PI / 4), 150 + 55 * Math.Sin((i + 0.5) * Math.PI / 4))
            )
            .ToArray();
        var clip = paper.Polyline("VP", true, octagon);
        paper.Viewport("VP", 3, 340, 150, 110, 110, px0 + 9, py0 + 2.6, 5.5, clip: clip);
        w.Layout("Model", DxfWriter.ModelSpaceRecord, 0);
        w.Layout("A3 PAFTA", DxfWriter.PaperSpaceRecord, 1, 420, 297, 10);
        return s.Finish();
    }

    /// <summary>
    /// ACIS 7 (AutoCAD 2004–2010) SAT metni: gövde, dönüşüm (z ekseni çevresinde döndürme ve öteleme), kabuk ve yüz;
    /// ardından kenarlar. Doğru kenar: köşeler, doğru eğrisi ve noktalar; tam çember: tek köşe ve elips eğrisi. Kayıtlar
    /// sırayla numaralanır ve birbirini "$numara" ile anar.
    /// </summary>
    private sealed class Sat
    {
        private readonly List<string> _records = [];

        public Sat(double angle, double x, double y)
        {
            var a = angle * Math.PI / 180;
            var (c, s) = (Math.Cos(a), Math.Sin(a));
            _records.Add("body $-1 -1 $-1 $1 $-1 $2 #");
            _records.Add("lump $-1 -1 $-1 $-1 $3 $0 #");
            _records.Add(
                $"transform $-1 -1 {N(c)} {N(s)} 0 {N(-s)} {N(c)} 0 0 0 1 {N(x)} {N(y)} 0 1 {(angle == 0 ? "no_rotate" : "rotate")} no_reflect no_shear #"
            );
            _records.Add("shell $-1 -1 $-1 $-1 $-1 $-1 $-1 $1 #");
            _records.Add("face $-1 -1 $-1 $-1 $-1 $3 $-1 $-1 forward double out #");
        }

        private static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        public void Line(double x1, double y1, double z1, double x2, double y2, double z2)
        {
            var e = _records.Count;
            var (dx, dy, dz) = (x2 - x1, y2 - y1, z2 - z1);
            var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            _records.Add($"edge $-1 -1 $-1 ${e + 1} 0 ${e + 2} {N(length)} $-1 ${e + 3} forward @7 unknown #");
            _records.Add($"vertex $-1 -1 $-1 ${e} ${e + 4} #");
            _records.Add($"vertex $-1 -1 $-1 ${e} ${e + 5} #");
            _records.Add(
                $"straight-curve $-1 -1 $-1 {N(x1)} {N(y1)} {N(z1)} {N(dx / length)} {N(dy / length)} {N(dz / length)} I I #"
            );
            _records.Add($"point $-1 -1 $-1 {N(x1)} {N(y1)} {N(z1)} #");
            _records.Add($"point $-1 -1 $-1 {N(x2)} {N(y2)} {N(z2)} #");
        }

        public void Rectangle(double x1, double y1, double x2, double y2, double z)
        {
            Line(x1, y1, z, x2, y1, z);
            Line(x2, y1, z, x2, y2, z);
            Line(x2, y2, z, x1, y2, z);
            Line(x1, y2, z, x1, y1, z);
        }

        public void Circle(double x, double y, double z, double r)
        {
            var e = _records.Count;
            _records.Add($"edge $-1 -1 $-1 ${e + 1} 0 ${e + 1} 6.2831853071795862 $-1 ${e + 2} forward @7 unknown #");
            _records.Add($"vertex $-1 -1 $-1 ${e} ${e + 3} #");
            _records.Add($"ellipse-curve $-1 -1 $-1 {N(x)} {N(y)} {N(z)} 0 0 1 {N(r)} 0 0 1 I I #");
            _records.Add($"point $-1 -1 $-1 {N(x + r)} {N(y)} {N(z)} #");
        }

        public override string ToString()
        {
            var sb = new StringBuilder()
                .Append("21800 0 1 0\n")
                .Append("@33 Autodesk AutoCAD Version 24.0 @17 ASM 218.0.0.1500 NT @24 Tue Jul 06 10:10:52 2010\n")
                .Append("1 9.9999999999999995e-07 1e-10\n");
            foreach (var r in _records)
            {
                sb.Append(r).Append('\n');
            }

            return sb.Append("End-of-ASM-data").ToString();
        }
    }
}
