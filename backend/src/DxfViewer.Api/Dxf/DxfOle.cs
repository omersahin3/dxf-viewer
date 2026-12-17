using System.Buffers.Binary;
using System.Text;

namespace DxfViewer.Api.Dxf;

/// <summary>
/// OLE nesnesinin (OLE2FRAME: AutoCAD'e yapıştırılmış Excel tablosu, Word belgesi…) önizleme resmi. AutoCAD nesneyi
/// kaynak uygulamayı açmadan, kaydın ikili verisindeki OLE bileşik belgesinin (CFB) "\x02OlePres000" akışında duran
/// resimle çizer. Resim Windows meta dosyasıdır (WMF): GDI komutları. Dolgular, çizgiler ve yazılar çizim varlıklarına
/// çevrilip nesnenin çerçevesine yerleştirilir. Renkler sabittir (<see cref="DxfColor.Fixed"/>): AutoCAD'deki gibi beyaz
/// zeminde, koyu temada da ters çevrilmeden gösterilir. Resmin içindeki bit eşlemler (fotoğraf, logo) çizilmez.
/// </summary>
internal static class DxfOle
{
    static DxfOle() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static ReadOnlySpan<byte> CfbSignature => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>
    /// Önizlemenin varlıkları: önce çerçeveyi kaplayan beyaz zemin, ardından resmin dolguları, çizgileri ve yazıları,
    /// resimdeki sırayla. Köşeler dünya koordinatıdır (sol üst, sağ üst, sol alt); <paramref name="fontName"/> yazı tipi
    /// adını çizimdeki gibi düzeltir. Belgede okunabilir WMF önizleme yoksa ya da resim boşsa null.
    /// </summary>
    public static List<DxfEntity>? Picture(
        byte[] data,
        Point upperLeft,
        Point upperRight,
        Point lowerLeft,
        string layer,
        Func<string, string?> fontName
    )
    {
        var start = data.AsSpan(0, Math.Min(data.Length, 4096)).IndexOf(CfbSignature);
        if (start < 0)
        {
            return null;
        }

        var presentation = CfbStream(data.AsSpan(start).ToArray(), "\u0002OlePres000");
        if (presentation is null || Metafile(presentation) is not { } wmf)
        {
            return null;
        }

        var shapes = Play(wmf, out var bounds);
        return shapes.Count == 0 ? null : Entities(shapes, bounds, upperLeft, upperRight, lowerLeft, layer, fontName);
    }

    // ---- Bileşik belge (Compound File Binary, MS-CFB) ----

    /// <summary>
    /// Bileşik belgedeki adı verilen akış; yoksa ya da belge bozuksa null. Belge 512 ya da 4096 baytlık sektörlerdir:
    /// sektör zincirleri FAT'ta, FAT'ın sektörleri başlıkta ve DIFAT zincirinde; kesme boyundan (4096) küçük akışlar
    /// kök girdisinin mini akışında 64 baytlık parçalar hâlinde, zincirleri mini FAT'tadır.
    /// </summary>
    internal static byte[]? CfbStream(byte[] file, string name)
    {
        if (file.Length < 512 || !file.AsSpan(0, 8).SequenceEqual(CfbSignature))
        {
            return null;
        }

        int shift = U16(file, 30),
            miniShift = U16(file, 32);
        if (shift is not (9 or 12) || miniShift is < 1 or >= 9)
        {
            return null;
        }

        int size = 1 << shift,
            miniSize = 1 << miniShift;

        var fatCount = U32(file, 44);
        var fatSectors = new List<uint>();
        for (var i = 0; i < 109 && fatSectors.Count < fatCount; i++)
        {
            fatSectors.Add(U32(file, 76 + 4 * i));
        }

        var difat = U32(file, 68);
        for (uint n = 0; n < U32(file, 72) && fatSectors.Count < fatCount && SectorOffset(difat) is { } o; n++)
        {
            for (var i = 0; i < size / 4 - 1 && fatSectors.Count < fatCount; i++)
            {
                fatSectors.Add(U32(file, o + 4 * i));
            }

            difat = U32(file, o + size - 4);
        }
        var fat = new List<uint>();
        foreach (var sector in fatSectors)
        {
            if (SectorOffset(sector) is not { } o)
            {
                break;
            }

            for (var i = 0; i < size / 4; i++)
            {
                fat.Add(U32(file, o + 4 * i));
            }
        }

        var directory = Chain(file, size, size, fat, U32(file, 48), long.MaxValue);
        if (directory.Length < 128 || directory[66] != 5)
        {
            return null;
        }

        var miniStream = Chain(file, size, size, fat, U32(directory, 116), U32(directory, 120));
        var miniFat = Table(Chain(file, size, size, fat, U32(file, 60), (long)U32(file, 64) * size));
        var cutoff = U32(file, 56);
        for (var k = 0; k + 128 <= directory.Length; k += 128)
        {
            if (directory[k + 66] != 2)
            {
                continue; // akış
            }

            var nameLength = Math.Min((int)U16(directory, k + 64), 64);
            if (nameLength < 2 || Encoding.Unicode.GetString(directory, k, nameLength - 2) != name)
            {
                continue;
            }

            var (first, length) = (U32(directory, k + 116), U32(directory, k + 120));
            return length < cutoff
                ? Chain(miniStream, 0, miniSize, miniFat, first, length)
                : Chain(file, size, size, fat, first, length);
        }
        return null;

        int? SectorOffset(uint sector)
        {
            var o = ((long)sector + 1) * size;
            return o + size <= file.Length ? (int)o : null;
        }
    }

