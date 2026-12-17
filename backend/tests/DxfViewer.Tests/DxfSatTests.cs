using System.Globalization;
using System.Text;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Tests;

/// <summary>
/// 2013 öncesi DXF'te bölge ve katıların kaydın içindeki şifreli SAT metni (AC1015–AC1024). SAT metinleri ACIS biçim
/// tanımına göre elle hazırlanır ve AutoCAD'in yaptığı gibi şifrelenir: boşluk dışındaki her karakter 159 − kod,
/// ardından DXF'in "^" kaçışı.
/// </summary>
public class DxfSatTests
{
    /// <summary>ACIS 7 / ASM biçimi (AutoCAD 2004–2010): kayıtlarda kimlik sayısı, kenarlarda parametre, gövdede dönüşüm.</summary>
    private const string Acis7 =
        "21800 0 1 0\n"
        + "@33 Autodesk AutoCAD Version 24.0 @17 ASM 218.0.0.1500 NT @24 Tue Jul 06 10:10:52 2010\n"
        + "1 9.9999999999999995e-07 1e-10\n"
        + "body $-1 -1 $-1 $1 $-1 $2 #\n"
        + "lump $-1 -1 $-1 $-1 $3 $0 #\n"
        + "transform $-1 -1 1 0 0 0 1 0 0 0 1 100 200 0 1 no_rotate no_reflect no_shear #\n"
        + "shell $-1 -1 $-1 $-1 $-1 $-1 $-1 $1 #\n"
        + "face $-1 -1 $-1 $-1 $-1 $3 $-1 $-1 forward double out #\n"
        +
        // 5: alt kenar (0,0) → (10,0)
        "edge $-1 -1 $-1 $6 0 $7 10 $-1 $8 forward @7 unknown #\n"
        + "vertex $-1 -1 $-1 $5 $9 #\n"
        + "vertex $-1 -1 $-1 $5 $10 #\n"
        + "straight-curve $-1 -1 $-1 0 0 0 1 0 0 I I #\n"
        + "point $-1 -1 $-1 0 0 0 #\n"
        + "point $-1 -1 $-1 10 0 0 #\n"
        +
        // 11: delik, tam çember: merkez (5,5), yarıçap 2
        "edge $-1 -1 $-1 $12 0 $12 6.2831853071795862 $-1 $13 forward @7 unknown #\n"
        + "vertex $-1 -1 $-1 $11 $14 #\n"
        + "ellipse-curve $-1 -1 $-1 5 5 0 0 0 1 2 0 0 1 I I #\n"
        + "point $-1 -1 $-1 7 5 0 #\n"
        +
        // 15: eğriye ters yönde çeyrek yay: (20,3) → (23,0); parametreler eksi işaretli
        "edge $-1 -1 $-1 $16 -1.5707963267948966 $17 0 $-1 $18 reversed @7 unknown #\n"
        + "vertex $-1 -1 $-1 $15 $19 #\n"
        + "vertex $-1 -1 $-1 $15 $20 #\n"
        + "ellipse-curve $-1 -1 $-1 20 0 0 0 0 1 3 0 0 1 I I #\n"
        + "point $-1 -1 $-1 20 3 0 #\n"
        + "point $-1 -1 $-1 23 0 0 #\n"
        + "End-of-ASM-data";

    /// <summary>ACIS 4 biçimi (AutoCAD 2000): kimlik sayısı yok, kenarda parametre yok; yayın açısı köşelerden bulunur.</summary>
    private const string Acis4 =
        "400 0 1 0\n"
        + "16 Autodesk AutoCAD 12 ACIS 4.00 NT 24 Wed Jan 01 00:00:00 2003\n"
        + "1 9.9999999999999995e-007 1e-010\n"
        + "body $-1 $-1 $-1 $-1 #\n"
        +
        // 1: çeyrek yay (5,0) → (0,5), eğrinin yönünde
        "edge $-1 $2 $3 $-1 $4 forward #\n"
        + "vertex $-1 $1 $5 #\n"
        + "vertex $-1 $1 $6 #\n"
        + "ellipse-curve $-1 0 0 0 0 0 1 5 0 0 1 I I #\n"
        + "point $-1 5 0 0 #\n"
        + "point $-1 0 5 0 #\n"
        +
        // 7: aynı çemberde ters yönlü kenar (0,5) → (5,0): eğrinin tersine, yine çeyrek yay
        "edge $-1 $3 $2 $-1 $4 reversed #\n"
        + "End-of-ACIS-data";

