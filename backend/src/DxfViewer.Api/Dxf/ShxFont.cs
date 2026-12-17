using System.Globalization;
using System.Text;

namespace DxfViewer.Api.Dxf;

/// <summary>
/// Bir SHX harfi: çizgileri (her biri x, y sırasıyla düz koordinat dizisi; yazı tipi biriminde, y yukarı) ve kalemin
/// harften sonra durduğu yer, yani bir sonraki harfin başlangıcı (<paramref name="Advance"/>).
/// </summary>
public sealed record ShxGlyph(double Advance, IReadOnlyList<double[]> Strokes);

/// <summary>
/// AutoCAD'in derlenmiş çizgi yazı tipi (SHX): "AutoCAD-86 shapes 1.0/1.1" (harfler kod sayfasındaki bayt değeriyle
/// numaralı) ve "AutoCAD-86 unifont 1.0" (Unicode). Büyük yazı tipleri (bigfont, Doğu Asya dilleri) okunmaz. Yazı tipi
/// bilgisi olmayan shapes dosyası şekil dosyasıdır (ltypeshp.shx gibi: karmaşık çizgi tiplerinin şekilleri).
/// Her harf bir şekil tanımıdır: bayt bayt kalem hareketleri (16 yönde birim vektörler, dx/dy, yaylar, ölçek, alt
/// şekil). <see cref="Above"/> büyük harf yüksekliğidir: yazı yüksekliği bu birime karşılık gelir.
/// </summary>
public sealed class ShxFont
{
    private readonly Dictionary<int, byte[]> _shapes;
    private readonly Dictionary<int, ShxGlyph?> _glyphs = [];

    private ShxFont(string name, double above, double below, bool unicode, Dictionary<int, byte[]> shapes)
    {
        (Name, Above, Below, Unicode, _shapes) = (name, above, below, unicode, shapes);
    }

    /// <summary>Yazı tipinin kendi adı (dosyadaki tanım).</summary>
    public string Name { get; }

    /// <summary>Taban çizgisinden büyük harf üstüne, yazı tipi birimi.</summary>
    public double Above { get; }

    /// <summary>Taban çizgisinden alt uzantıların (g, p) altına, yazı tipi birimi.</summary>
    public double Below { get; }

    /// <summary>Unicode yazı tipi (unifont): şekil numaraları Unicode kod noktalarıdır.</summary>
    public bool Unicode { get; }

    /// <summary>Yazı tipi mi; değilse yalnızca şekil dosyasıdır (yüksekliği yok, şekiller kendi biriminde).</summary>
    public bool IsFont => Above > 0;

    public int ShapeCount => _shapes.Count;

    /// <summary>Dosya içeriğinden okur; büyük yazı tipi ya da bozuksa boş döner.</summary>
    public static ShxFont? Read(byte[] data)
    {
        var end = Array.IndexOf(data, (byte)0x1A, 0, Math.Min(data.Length, 64));
        if (end < 0)
        {
            return null;
        }

        var header = Encoding.ASCII.GetString(data, 0, end).Trim();
        try
        {
            if (header.StartsWith("AutoCAD-86 shapes 1.", StringComparison.Ordinal))
            {
                return ReadShapes(data, end + 1);
            }

            if (header.StartsWith("AutoCAD-86 unifont 1.", StringComparison.Ordinal))
            {
                return ReadUnifont(data, end + 1);
            }
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException) { }
        return null;
    }

    /// <summary>
    /// shapes 1.0/1.1: en küçük ve en büyük şekil numarası, şekil sayısı; sonra her şekil için (numara, bayt sayısı)
    /// dizini ve aynı sırayla tanımlar (ad, 0, baytlar). 0 numaralı şekil yazı tipi bilgisidir: ad, üst, alt, kip.
    /// </summary>
    private static ShxFont? ReadShapes(byte[] data, int at)
    {
        var count = UInt16(data, at + 4);
        var index = at + 6;
        var pos = index + count * 4;
        var shapes = new Dictionary<int, byte[]>();
        (string Name, byte[] Bytes)? info = null;
        for (var k = 0; k < count; k++)
        {
            var (number, length) = (UInt16(data, index + k * 4), UInt16(data, index + k * 4 + 2));
            if (pos + length > data.Length)
            {
                break;
            }

            var definition = Definition(data, pos, length);
            if (number == 0)
            {
                info = definition;
            }
            else
            {
                shapes[number] = definition.Bytes;
            }

            pos += length;
        }
        if (info is { Bytes.Length: >= 2 } i)
        {
            return new ShxFont(i.Name, i.Bytes[0], i.Bytes[1], unicode: false, shapes);
        }

        return shapes.Count > 0 ? new ShxFont("", 0, 0, unicode: false, shapes) : null;
    }