    /// <summary>
    /// Zincirdeki parçaları sırayla birleştirir (en çok <paramref name="length"/> bayt): <paramref name="origin"/> 0.
    /// parçanın konumu, <paramref name="unit"/> parça boyu. Zincir sonu ve döngü korumalıdır.
    /// </summary>
    private static byte[] Chain(byte[] source, int origin, int unit, List<uint> table, uint first, long length)
    {
        using var result = new MemoryStream();
        var steps = 0;
        for (var s = first; s < table.Count && result.Length < length && steps++ < table.Count; s = table[(int)s])
        {
            var o = origin + (long)s * unit;
            if (o >= source.Length)
            {
                break;
            }

            result.Write(source, (int)o, (int)Math.Min(unit, source.Length - o));
        }
        var bytes = result.ToArray();
        return bytes.Length > length ? bytes[..(int)length] : bytes;
    }

    private static List<uint> Table(byte[] bytes)
    {
        var table = new List<uint>(bytes.Length / 4);
        for (var i = 0; i + 4 <= bytes.Length; i += 4)
        {
            table.Add(U32(bytes, i));
        }

        return table;
    }

    /// <summary>
    /// OLE sunum akışındaki (MS-OLEDS OLEPresentationStream) resim, WMF ise: pano biçimi, hedef aygıt, görünüş, boyut
    /// ve veri. Biçim 3 (CF_METAFILEPICT) ya da 14 (CF_ENHMETAFILE) olabilir; EMF de akışa WMF'e çevrilmiş olarak yazılır.
    /// Başında yerleştirilebilir (placeable) başlık olabilir.
    /// </summary>
    private static byte[]? Metafile(byte[] s)
    {
        long o = 0;
        var marker = U32(s, 0);
        o += 4;
        if (marker is 0xFFFFFFFF or 0xFFFFFFFE)
        {
            o += 4; // pano biçimi numarası
        }
        else
        {
            o += marker; // kayıtlı biçimin adı (ANSI); 0 ise biçim yok
        }

        if (o + 4 > s.Length)
        {
            return null;
        }

        var device = U32(s, (int)o);
        o += 4 + (device >= 4 ? device - 4 : 0);
        o += 6 * 4; // görünüş, lindex, advf, ayrılmış, genişlik, yükseklik
        if (o + 4 > s.Length)
        {
            return null;
        }

        var length = U32(s, (int)o);
        o += 4;
        if (length > s.Length - o || length < 18)
        {
            return null;
        }

        var data = s.AsSpan((int)o, (int)length);
        var header = data.Length >= 22 && U32(data, 0) == 0x9AC6CDD7 ? 22 : 0;
        if (data.Length < header + 18 || U16(data, header) is not (1 or 2) || U16(data, header + 2) != 9)
        {
            return null;
        }

        return data.ToArray();
    }

    // ---- Windows meta dosyası (MS-WMF) ----

    /// <summary>Mantıksal koordinatlarda dikdörtgen (X0 ≤ X1, Y0 ≤ Y1).</summary>
    private readonly record struct Box(double X0, double Y0, double X1, double Y1)
    {
        public static Box Of(double xa, double ya, double xb, double yb) =>
            new(Math.Min(xa, xb), Math.Min(ya, yb), Math.Max(xa, xb), Math.Max(ya, yb));

        public Box Intersect(Box b) =>
            new(Math.Max(X0, b.X0), Math.Max(Y0, b.Y0), Math.Min(X1, b.X1), Math.Min(Y1, b.Y1));

        public bool IsEmpty => X1 <= X0 || Y1 <= Y0;
    }

    /// <summary>
    /// Pencere (SETWINDOWORG/EXT): resmin çerçevesine eşlenen mantıksal dikdörtgenin köşesi ve boyu (eksi boy ekseni
    /// ters çevirir). Boyu 0 ise tanımlanmamıştır (bkz. <see cref="Entities"/>).
    /// </summary>
    private readonly record struct Window(double X, double Y, double Width, double Height)
    {
        public bool IsSet => Width != 0 && Height != 0;
        public Box Box => Box.Of(X, Y, X + Width, Y + Height);
    }

    private sealed record Pen(int Style, double Width, int Rgb);

    /// <summary>Fırça: 0 düz, 1 boş, 2 taralı, 3 desenli (taralı ve desenli dolgular çizilmez).</summary>
    private sealed record Brush(int Style, int Rgb);