    /// <summary>AutoCAD'in DXF'e yazdığı biçim: 159 − kod (boşluk hariç), "^" ve denetim karakterleri kaçışlı.</summary>
    private static string Encrypt(string line)
    {
        var sb = new StringBuilder();
        foreach (var c in line)
        {
            var e = c == ' ' ? ' ' : (char)(159 - c);
            if (e == '^')
            {
                sb.Append("^ ");
            }
            else if (e < 32)
            {
                sb.Append('^').Append((char)(e + 64));
            }
            else
            {
                sb.Append(e);
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Kayıt: her SAT satırı 1 koduyla; uzun satırlar parçalara bölünür ve devamı 3 koduyla yazılır. Parça sınırı bilerek
    /// bir boşluğun hemen arkasına konur: değerler kırpılırsa iki alan birleşirdi.
    /// </summary>
    private static string Modeler(string type, string handle, string layer, string sat)
    {
        var sb = new StringBuilder(
            $"0\n{type}\n5\n{handle}\n100\nAcDbEntity\n8\n{layer}\n100\nAcDbModelerGeometry\n70\n1\n"
        );
        foreach (var line in sat.Split('\n'))
        {
            var encrypted = Encrypt(line);
            var cut = encrypted.Length > 40 ? encrypted.IndexOf(' ', 30) + 1 : 0;
            if (cut > 0 && cut < encrypted.Length)
            {
                sb.Append(CultureInfo.InvariantCulture, $"1\n{encrypted[..cut]}\n3\n{encrypted[cut..]}\n");
            }
            else
            {
                sb.Append(CultureInfo.InvariantCulture, $"1\n{encrypted}\n");
            }
        }
        return sb.ToString();
    }

    private static DxfDrawing Read(string entities) =>
        DxfParser.Parse(
            new MemoryStream(
                Encoding.Latin1.GetBytes(
                    "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1015\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n"
                        + entities
                        + "0\nENDSEC\n0\nEOF\n"
                )
            )
        );

    private static void Near(double expected, double actual) => Assert.Equal(expected, actual, 6);

    [Fact]
    public void Encrypted_text_is_decoded_back_to_sat()
    {
        // "A" şifrelenince "^" olur ve DXF'te "^ " yazılır; çözülünce yine "A".
        Assert.Contains("^ ", Encrypt("End-of-ASM-data"));
        Assert.Equal(Acis7, DxfAcis.SatText(Acis7.Split('\n').Select(l => (1, Encrypt(l)))));
        // Şifresiz yazan programların metni olduğu gibi alınır.
        Assert.Equal("400 0 1 0\nbody $-1 #", DxfAcis.SatText([(1, "400 0 1 0"), (1, "body $-1 #")]));
        Assert.Null(DxfAcis.SatText([]));
    }

    [Fact]
    public void Acis7_region_edges_are_read_with_body_transform()
    {
        var c = Read(Modeler("REGION", "2A", "BOLGE", Acis7));
        var edges = c.Entities.Where(v => v.Layer == "BOLGE").ToList();
        Assert.Equal(3, edges.Count);
        Assert.Equal(0, c.UnsupportedEntityCount);

        // Doğru kenar, gövdenin ötelemesiyle (100, 200).
        var line = edges.Single(v => v.Type == "LINE");
        Assert.Equal([new Point(100, 200), new Point(110, 200)], line.Points);

        // Delik: merkezi (105, 205), yarıçapı 2 olan tam çember.
        var circle = edges.Where(v => v.Type == "ELLIPSE").MaxBy(v => v.Points.Count)!;
        Assert.All(circle.Points, p => Near(2, Math.Sqrt((p.X - 105) * (p.X - 105) + (p.Y - 205) * (p.Y - 205))));
        Assert.Equal(circle.Points[0], circle.Points[^1]);
        Assert.Contains(circle.Points, p => Math.Abs(p.X - 103) < 0.05 && Math.Abs(p.Y - 205) < 0.05); // karşı yanı

        // Ters yönlü çeyrek yay (120,203) → (123,200), merkez (120,200) çevresinde.
        var arc = edges.Where(v => v.Type == "ELLIPSE").MinBy(v => v.Points.Count)!;
        Assert.Equal(new Point(120, 203), arc.Points[0]);
        Assert.Equal(new Point(123, 200), arc.Points[^1]);
        Assert.All(arc.Points, p => Near(3, Math.Sqrt((p.X - 120) * (p.X - 120) + (p.Y - 200) * (p.Y - 200))));
        Assert.All(arc.Points, p => Assert.True(p.X >= 120 - 1e-9 && p.Y >= 200 - 1e-9)); // birinci çeyrekte kalır
    }

    [Fact]
    public void Acis4_solid_without_ids_and_edge_parameters_is_read()
    {
        var c = Read(Modeler("3DSOLID", "2B", "KATI", Acis4));
        var arcs = c.Entities.Where(v => v.Layer == "KATI").ToList();
        Assert.Equal(2, arcs.Count);
        // İleri yönlü kenar (5,0) → (0,5): saat yönünün tersine çeyrek yay.
        Assert.Equal(new Point(5, 0), arcs[0].Points[0]);
        Assert.Equal(new Point(0, 5), arcs[0].Points[^1]);
        // Ters yönlü kenar (0,5) → (5,0): aynı çeyrek, tersinden (tam çember değil).
        Assert.Equal(new Point(0, 5), arcs[1].Points[0]);
        Assert.Equal(new Point(5, 0), arcs[1].Points[^1]);
        foreach (var arc in arcs)
        {
            Assert.All(arc.Points, p =>
            {
                Near(5, Math.Sqrt(p.X * p.X + p.Y * p.Y));
                Assert.True(p.X >= -1e-9 && p.Y >= -1e-9);
            });
        }
    }

    [Fact]
    public void Unreadable_sat_leaves_the_object_unsupported_and_cache_keeps_edges()
    {
        var c = Read(Modeler("REGION", "2C", "BOZUK", "bu bir sat degil") + Modeler("REGION", "2D", "BOLGE", Acis7));
        Assert.Equal(1, c.UnsupportedEntityCount);
        Assert.DoesNotContain(c.Entities, v => v.Layer == "BOZUK");

        var stream = new MemoryStream();
        DxfBinary.Write(c, stream);
        stream.Position = 0;
        Assert.Equal(3, DxfBinary.Read(stream)!.Entities.Count(v => v.Layer == "BOLGE"));
    }
}