    /// <summary>
    /// unifont 1.0: şekil sayısı (4 bayt), yazı tipi bilgisinin uzunluğu ve kendisi (ad, üst, alt, kip, kodlama,
    /// gömme türü); sonra şekiller (numara, bayt sayısı, tanım). Şekil sayısına güvenilmez, dosyanın sonuna kadar okunur.
    /// </summary>
    private static ShxFont? ReadUnifont(byte[] data, int at)
    {
        var infoLength = UInt16(data, at + 4);
        var info = Definition(data, at + 6, infoLength);
        if (info.Bytes.Length < 2)
        {
            return null;
        }

        var shapes = new Dictionary<int, byte[]>();
        for (var pos = at + 6 + infoLength; pos + 4 <= data.Length; )
        {
            var (number, length) = (UInt16(data, pos), UInt16(data, pos + 2));
            pos += 4;
            if (pos + length > data.Length)
            {
                break;
            }

            if (number != 0)
            {
                shapes[number] = Definition(data, pos, length).Bytes;
            }

            pos += length;
        }
        return new ShxFont(info.Name, info.Bytes[0], info.Bytes[1], unicode: true, shapes);
    }

    private static int UInt16(byte[] data, int at) => data[at] | data[at + 1] << 8;

    /// <summary>Şekil tanımı: sıfırla biten ad, ardından kalem baytları.</summary>
    private static (string Name, byte[] Bytes) Definition(byte[] data, int at, int length)
    {
        var zero = Array.IndexOf(data, (byte)0, at, length);
        if (zero < 0)
        {
            return ("", data[at..(at + length)]);
        }

        return (Encoding.Latin1.GetString(data, at, zero - at), data[(zero + 1)..(at + length)]);
    }

    public bool Has(int number) => _shapes.ContainsKey(number);

    /// <summary>
    /// Karakterin harfi. Unicode yazı tiplerinde kod noktası, diğerlerinde çizimin kod sayfasındaki bayt değeri
    /// aranır. AutoCAD'in özel simgeleri (%%d derece, %%p artı-eksi, %%c çap) eski yazı tiplerinde 127, 128 ve 129
    /// numaralı şekillerdir; Unicode yazı tiplerinde çap U+2205'tedir. Harf yoksa aksansız biçimi (Ş → S), o da
    /// yoksa soru işareti çizilir; o da yoksa boş döner. Boşluk olmayan boşluk karakterleri (bölünmez boşluk) boşluktur.
    /// </summary>
    public ShxGlyph? Glyph(Rune c, Encoding codePage)
    {
        // Bölünmez boşluk (yığın ayracı) ve diğer boşluklar olağan boşluktur.
        if (Rune.IsWhiteSpace(c))
        {
            c = new Rune(' ');
        }

        foreach (var number in Candidates(c, codePage))
        {
            if (_shapes.ContainsKey(number))
            {
                return Glyph(number);
            }
        }

        var plain = Plain(c);
        if (plain != c)
        {
            foreach (var number in Candidates(plain, codePage))
            {
                if (_shapes.ContainsKey(number))
                {
                    return Glyph(number);
                }
            }
        }

        return c.Value != '?' ? Glyph(new Rune('?'), codePage) : null;
    }

    private List<int> Candidates(Rune c, Encoding codePage)
    {
        var special = c.Value switch
        {
            '°' => 127,
            '±' => 128,
            'Ø' or 'ø' or 0x2205 or 0x2300 => 129,
            _ => 0,
        };
        if (Unicode)
        {
            return special == 129 ? [0x2205, 0x2300, c.Value, special]
                : special != 0 ? [c.Value, special]
                : [c.Value];
        }

        List<int> numbers = special != 0 ? [special] : [];
        if (c.Value < 128)
        {
            numbers.Add(c.Value);
        }
        else
        {
            Span<byte> bytes = stackalloc byte[8];
            Span<char> chars = stackalloc char[2];
            var length = c.EncodeToUtf16(chars);
            if (codePage.GetBytes(chars[..length], bytes) is 1 && bytes[0] != '?')
            {
                numbers.Add(bytes[0]);
            }
        }
        return numbers;
    }