    /// <summary>Yazı tipi: yükseklik (eksiyse harf, artıysa hücre yüksekliği), yön açısı (derece), kalınlık, karakter kümesi.</summary>
    private sealed record Font(
        double Height,
        double Escapement,
        int Weight,
        bool Italic,
        bool Underline,
        bool Strike,
        int Charset,
        string Face
    );

    /// <summary>Çizilen şekil, çizildiği andaki pencere ve kırpma dikdörtgeniyle (mantıksal koordinat).</summary>
    private abstract record Shape(Window Window, Box? Clip);

    private sealed record Fill(Window Window, Box? Clip, List<(double X, double Y)[]> Rings, int Rgb)
        : Shape(Window, Clip);

    private sealed record Stroke(Window Window, Box? Clip, (double X, double Y)[] Points, int Rgb, double Width)
        : Shape(Window, Clip);

    /// <summary>Yazı: başvuru noktası, hizası (TA_ bayrakları) ve yazı tipi.</summary>
    private sealed record Label(
        Window Window,
        Box? Clip,
        double X,
        double Y,
        string Text,
        Font Font,
        int Rgb,
        int Align
    ) : Shape(Window, Clip);

    /// <summary>GDI çizim durumu (SAVEDC/RESTOREDC ile saklanır).</summary>
    private sealed class Dc
    {
        public Pen Pen = new(0, 0, 0);
        public Brush Brush = new(0, 0xFFFFFF);
        public Font Font = new(0, 0, 400, false, false, false, 1, "");
        public int TextRgb,
            BackRgb = 0xFFFFFF,
            Align;
        public double OrgX,
            OrgY,
            ExtX,
            ExtY,
            X,
            Y;
        public Box? Clip;

        public Window Window => new(OrgX, OrgY, ExtX, ExtY);

        public Dc Copy() => (Dc)MemberwiseClone();
    }

    /// <summary>Kaydın parametreleri: 16 bitlik sözcükler (kayıttaki sırayla; GDI çağrısındakinin tersidir).</summary>
    private readonly struct Args(byte[] m, int start, int length)
    {
        public short S(int word) =>
            2 * word + 2 <= length ? BinaryPrimitives.ReadInt16LittleEndian(m.AsSpan(start + 2 * word)) : (short)0;

        public ushort U(int word) => (ushort)S(word);

        public uint L(int word) =>
            2 * word + 4 <= length ? BinaryPrimitives.ReadUInt32LittleEndian(m.AsSpan(start + 2 * word)) : 0;

        public byte B(int offset) => offset < length ? m[start + offset] : (byte)0;

        public int Start => start;
        public int Length => length;
    }

    private static readonly object UnknownObject = new();

