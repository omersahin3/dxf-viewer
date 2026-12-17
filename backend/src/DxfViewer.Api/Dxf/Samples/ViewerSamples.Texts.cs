namespace DxfViewer.Api.Dxf;

public static partial class ViewerSamples
{
    /// <summary>Yazılar: yazı tipleri, genişlik çarpanı, ters/baş aşağı yazı, bağlantı noktaları, biçim kodları, paragraflar.</summary>
    private static SampleDrawing Texts()
    {
        var s = new Sheet();
        var w = s.W;
        var m = s.M;
        w.Layer("YAZI", 7);
        w.Layer("ISARET", 1);
        // TrueType stillerinde aile adı ACAD genişletilmiş verisindedir; "TIMES" stilinde bilerek yanlış yazılmıştır.
        w.Style("TIMES", "times.ttf", "Times NewRoman");
        w.Style("KALIN", "timesbd.ttf");
        w.Style("SIMPLEX", "simplex.shx");
        w.Style("ROMANS", "romans.shx");
        w.Style("DAR", "arial.ttf", "Arial", width: 0.7);

        // 1. Yazı tipleri
        var (x, y) = s.Panel(
            "1 · YAZI TİPLERİ VE EŞLEME",
            "Stilin aile adı, kalın/italik bayrakları ya da yazı tipi dosyası okunur. Yanlış yazılmış aile adları en yakın "
                + "yazı tipine düzeltilir (Times NewRoman, Calibry). SHX çizgi yazı tipleri sunucudaki dosyadan, yoksa yedeğiyle çizilir."
        );
        m.Text("YAZI", x + 2, y + 23, 1.0, "Arial (Standard stili): Çağdaş ışık, öğütülmüş şeker", "Standard");
        m.Text("YAZI", x + 2, y + 20.4, 1.0, "Times New Roman: stilde \"Times NewRoman\" yazılmış", "TIMES");
        m.Text("YAZI", x + 2, y + 17.8, 1.0, "Kalın Times: stilde yalnızca timesbd.ttf dosyası var", "KALIN");
        m.Text("YAZI", x + 2, y + 15.2, 1.0, "SHX çizgi yazı tipi: simplex.shx", "SIMPLEX");
        m.Text("YAZI", x + 2, y + 12.6, 1.0, "SHX çizgi yazı tipi: romans.shx", "ROMANS");
        m.MText(
            "YAZI",
            x + 2,
            y + 10.9,
            1.0,
            @"{\fCalibry|b0|i0|c162|p34;Calibri: MTEXT kodunda ""Calibry"" yazılmış}"
        );
        m.MText("YAZI", x + 2, y + 8.3, 1.0, @"{\fArial|b1|i1|c162|p34;Kalın ve italik: f kodunun b1, i1 bayrakları}");
        m.MText("YAZI", x + 2, y + 5.7, 1.0, @"{\fCourier New|b0|i0|c162|p49;Courier New: eşit aralıklı yazı}");

        // 2. Genişlik çarpanı
        (x, y) = s.Panel(
            "2 · GENİŞLİK ÇARPANI",
            "TEXT kendi genişlik çarpanını (41) taşır; MTEXT stilin çarpanını kullanır, W koduyla değiştirir. Eşit olmayan "
                + "ölçekli bloktaki yazı da uzar."
        );
        var row = y + 23.5;
        foreach (var factor in new[] { 0.5, 0.75, 1.0, 1.5, 2.0 })
        {
            m.Text("YAZI", x + 2, row, 1.2, "KAT HOLÜ", widthFactor: factor);
            s.Label(x + 27, row + 0.3, "genişlik × " + DxfWriter.F(factor).Replace('.', ','));
            row -= 2.3;
        }
        m.MText("YAZI", x + 2, y + 11.6, 1.0, @"{\W0.6;MTEXT, W kodu 0,6:} {\W1.4;W kodu 1,4}");
        m.Text("YAZI", x + 2, y + 8.6, 1.0, "DAR stili: stilin çarpanı 0,7", "DAR", widthFactor: 0.7);
        var stretched = w.Block("UZAYAN");
        stretched.Text("0", 0, 0, 1.0, "BLOKTAKİ YAZI");
        m.Insert("YAZI", "UZAYAN", x + 2, y + 5.4, 1.8, 1);
        s.Label(x + 27, y + 5.7, "blok 1,8 × 1 ölçekli");

        // 3. Ters ve baş aşağı yazılar
        (x, y) = s.Panel(
            "3 · TERS VE BAŞ AŞAĞI YAZILAR",
            "TEXT'in oluşturma bayrakları (71): 2 ters, 4 baş aşağı, ikisi birden 180° döndürülmüş düz yazı. Aynalanmış "
                + "bloktaki yazı AutoCAD'deki gibi aynalı görünür. Kırmızı artı yazının ekleme noktasıdır."
        );
        void Flagged(double px, double py, int flags, string label)
        {
            Cross(m, px, py);
            m.Text("YAZI", px, py, 1.6, "BALKON", flags: flags);
            s.Label(px - 4, py - 2.6, label);
        }
        Flagged(x + 10, y + 20.5, 0, "normal");
        Flagged(x + 30, y + 20.5, 2, "ters (71 = 2)");
        Flagged(x + 10, y + 13.5, 4, "baş aşağı (71 = 4)");
        Flagged(x + 30, y + 13.5, 6, "ikisi birden (71 = 6)");
        var north = w.Block("YON");
        north.Polyline("0", false, (0, 0), (0, 3));
        north.Solid("0", (-0.4, 2.2), (0.4, 2.2), (0, 3.2));
        north.Text("0", 0.6, 0.2, 0.9, "KUZEY");
        m.Insert("YAZI", "YON", x + 8, y + 5);
        s.Label(x + 4, y + 4.2, "blok");
        m.Insert("YAZI", "YON", x + 28, y + 5, -1);
        s.Label(x + 24, y + 4.2, "aynalanmış blok (X ölçeği -1)");

        // 4. Bağlantı noktaları
        (x, y) = s.Panel(
            "4 · MTEXT BAĞLANTI NOKTALARI",
            "MTEXT'in bağlantı noktası (71) yazının ekleme noktasına göre nereye yerleşeceğini belirler: 1 sol üst … 9 sağ alt. "
                + "Kırmızı artı ekleme noktasıdır."
        );
        string[] names =
        [
            "Sol üst",
            "Orta üst",
            "Sağ üst",
            "Sol orta",
            "Orta",
            "Sağ orta",
            "Sol alt",
            "Orta alt",
            "Sağ alt",
        ];
        for (var k = 1; k <= 9; k++)
        {
            double px = x + 7 + (k - 1) % 3 * 13,
                py = y + 21.5 - (k - 1) / 3 * 7;
            Cross(m, px, py);
            m.MText("YAZI", px, py, 0.8, $@"{names[k - 1]}\P(71 = {k})", attachment: k);
        }

        // 5. Biçim kodları
        (x, y) = s.Panel(
            "5 · YAZININ ORTASINDAKİ BİÇİM KODLARI",
            "Her bölüm kendi yüksekliği, genişliği, yazı tipi, rengi ve çizgileriyle çizilir: H, W, f, C ve c (gerçek renk), "
                + "L, O, K, Q, T, A ve S (kesir, tolerans) kodları; TEXT'te alt/üst çizgi, çap, derece ve artı-eksi kısaltmaları; Unicode kodları."
        );
        string[] coded =
        [
            @"Yükseklik: {\H1.6x;büyük} ve {\H0.6x;küçük} harfler",
            @"Genişlik: {\W0.5;dar yazı} ve {\W1.8;geniş yazı}",
            @"Renk: {\C1;kırmızı} {\C3;yeşil} {\C5;mavi} {\c33023;turuncu (gerçek renk)}",
            @"Çizgiler: {\Lalt çizgili} {\Oüst çizgili} {\Küstü çizili}",
            @"Eğik ve aralıklı: {\Q15;15° eğik} {\T1.8;aralıklı}",
            @"Yazı tipi: {\fTimes New Roman|b0|i1|c162|p18;Times italik} {\fCourier New|b1|i0|c162|p49;Courier kalın}",
            @"Kesirler: 1\S1/2; \S3#4; m\S2^; 50\S+0,1^ -0,2;",
            @"Dikey hiza: {\H2x;B}{\A0;taban}{\A1;orta}{\A2;üst}",
            @"Unicode: m\U+00B2, \U+00B1 0,5, \U+2205 50",
        ];
        for (var i = 0; i < coded.Length; i++)
        {
            m.MText("YAZI", x + 2, y + 24.8 - i * 2.15, 0.8, coded[i]);
        }

        m.Text("YAZI", x + 2, y + 4.6, 0.8, "TEXT: %%uALT ÇİZGİ%%u %%oÜST ÇİZGİ%%o çap %%c50 açı 90%%d %%p0,5");

        // 6. Paragraflar ve sekmeler
        (x, y) = s.Panel(
            "6 · PARAGRAF HİZASI, GİRİNTİ VE SEKMELER",
            "Paragraf kodları (pxqc hiza, pxi ilk satır, l sol girinti, t sekme durağı) sonraki paragraflara geçer; değerler "
                + "yazı yüksekliğinin katıdır. Sekme durağı yoksa duraklar yazı yüksekliğinin 4 katı aralıklıdır."
        );
        m.Line("ISARET", x + 2, y + 25.3, x + 2, y + 16.5);
        m.Line("ISARET", x + 19, y + 25.3, x + 19, y + 16.5);
        m.MText(
            "YAZI",
            x + 2,
            y + 25,
            0.7,
            @"\pxqc;Ortalanmış paragraf: satırlar kutunun ortasına hizalanır.\P\pxqr;Sağa hizalı paragraf.\P\pxql;Sola hizalı; hiza kodu sonraki paragraflara da geçer.",
            width: 17
        );
        m.Line("ISARET", x + 21, y + 25.3, x + 21, y + 16.5);
        m.Line("ISARET", x + 38, y + 25.3, x + 38, y + 16.5);
        m.MText(
            "YAZI",
            x + 21,
            y + 25,
            0.6,
            @"\pxi-1.5,l1.5,t1.5;1.^IBirinci madde: asılı girintiyle ikinci satır metnin hizasından başlar.\P2.^Iİkinci madde.\P3.^IÜçüncü madde.",
            width: 17
        );
        m.MText(
            "YAZI",
            x + 2,
            y + 14.2,
            0.65,
            @"\pxt9,17;Mahal^IAlan (m\U+00B2)^IDöşeme\PSalon^I32,40^IParke\PMutfak^I12,15^ISeramik\PBanyo^I6,80^ISeramik"
        );
        m.MText("YAZI", x + 2, y + 7.2, 0.65, @"Varsayılan duraklar:^Ia^Ibb^Iccc^Idddd");
        m.MText("YAZI", x + 2, y + 5.4, 0.65, @"\pi3,l3;Eski biçim (p, x yok): girinti çizim birimiyle, 3 m");
        return s.Finish();
    }

    /// <summary>Ekleme noktasını gösteren küçük kırmızı artı (ISARET katmanı).</summary>
    private static void Cross(EntityList m, double x, double y, double size = 0.5)
    {
        m.Line("ISARET", x - size, y, x + size, y);
        m.Line("ISARET", x, y - size, x, y + size);
    }
}