    /// <summary>Aksansız temel harf (NFD ayrıştırmasının ilk karakteri); noktasız ı için i.</summary>
    private static Rune Plain(Rune c)
    {
        if (c.Value == 'ı')
        {
            return new Rune('i');
        }

        var decomposed = c.ToString().Normalize(NormalizationForm.FormD);
        return Rune.DecodeFromUtf16(decomposed, out var first, out _) == System.Buffers.OperationStatus.Done
            ? first
            : c;
    }

    /// <summary>Şekil numarasının harfi (çizgileri ve ilerlemesi); şekil yoksa boş. Sonuç saklanır.</summary>
    public ShxGlyph? Glyph(int number)
    {
        lock (_glyphs)
        {
            if (_glyphs.TryGetValue(number, out var known))
            {
                return known;
            }

            ShxGlyph? glyph = null;
            if (_shapes.ContainsKey(number))
            {
                var pen = new Pen();
                // Eksik ya da bozuk tanımda o ana dek çizilen kalır.
                try
                {
                    Run(number, pen, 0);
                }
                catch (IndexOutOfRangeException) { }
                pen.Lift();
                glyph = new ShxGlyph(pen.X, pen.Strokes);
            }
            return _glyphs[number] = glyph;
        }
    }

    /// <summary>Kalem: konum, ölçek, kalem aşağıda mı, saklanan konumlar ve çizilen çizgiler.</summary>
    private sealed class Pen
    {
        public double X,
            Y,
            Scale = 1;
        public bool Down = true;
        public readonly Stack<(double X, double Y)> Saved = new();
        public readonly List<double[]> Strokes = [];
        private List<double>? _stroke;

        public void MoveTo(double x, double y)
        {
            if (Down)
            {
                _stroke ??= [Round(X), Round(Y)];
                _stroke.Add(Round(x));
                _stroke.Add(Round(y));
            }
            else
            {
                Lift();
            }

            (X, Y) = (x, y);
        }

        /// <summary>Süren çizgiyi bitirir (kalem kalkınca ya da kalem inmeden yer değişince).</summary>
        public void Lift()
        {
            if (_stroke is { Count: >= 4 })
            {
                Strokes.Add([.. _stroke]);
            }

            _stroke = null;
        }