    /// <summary>
    /// WMF kayıtlarını oynatır: çizim durumunu (kalem, fırça, yazı tipi, renkler, pencere, kırpma) izler, dolguları,
    /// çizgileri ve yazıları mantıksal koordinatlarıyla toplar. <paramref name="placeable"/> yerleştirilebilir başlıktaki
    /// sınırlardır (yoksa null).
    /// </summary>
    private static List<Shape> Play(byte[] m, out Box? placeable)
    {
        var o = 0;
        placeable = null;
        if (U32(m, 0) == 0x9AC6CDD7)
        {
            placeable = Box.Of(I16(m, 6), I16(m, 8), I16(m, 10), I16(m, 12));
            o = 22;
        }
        o += 2 * U16(m, o + 2); // META_HEADER (9 sözcük)

        var shapes = new List<Shape>();
        var objects = new List<object?>();
        var saved = new List<Dc>();
        var dc = new Dc();
        while (o + 6 <= m.Length)
        {
            var words = U32(m, o);
            var function = U16(m, o + 4);
            if (function == 0 || words < 3 || words > (m.Length - o) / 2)
            {
                break;
            }

            var a = new Args(m, o + 6, (int)words * 2 - 6);
            o += (int)words * 2;
            switch (function)
            {
                case 0x001E:
                    saved.Add(dc.Copy());
                    break; // SAVEDC
                case 0x0127: // RESTOREDC: eksiyse son saklananlardan geriye, artıysa baştan sıra
                {
                    var k = a.S(0);
                    var index = k < 0 ? saved.Count + k : k - 1;
                    if (index >= 0 && index < saved.Count)
                    {
                        dc = saved[index];
                        saved.RemoveRange(index, saved.Count - index);
                    }
                    break;
                }
                case 0x020B:
                    (dc.OrgY, dc.OrgX) = (a.S(0), a.S(1));
                    break; // SETWINDOWORG
                case 0x020C:
                    (dc.ExtY, dc.ExtX) = (a.S(0), a.S(1));
                    break; // SETWINDOWEXT
                case 0x020F:
                    (dc.OrgY, dc.OrgX) = (dc.OrgY + a.S(0), dc.OrgX + a.S(1));
                    break; // OFFSETWINDOWORG
                case 0x0410: // SCALEWINDOWEXT: y payda, y pay, x payda, x pay
                    if (a.S(0) != 0 && a.S(2) != 0)
                    {
                        (dc.ExtY, dc.ExtX) = (dc.ExtY * a.S(1) / a.S(0), dc.ExtX * a.S(3) / a.S(2));
                    }

                    break;
                case 0x0209:
                    dc.TextRgb = Rgb(a.L(0));
                    break; // SETTEXTCOLOR
                case 0x0201:
                    dc.BackRgb = Rgb(a.L(0));
                    break; // SETBKCOLOR
                case 0x012E:
                    dc.Align = a.U(0);
                    break; // SETTEXTALIGN
                case 0x02FA:
                    Create(objects, new Pen(a.U(0), a.S(1), Rgb(a.L(3))));
                    break; // CREATEPENINDIRECT
                case 0x02FC:
                    Create(objects, new Brush(a.U(0), Rgb(a.L(1))));
                    break; // CREATEBRUSHINDIRECT
                case 0x02FB: // CREATEFONTINDIRECT: yükseklik, genişlik, yön, eğim, kalınlık, italik, alt çizgi, üstü çizili, küme, …, ad
                {
                    var face =
                        a.Length > 18 ? Encoding.Latin1.GetString(m, a.Start + 18, Math.Min(32, a.Length - 18)) : "";
                    if (face.IndexOf('\0') is >= 0 and var end)
                    {
                        face = face[..end];
                    }

                    Create(
                        objects,
                        new Font(
                            a.S(0),
                            a.S(2) / 10.0,
                            a.S(4),
                            a.B(10) != 0,
                            a.B(11) != 0,
                            a.B(12) != 0,
                            a.B(13),
                            face.Trim()
                        )
                    );
                    break;
                }
                case 0x0142 or 0x01F9:
                    Create(objects, new Brush(3, 0));
                    break; // desenli fırçalar
                case 0x00F7 or 0x06FF:
                    Create(objects, UnknownObject);
                    break; // palet, bölge
                case 0x012D: // SELECTOBJECT
                    switch (a.U(0) < objects.Count ? objects[a.U(0)] : null)
                    {
                        case Pen pen:
                            dc.Pen = pen;
                            break;
                        case Brush brush:
                            dc.Brush = brush;
                            break;
                        case Font font:
                            dc.Font = font;
                            break;
                    }
                    break;
                case 0x01F0:
                    if (a.U(0) < objects.Count)
                    {
                        objects[a.U(0)] = null;
                    }
                    break; // DELETEOBJECT
                case 0x0416: // INTERSECTCLIPRECT: alt, sağ, üst, sol
                {
                    var box = Box.Of(a.S(3), a.S(2), a.S(1), a.S(0));
                    dc.Clip = dc.Clip is { } clip ? clip.Intersect(box) : box;
                    break;
                }
                case 0x012C:
                    dc.Clip = null;
                    break; // SELECTCLIPREGION: bölgeler okunmaz, kırpma kalkar
                case 0x0214:
                    (dc.Y, dc.X) = (a.S(0), a.S(1));
                    break; // MOVETO
                case 0x0213: // LINETO
                {
                    (double X, double Y) to = (a.S(1), a.S(0));
                    Line(shapes, dc, [(dc.X, dc.Y), to]);
                    (dc.X, dc.Y) = to;
                    break;
                }
                case 0x0325:
                    Line(shapes, dc, Points(a, 1, a.S(0)));
                    break; // POLYLINE: sayı, noktalar
                case 0x0324:
                    Polygons(shapes, dc, [Points(a, 1, a.S(0))]);
                    break; // POLYGON
                case 0x0538: // POLYPOLYGON: çokgen sayısı, nokta sayıları, noktalar
                {
                    var count = a.U(0);
                    var rings = new List<(double X, double Y)[]>();
                    var at = 1 + count;
                    for (var i = 0; i < count; i++)
                    {
                        rings.Add(Points(a, at, a.U(1 + i)));
                        at += 2 * a.U(1 + i);
                    }
                    Polygons(shapes, dc, rings);
                    break;
                }
                case 0x041B:
                    Polygons(shapes, dc, [Rect(a.S(3), a.S(2), a.S(1), a.S(0))]);
                    break; // RECTANGLE: alt, sağ, üst, sol
                case 0x061C:
                    Polygons(shapes, dc, [Rect(a.S(5), a.S(4), a.S(3), a.S(2))]);
                    break; // ROUNDRECT (köşeler düz)
                case 0x0418:
                    Polygons(shapes, dc, [Ellipse(a.S(3), a.S(2), a.S(1), a.S(0))]);
                    break; // ELLIPSE
                case 0x061D:
                    Blt(shapes, dc, a.L(0), a.S(5), a.S(4), a.S(3), a.S(2));
                    break; // PATBLT: işlem, h, w, y, x
                // Kaynak bit eşlemi olmayan blok aktarımları fırçayla dolgudur; bit eşlemli olanlar (resimler) çizilmez.
                case 0x0940 when words == 12:
                    Blt(shapes, dc, a.L(0), a.S(8), a.S(7), a.S(6), a.S(5));
                    break; // DIBBITBLT
                case 0x0B41 when words == 14:
                    Blt(shapes, dc, a.L(0), a.S(10), a.S(9), a.S(8), a.S(7));
                    break; // DIBSTRETCHBLT
                case 0x0A32: // EXTTEXTOUT: y, x, uzunluk, seçenekler, [dikdörtgen], metin, [aralıklar]
                {
                    var (length, options, at) = (a.U(2), a.U(3), 8);
                    if ((options & 6) != 0)
                    {
                        // ETO_OPAQUE: dikdörtgen önce zemin rengiyle doldurulur (sol, üst, sağ, alt).
                        if ((options & 2) != 0)
                        {
                            shapes.Add(
                                new Fill(dc.Window, dc.Clip, [Rect(a.S(4), a.S(5), a.S(6), a.S(7))], dc.BackRgb)
                            );
                        }

                        at += 8;
                    }
                    Text(shapes, dc, a.S(1), a.S(0), m, a.Start + at, Math.Min(length, a.Length - at));
                    break;
                }
                case 0x0521: // TEXTOUT: uzunluk, metin (çift uzunluğa tamamlanmış), y, x
                {
                    var length = a.U(0);
                    var after = 1 + (length + 1) / 2;
                    Text(shapes, dc, a.S(after + 1), a.S(after), m, a.Start + 2, Math.Min(length, a.Length - 2));
                    break;
                }
            }
        }
        return shapes;
    }

    /// <summary>Yeni GDI nesnesi nesne tablosunun ilk boş yerine girer (silinenlerin yeri yeniden kullanılır).</summary>
    private static void Create(List<object?> objects, object value)
    {
        var free = objects.IndexOf(null);
        if (free >= 0)
        {
            objects[free] = value;
        }
        else
        {
            objects.Add(value);
        }
    }

    /// <summary>COLORREF (0x00BBGGRR) → 0xRRGGBB. Palet dizinli renkler (üst bayt 1) siyah sayılır.</summary>
    private static int Rgb(uint colorRef) =>
        colorRef >> 24 == 1 ? 0 : (int)((colorRef & 0xFF) << 16 | (colorRef & 0xFF00) | (colorRef >> 16 & 0xFF));

    private static (double X, double Y)[] Points(Args a, int word, int count)
    {
        var points = new (double X, double Y)[Math.Max(0, Math.Min(count, (a.Length / 2 - word) / 2))];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = (a.S(word + 2 * i), a.S(word + 2 * i + 1));
        }

        return points;
    }

    private static (double X, double Y)[] Rect(double left, double top, double right, double bottom) =>
        [(left, top), (right, top), (right, bottom), (left, bottom)];

    private static (double X, double Y)[] Ellipse(double left, double top, double right, double bottom)
    {
        double cx = (left + right) / 2,
            cy = (top + bottom) / 2,
            rx = (right - left) / 2,
            ry = (bottom - top) / 2;
        return Enumerable
            .Range(0, 48)
            .Select(i => (cx + rx * Math.Cos(i * Math.PI / 24), cy + ry * Math.Sin(i * Math.PI / 24)))
            .ToArray();
    }

    /// <summary>Kalemle çizgi; boş kalem (PS_NULL) çizmez.</summary>
    private static void Line(List<Shape> shapes, Dc dc, (double X, double Y)[] points)
    {
        if ((dc.Pen.Style & 0xF) != 5 && points.Length >= 2)
        {
            shapes.Add(new Stroke(dc.Window, dc.Clip, points, dc.Pen.Rgb, dc.Pen.Width));
        }
    }

    /// <summary>Çokgenler: düz fırçayla dolgu, ardından kalemle kenarlar.</summary>
    private static void Polygons(List<Shape> shapes, Dc dc, List<(double X, double Y)[]> rings)
    {
        if (dc.Brush.Style == 0)
        {
            shapes.Add(new Fill(dc.Window, dc.Clip, rings, dc.Brush.Rgb));
        }

        foreach (var ring in rings)
        {
            if (ring.Length >= 2)
            {
                Line(shapes, dc, [.. ring, ring[0]]);
            }
        }
    }

    /// <summary>Blok aktarımı dolgusu: PATCOPY fırçayla, BLACKNESS siyah, WHITENESS beyaz; öteki işlemler çizilmez.</summary>
    private static void Blt(List<Shape> shapes, Dc dc, uint operation, double x, double y, double width, double height)
    {
        int? rgb = operation switch
        {
            0x00F00021 when dc.Brush.Style == 0 => dc.Brush.Rgb,
            0x00000042 => 0,
            0x00FF0062 => 0xFFFFFF,
            _ => null,
        };
        if (rgb is { } color && width != 0 && height != 0)
        {
            shapes.Add(new Fill(dc.Window, dc.Clip, [Rect(x, y, x + width, y + height)], color));
        }
    }

    /// <summary>Yazı: baytlar yazı tipinin karakter kümesinin kod sayfasıyla çözülür. TA_UPDATECP'de konum geçerli noktadır.</summary>
    private static void Text(List<Shape> shapes, Dc dc, double x, double y, byte[] m, int at, int length)
    {
        if (length <= 0 || at + length > m.Length)
        {
            return;
        }

        var text = CodePage(dc.Font.Charset).GetString(m, at, length).TrimEnd('\0');
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if ((dc.Align & 1) != 0)
        {
            (x, y) = (dc.X, dc.Y);
        }

        shapes.Add(new Label(dc.Window, dc.Clip, x, y, text, dc.Font, dc.TextRgb, dc.Align));
    }

    /// <summary>GDI karakter kümesi → kod sayfası. Varsayılan küme (1) Türkçe Windows sayılır.</summary>
    private static Encoding CodePage(int charset)
    {
        var page = charset switch
        {
            1 or 162 => 1254,
            161 => 1253,
            163 => 1258,
            177 => 1255,
            178 => 1256,
            186 => 1257,
            204 => 1251,
            222 => 874,
            238 => 1250,
            128 => 932,
            129 => 949,
            134 => 936,
            136 => 950,
            255 => 437,
            _ => 1252,
        };
        try
        {
            return Encoding.GetEncoding(page);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            return Encoding.Latin1;
        }
    }

    // ---- Varlıklara çevirme ----

    /// <summary>Yazı tipi ölçüleri, harf yüksekliğine (em) oranla: üst ve alt pay (Windows'un hücresi), büyük harf yüksekliği.</summary>
    private static (double Ascent, double Descent, double Cap) Metrics(string face) =>
        face.ToLowerInvariant() switch
        {
            "calibri" or "calibri light" => (0.952, 0.269, 0.64),
            "times new roman" => (0.891, 0.216, 0.662),
            "tahoma" => (1.0, 0.207, 0.727),
            "verdana" => (1.005, 0.21, 0.727),
            "segoe ui" => (1.079, 0.251, 0.7),
            "courier new" => (0.833, 0.3, 0.571),
            _ => (0.905, 0.212, 0.716), // Arial
        };

    private static List<DxfEntity>? Entities(
        List<Shape> shapes,
        Box? placeable,
        Point ul,
        Point ur,
        Point ll,
        string layer,
        Func<string, string?> fontName
    )
    {
        double ax = ur.X - ul.X,
            ay = ur.Y - ul.Y,
            bx = ll.X - ul.X,
            by = ll.Y - ul.Y;
        double frameWidth = Math.Sqrt(ax * ax + ay * ay),
            frameHeight = Math.Sqrt(bx * bx + by * by);
        if (!(frameWidth > 0 && frameHeight > 0))
        {
            return null;
        }

        // Pencere tanımlanmamışsa (MM_TEXT…) resmin kapsamı: yerleştirilebilir başlığın sınırları ya da çizilenlerin kutusu.
        Window? extent = null;
        Window Resolve(Window w)
        {
            if (w.IsSet)
            {
                return w;
            }

            if (extent is { } e)
            {
                return e;
            }

            var box = placeable ?? Extent(shapes);
            return (
                extent = new Window(box.X0, box.Y0, Math.Max(box.X1 - box.X0, 1), Math.Max(box.Y1 - box.Y0, 1))
            ).Value;
        }

        var lr = new Point(ur.X + bx, ur.Y + by);
        var result = new List<DxfEntity>
        {
            new()
            {
                Type = "SOLID",
                Layer = layer,
                Color = DxfColor.FixedRgb(0xFFFFFF),
                Pattern = "SOLID",
                Points = [ul, ur, lr, ll],
            },
        };
        foreach (var shape in shapes)
        {
            var w = Resolve(shape.Window);
            var view = w.Box;
            var clip = shape.Clip is { } c ? c.Intersect(view) : view;
            if (clip.IsEmpty)
            {
                continue;
            }

            Point Map(double x, double y)
            {
                double u = (x - w.X) / w.Width,
                    v = (y - w.Y) / w.Height;
                return new Point(ul.X + u * ax + v * bx, ul.Y + u * ay + v * by);
            }
            // Mantıksal birimin dünyadaki boyu, yatayda ve düşeyde.
            double sx = frameWidth / Math.Abs(w.Width),
                sy = frameHeight / Math.Abs(w.Height);

            switch (shape)
            {
                case Fill f:
                {
                    var rings = f
                        .Rings.Select(r => ClipPolygon(r, clip))
                        .Where(r => r.Length >= 3 && Math.Abs(Area(r)) > 1e-9)
                        .Select(r => r.Select(q => Map(q.X, q.Y)).ToArray())
                        .ToList();
                    if (rings.Count == 0)
                    {
                        break;
                    }

                    var color = DxfColor.FixedRgb(f.Rgb);
                    if (rings is [{ Length: 4 } quad])
                    {
                        result.Add(
                            new DxfEntity
                            {
                                Type = "SOLID",
                                Layer = layer,
                                Color = color,
                                Pattern = "SOLID",
                                Points = quad,
                            }
                        );
                    }
                    else
                    {
                        var starts = new List<int>();
                        var points = new List<Point>();
                        foreach (var ring in rings)
                        {
                            starts.Add(points.Count);
                            points.AddRange(ring);
                        }
                        result.Add(
                            new DxfEntity
                            {
                                Type = "HATCH",
                                Layer = layer,
                                Color = color,
                                Pattern = "SOLID",
                                Points = points.ToArray(),
                                Rings = starts.ToArray(),
                            }
                        );
                    }
                    break;
                }
                case Stroke s:
                {
                    // Bir piksellik kalem pikselin ortasından geçer: dolgularla (PatBlt) aynı hizaya gelmesi için yarım
                    // birim kaydırılır. Kalın kalem çizimle ölçeklenen genişlikte çoklu çizgidir.
                    var thin = s.Width <= 1;
                    var shift = thin ? 0.5 : 0;
                    foreach (var run in ClipPolyline(s.Points.Select(q => (q.X + shift, q.Y + shift)).ToArray(), clip))
                    {
                        var points = run.Select(q => Map(q.X, q.Y)).ToArray();
                        var color = DxfColor.FixedRgb(s.Rgb);
                        result.Add(
                            thin && points.Length == 2
                                ? new DxfEntity
                                {
                                    Type = "LINE",
                                    Layer = layer,
                                    Color = color,
                                    Points = points,
                                    Lineweight = 0,
                                }
                                : new DxfEntity
                                {
                                    Type = "LWPOLYLINE",
                                    Layer = layer,
                                    Color = color,
                                    Points = points,
                                    Lineweight = 0,
                                    Widths = thin ? null : [s.Width * sx],
                                }
                        );
                    }
                    break;
                }
                case Label t:
                {
                    var (tx, ty) = (t.X, t.Y);
                    if (tx < view.X0 || tx > view.X1 || ty < view.Y0 || ty > view.Y1)
                    {
                        break;
                    }

                    var font = t.Font;
                    var metrics = Metrics(font.Face);
                    var em =
                        font.Height < 0 ? -font.Height
                        : font.Height > 0 ? font.Height / (metrics.Ascent + metrics.Descent)
                        : 12;
                    // Yazının ekseni ve yukarısı, çerçevenin eksenlerinde (sağa ve yukarı); yön açısı ekranda saat
                    // yönünün tersinedir.
                    var radians = font.Escapement * Math.PI / 180;
                    var (cos, sin) = (Math.Cos(radians), Math.Sin(radians));
                    double rx = ax / frameWidth,
                        ry = ay / frameWidth,
                        ux = -bx / frameHeight,
                        uy = -by / frameHeight;
                    var (baseX, baseY) = (cos * rx + sin * ux, cos * ry + sin * uy);
                    var (upX, upY) = (-sin * rx + cos * ux, -sin * ry + cos * uy);
                    // Bükülmüş (anizotropik) pencerede harfler yazı yönünde ve yukarıda farklı ölçeklenir.
                    var heightScale = Math.Sqrt(Math.Pow(sin * sx, 2) + Math.Pow(cos * sy, 2));
                    var widthScale = Math.Sqrt(Math.Pow(cos * sx, 2) + Math.Pow(sin * sy, 2));
                    var size = em * heightScale;
                    // Başvuru noktası hücrenin üstü (TA_TOP), altı (TA_BOTTOM) ya da taban çizgisidir (TA_BASELINE).
                    var drop = (t.Align & 24) switch
                    {
                        24 => 0,
                        8 => -metrics.Descent * size,
                        _ => metrics.Ascent * size,
                    };
                    var anchor = Map(tx, ty);
                    var height = size * metrics.Cap;
                    double? widthFactor =
                        Math.Abs(widthScale / heightScale - 1) < 0.005 ? null : widthScale / heightScale;
                    var angle = Math.Atan2(baseY, baseX) * 180 / Math.PI;
                    var family = fontName(font.Face);
                    var bold = font.Weight >= 600;
                    result.Add(
                        new DxfEntity
                        {
                            Type = "TEXT",
                            Layer = layer,
                            Color = DxfColor.FixedRgb(t.Rgb),
                            Points = [new Point(anchor.X - upX * drop, anchor.Y - upY * drop)],
                            Text = t.Text,
                            Height = height,
                            Angle = Math.Abs(angle) < 1e-9 ? null : angle,
                            // Yatay hiza: sol (TA_LEFT), sağ (TA_RIGHT) ya da orta (TA_CENTER); taban çizgisinde.
                            Attachment = (t.Align & 6) switch
                            {
                                6 => 8,
                                2 => 9,
                                _ => null,
                            },
                            WidthFactor = widthFactor,
                            Font = family,
                            Bold = bold,
                            Italic = font.Italic,
                            Spans =
                                font.Underline || font.Strike
                                    ?
                                    [
                                        new DxfTextSpan
                                        {
                                            Height = height,
                                            WidthFactor = widthFactor ?? 1,
                                            Font = family,
                                            Bold = bold,
                                            Italic = font.Italic,
                                            Underline = font.Underline,
                                            Strike = font.Strike,
                                        },
                                    ]
                                    : null,
                        }
                    );
                    break;
                }
            }
        }
        return result.Count > 1 ? result : null;
    }

    /// <summary>Çizilen bütün şekillerin mantıksal kutusu.</summary>
    private static Box Extent(List<Shape> shapes)
    {
        double x0 = double.MaxValue,
            y0 = double.MaxValue,
            x1 = double.MinValue,
            y1 = double.MinValue;
        void Include(double x, double y) =>
            (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
        foreach (var shape in shapes)
        {
            switch (shape)
            {
                case Fill f:
                    foreach (var r in f.Rings)
                    {
                        foreach (var (x, y) in r)
                        {
                            Include(x, y);
                        }
                    }
                    break;
                case Stroke s:
                    foreach (var (x, y) in s.Points)
                    {
                        Include(x, y);
                    }
                    break;
                case Label t:
                    Include(t.X, t.Y);
                    break;
            }
        }

        return x0 <= x1 ? new Box(x0, y0, x1, y1) : new Box(0, 0, 1, 1);
    }

    private static double Area((double X, double Y)[] ring)
    {
        var sum = 0.0;
        for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
        {
            sum += ring[j].X * ring[i].Y - ring[i].X * ring[j].Y;
        }

        return sum / 2;
    }

    /// <summary>Çokgeni dikdörtgene kırpar (Sutherland–Hodgman).</summary>
    private static (double X, double Y)[] ClipPolygon((double X, double Y)[] ring, Box box)
    {
        var points = ring.ToList();
        foreach (
            var (vertical, limit, above) in new[]
            {
                (true, box.X0, true),
                (true, box.X1, false),
                (false, box.Y0, true),
                (false, box.Y1, false),
            }
        )
        {
            if (points.Count == 0)
            {
                break;
            }

            var output = new List<(double X, double Y)>(points.Count + 4);
            for (var i = 0; i < points.Count; i++)
            {
                var (current, previous) = (points[i], points[(i + points.Count - 1) % points.Count]);
                double c = vertical ? current.X : current.Y,
                    p = vertical ? previous.X : previous.Y;
                bool inside = above ? c >= limit : c <= limit,
                    wasInside = above ? p >= limit : p <= limit;
                if (inside != wasInside)
                {
                    var t = (limit - p) / (c - p);
                    output.Add((previous.X + t * (current.X - previous.X), previous.Y + t * (current.Y - previous.Y)));
                }
                if (inside)
                {
                    output.Add(current);
                }
            }
            points = output;
        }
        return points.ToArray();
    }

    /// <summary>Çoklu çizgiyi dikdörtgene kırpar (Liang–Barsky): içeride kalan kesintisiz parçalar.</summary>
    private static List<List<(double X, double Y)>> ClipPolyline((double X, double Y)[] points, Box box)
    {
        var runs = new List<List<(double X, double Y)>>();
        List<(double X, double Y)>? run = null;
        for (var i = 1; i < points.Length; i++)
        {
            if (ClipSegment(points[i - 1], points[i], box) is not var (from, to) || from == to)
            {
                run = null;
                continue;
            }
            if (run is null || run[^1] != from)
            {
                runs.Add(run = [from]);
            }

            run.Add(to);
            if (to != points[i])
            {
                run = null;
            }
        }
        return runs;
    }

    private static ((double X, double Y) From, (double X, double Y) To)? ClipSegment(
        (double X, double Y) a,
        (double X, double Y) b,
        Box box
    )
    {
        double t0 = 0,
            t1 = 1,
            dx = b.X - a.X,
            dy = b.Y - a.Y;
        bool Edge(double p, double q)
        {
            if (p == 0)
            {
                return q >= 0;
            }

            var r = q / p;
            if (p < 0)
            {
                if (r > t1)
                {
                    return false;
                }

                if (r > t0)
                {
                    t0 = r;
                }
            }
            else
            {
                if (r < t0)
                {
                    return false;
                }

                if (r < t1)
                {
                    t1 = r;
                }
            }
            return true;
        }
        if (!Edge(-dx, a.X - box.X0) || !Edge(dx, box.X1 - a.X) || !Edge(-dy, a.Y - box.Y0) || !Edge(dy, box.Y1 - a.Y))
        {
            return null;
        }

        return ((a.X + t0 * dx, a.Y + t0 * dy), (a.X + t1 * dx, a.Y + t1 * dy));
    }

    private static ushort U16(ReadOnlySpan<byte> b, int o) =>
        o + 2 <= b.Length ? BinaryPrimitives.ReadUInt16LittleEndian(b[o..]) : (ushort)0;

    private static short I16(ReadOnlySpan<byte> b, int o) => (short)U16(b, o);

    private static uint U32(ReadOnlySpan<byte> b, int o) =>
        o >= 0 && o + 4 <= b.Length ? BinaryPrimitives.ReadUInt32LittleEndian(b[o..]) : 0;
}