        /// <summary>Merkezi (cx, cy) olan yay: başlangıç açısından tarama açısı kadar (derece, artısı saat yönünün tersi).</summary>
        public void Arc(double cx, double cy, double r, double start, double sweep)
        {
            var steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / 10));
            for (var k = 1; k <= steps; k++)
            {
                var a = (start + sweep * k / steps) * Math.PI / 180;
                MoveTo(cx + r * Math.Cos(a), cy + r * Math.Sin(a));
            }
        }

        private static double Round(double v) => Math.Round(v, 3);
    }

    /// <summary>16 yön: x ve y artışı (çapraz ara yönler yarım adım).</summary>
    private static readonly (double X, double Y)[] Directions =
    [
        (1, 0),
        (1, 0.5),
        (1, 1),
        (0.5, 1),
        (0, 1),
        (-0.5, 1),
        (-1, 1),
        (-1, 0.5),
        (-1, 0),
        (-1, -0.5),
        (-1, -1),
        (-0.5, -1),
        (0, -1),
        (0.5, -1),
        (1, -1),
        (1, -0.5),
    ];

    private void Run(int number, Pen pen, int depth)
    {
        if (depth > 8 || !_shapes.TryGetValue(number, out var b))
        {
            return;
        }

        var i = 0;
        while (i < b.Length && Step(b, ref i, pen, depth, apply: true)) { }
    }

    /// <summary>
    /// Bir komutu okur; <paramref name="apply"/> değilse yalnızca atlar (14: yalnızca dikey yazıda işlenen komut).
    /// Kod 0 (son) gelince yanlış döner.
    /// </summary>
    private bool Step(byte[] b, ref int i, Pen pen, int depth, bool apply)
    {
        var code = b[i++];
        if (code >= 0x10)
        {
            var (dx, dy) = Directions[code & 0xF];
            var length = (code >> 4) * pen.Scale;
            if (apply)
            {
                pen.MoveTo(pen.X + dx * length, pen.Y + dy * length);
            }

            return true;
        }
        switch (code)
        {
            case 0:
                return false;
            case 1:
                if (apply)
                {
                    pen.Down = true;
                }
                break;
            case 2:
                if (apply)
                {
                    pen.Down = false;
                    pen.Lift();
                }
                break;
            case 3:
                if (apply && b[i] != 0)
                {
                    pen.Scale /= b[i];
                }
                i++;
                break;
            case 4:
                if (apply && b[i] != 0)
                {
                    pen.Scale *= b[i];
                }
                i++;
                break;
            case 5:
                if (apply)
                {
                    pen.Saved.Push((pen.X, pen.Y));
                }
                break;
            case 6:
                if (apply && pen.Saved.TryPop(out var saved))
                {
                    pen.Lift();
                    (pen.X, pen.Y) = saved;
                }
                break;
            case 7:
            {
                var sub = Unicode ? b[i] << 8 | b[i + 1] : b[i];
                i += Unicode ? 2 : 1;
                if (apply)
                {
                    Run(sub, pen, depth + 1);
                }

                break;
            }
            case 8:
            {
                var (dx, dy) = ((sbyte)b[i], (sbyte)b[i + 1]);
                i += 2;
                if (apply)
                {
                    pen.MoveTo(pen.X + dx * pen.Scale, pen.Y + dy * pen.Scale);
                }

                break;
            }
            case 9:
                while (true)
                {
                    var (dx, dy) = ((sbyte)b[i], (sbyte)b[i + 1]);
                    i += 2;
                    if (dx == 0 && dy == 0)
                    {
                        break;
                    }

                    if (apply)
                    {
                        pen.MoveTo(pen.X + dx * pen.Scale, pen.Y + dy * pen.Scale);
                    }
                }
                break;
            case 10:
            {
                // Sekizde bir yay: yarıçap, sonra işaretli bayt: eksiyse saat yönü; 0SC: S başlangıç sekizlisi, C sekizli sayısı (0 = tam daire).
                var (r, octants) = (b[i] * pen.Scale, (sbyte)b[i + 1]);
                i += 2;
                if (!apply)
                {
                    break;
                }

                var (s, c, cw) = Octants(octants);
                var start = s * 45.0;
                ArcFrom(pen, r, start, (c == 0 ? 8 : c) * 45.0 * (cw ? -1 : 1));
                break;
            }
            case 11:
            {
                // Kesirli yay: başlangıç ve bitiş kayması (sekizli sınırından, 256'da 45°), yarıçap (yüksek, düşük bayt), 0SC.
                var (startOffset, endOffset) = (b[i], b[i + 1]);
                var r = (b[i + 2] << 8 | b[i + 3]) * pen.Scale;
                var octants = (sbyte)b[i + 4];
                i += 5;
                if (!apply)
                {
                    break;
                }

                var (s, c, cw) = Octants(octants);
                if (c == 0)
                {
                    c = 8;
                }

                var start = s * 45 + startOffset * 45.0 / 256;
                var end = (cw ? s - c + 1 : s + c - 1) * 45 + endOffset * 45.0 / 256;
                var sweep = end - start;
                if (cw)
                {
                    while (sweep >= 0)
                    {
                        sweep -= 360;
                    }
                }
                else
                {
                    while (sweep <= 0)
                    {
                        sweep += 360;
                    }
                }
                ArcFrom(pen, r, start, sweep);
                break;
            }
            case 12:
                Bulge(b, ref i, pen, apply);
                break;
            case 13:
                while (b[i] != 0 || b[i + 1] != 0)
                {
                    Bulge(b, ref i, pen, apply);
                }

                i += 2;
                break;
            case 14:
                // Yalnızca dikey yazıda işlenecek komut: yatay yazıda atlanır.
                if (i < b.Length)
                {
                    Step(b, ref i, pen, depth, apply: false);
                }

                break;
        }
        return true;
    }

    private static (int Start, int Count, bool Clockwise) Octants(sbyte value)
    {
        var magnitude = Math.Abs((int)value);
        return (magnitude >> 4 & 7, magnitude & 7, value < 0);
    }

    /// <summary>Kalemin bulunduğu noktadan başlayan yay: nokta, merkezden <paramref name="start"/> açısındadır.</summary>
    private static void ArcFrom(Pen pen, double r, double start, double sweep)
    {
        var a = start * Math.PI / 180;
        var (cx, cy) = (pen.X - r * Math.Cos(a), pen.Y - r * Math.Sin(a));
        pen.Arc(cx, cy, r, start, sweep);
    }

    /// <summary>Şişkinlikli yay: dx, dy ve şişkinlik (−127…127; 127 yarım daire, artısı saat yönünün tersi).</summary>
    private static void Bulge(byte[] b, ref int i, Pen pen, bool apply)
    {
        var (dx, dy, bulge) = ((sbyte)b[i] * pen.Scale, (sbyte)b[i + 1] * pen.Scale, (sbyte)b[i + 2] / 127.0);
        i += 3;
        if (!apply)
        {
            return;
        }

        var chord = Math.Sqrt(dx * dx + dy * dy);
        if (bulge == 0 || chord == 0)
        {
            pen.MoveTo(pen.X + dx, pen.Y + dy);
            return;
        }
        var theta = 4 * Math.Atan(bulge);
        // Merkez kirişin ortasından kirişe dik: uzaklığı (kiriş / 2) / tan(θ / 2); artı şişkinlikte solda.
        var offset = chord / 2 / Math.Tan(theta / 2);
        var (cx, cy) = (pen.X + dx / 2 - dy / chord * offset, pen.Y + dy / 2 + dx / chord * offset);
        var r = Math.Sqrt((pen.X - cx) * (pen.X - cx) + (pen.Y - cy) * (pen.Y - cy));
        var start = Math.Atan2(pen.Y - cy, pen.X - cx) * 180 / Math.PI;
        var (endX, endY) = (pen.X + dx, pen.Y + dy);
        pen.Arc(cx, cy, r, start, theta * 180 / Math.PI);
        // Yuvarlama kayması birikmesin: yay tam bitiş noktasında biter.
        (pen.X, pen.Y) = (endX, endY);
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Name} ({ShapeCount} şekil)");

    /// <summary>
    /// Çizimin (model ve kağıt alanı düzenleri) SHX yazı tipleri ve her birinde yazılan karakterler. Yazının bölümleri
    /// kendi yazı tipleriyledir. Boşluk ve eğik çizgi (eğik kesirlerde çizilir) her yazı tipine eklenir.
    /// </summary>
    public static Dictionary<string, SortedSet<Rune>> Usage(DxfDrawing drawing)
    {
        var usage = new Dictionary<string, SortedSet<Rune>>(StringComparer.OrdinalIgnoreCase);
        void Add(string? font, string text, int from, int to)
        {
            if (!DxfParser.IsShxFont(font))
            {
                return;
            }

            if (!usage.TryGetValue(font!, out var chars))
            {
                usage[font!] = chars = [new Rune(' '), new Rune('/')];
            }

            foreach (var c in text.AsSpan(from, to - from).EnumerateRunes())
            {
                if (c.Value is not ('\n' or '\t' or '\r'))
                {
                    chars.Add(c);
                }
            }
        }
        foreach (var v in drawing.Layouts.SelectMany(l => l.Content.Entities).Concat(drawing.Entities))
        {
            if (v.Text is not { } text)
            {
                continue;
            }

            if (v.Spans is not { Count: > 0 } spans)
            {
                Add(v.Font, text, 0, text.Length);
                continue;
            }
            for (var k = 0; k < spans.Count; k++)
            {
                var from = Math.Clamp(spans[k].Start, 0, text.Length);
                var to = Math.Clamp(k + 1 < spans.Count ? spans[k + 1].Start : text.Length, from, text.Length);
                Add(spans[k].Font, text, from, to);
            }
        }
        foreach (var shape in drawing.LinetypeShapes.Values.SelectMany(s => s))
        {
            if (shape.Text is { } text)
            {
                Add(shape.Font, text, 0, text.Length);
            }
        }

        return usage;
    }

    /// <summary>
    /// ltypeshp.shx sunucuda yoksa AutoCAD'in standart çizgi tiplerindeki şekillerin karşılıkları (aynı numara ve
    /// boyutta): 130 TRACK1 (TRACKS: çizgiye dik travers), 131 ZIG (ZIGZAG: /\), 132 BOX (FENCELINE2: kare),
    /// 133 CIRC1 (FENCELINE1: daire), 134 BAT (BATTING: yalıtım kıvrımı; iki yarım kıvrım çizgi üstünde ve altında S
    /// çizer).
    /// </summary>
    public static ShxFont StandardLinetypeShapes { get; } =
        new(
            "ltypeshp",
            0,
            0,
            unicode: false,
            new Dictionary<int, byte[]>
            {
                [130] = [2, 0x1C, 1, 0x24, 2, 0x1C, 0],
                [131] = [0x12, 0x1E, 0],
                [132] = [0x14, 0x20, 0x2C, 0x28, 0x14, 2, 0x20, 0],
                [133] = [10, 1, 0xC0, 2, 0x20, 0],
                [134] = [0x25, 10, 2, 0xBC, 0x2B, 0],
            }
        );
}
