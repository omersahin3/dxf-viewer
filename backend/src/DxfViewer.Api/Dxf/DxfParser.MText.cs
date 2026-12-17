using System.Globalization;
using System.Text;

namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    /// <summary>
    /// MTEXT'in yüksekliği, genişlik çarpanı ve yazı tipi: yazının başındaki biçim kodlarında (ilk görünür karakterden
    /// önce) \H ("\H2.5;" mutlak, "\H0.9x;" kayıttakine göre), \W ("\W0.8;" mutlak, "\W0.8x;" stile göre) ve \f
    /// ("\fArial|b1|i0|c162|p34;": aile, kalın, italik) ya da \F (yazı tipi dosyası) varsa onlar, yoksa kaydın ve yazı
    /// stilininkiler. Bu, yazının bütününün biçimidir; yazının ortasındaki kodlar yalnızca bir bölümü etkiler ve
    /// bölüm biçimlerine (<see cref="RichText"/>) gider. Boyut kodları (\H, \W) yalnızca bulundukları grup yazının
    /// tamamını kapsıyorsa uygulanır: "{\H1.05x;BAŞLIK}\Pmetin" gibi başlık büyütmeleri bütünü büyütmez. Yazı tipi
    /// gövdede de çoğunlukla aynıdır; ondan bu koşul aranmaz.
    /// </summary>
    private static (double Height, double WidthFactor, TextFont? Font) MTextFormat(
        string raw,
        double height,
        double styleWidth,
        TextFont? styleFont
    )
    {
        var factor = styleWidth;
        var font = styleFont;
        var depth = 0;
        var i = 0;
        while (i < raw.Length)
        {
            if (raw[i] == '{')
            {
                depth++;
                i++;
                continue;
            }
            if (raw[i] == '}')
            {
                depth = Math.Max(0, depth - 1);
                i++;
                continue;
            }
            if (raw[i] != '\\' || i + 1 >= raw.Length)
            {
                break;
            }

            var code = raw[i + 1];
            if (code is 'L' or 'l' or 'O' or 'o' or 'K' or 'k')
            {
                i += 2;
                continue;
            }
            if ("fFHWQTACcp".IndexOf(code) < 0)
            {
                break;
            }

            var end = raw.IndexOf(';', i + 2);
            if (end < 0)
            {
                break;
            }

            var value = raw.AsSpan(i + 2, end - i - 2).Trim();
            if (code is 'H' or 'W' && (depth == 0 || GroupReachesEnd(raw, end + 1)))
            {
                var relative = value.EndsWith("x", StringComparison.OrdinalIgnoreCase);
                if (
                    double.TryParse(
                        relative ? value[..^1] : value,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out var n
                    )
                    && n > 0
                )
                {
                    if (code == 'H')
                    {
                        height = relative ? height * n : n;
                    }
                    else
                    {
                        factor = relative ? factor * n : n;
                    }
                }
            }
            else if (code is 'f' or 'F')
            {
                var parts = value.ToString().Split('|');
                if (code == 'F')
                {
                    font = FontFile(parts[0]);
                }
                else if (parts[0].Trim().Length > 0)
                {
                    font = new TextFont(parts[0].Trim(), parts.Contains("b1"), parts.Contains("i1"));
                }
            }
            i = end + 1;
        }
        return (height, factor, font);
    }

    /// <summary>
    /// <paramref name="from"/> konumunda açık olan en içteki grup yazının sonuna kadar sürüyor mu: kapandıktan sonra
    /// yalnızca kapanış ayraçları ve boşluk kalmalı. Kapanmıyorsa (eksik ayraç) sona kadar sürmüş sayılır.
    /// </summary>
    private static bool GroupReachesEnd(string raw, int from)
    {
        var open = 0;
        for (var k = from; k < raw.Length; k++)
        {
            if (raw[k] == '\\')
            {
                k++; // kaçışlı karakter (\{, \}, \\) ve kodların harfi
            }
            else if (raw[k] == '{')
            {
                open++;
            }
            else if (raw[k] == '}' && --open < 0)
            {
                foreach (var c in raw.AsSpan(k + 1))
                {
                    if (c != '}' && !char.IsWhiteSpace(c))
                    {
                        return false;
                    }
                }

                return true;
            }
        }
        return true;
    }

    /// <summary>
    /// MTEXT paragraf biçimi: hizalar (<see cref="DxfEntity.Alignment"/>) ile girinti ve sekme durakları
    /// (<see cref="DxfEntity.Paragraphs"/>). Paragraflar \P ile ayrılır; \p kodu ("\pxqc;", "\pxi-5,l5,qj;") o
    /// paragraftan başlayarak sonrakilere de geçer ve yalnız yazdığı seçenekleri değiştirir. İki yana (j) ve dağıtılmış
    /// (d) hiza sola sayılır (iki yana yaslanmış paragrafın son satırı da soldadır). Kod yoksa ya da "q*" (varsayılana
    /// dön) ise hiza bağlantı noktasının sütunudur; her paragraf öyleyse hiza null. Girinti ve durakların birimi kodun
    /// biçimine bağlıdır. Genişletilmiş biçimde ("\px…") değerler yazı yüksekliğinin (<paramref name="height"/>,
    /// MTEXT'in 40 kodu; satır içi \H değil) katıdır ve yazıdaki ilk "\px" kodundan sonra "x"siz kodlar da öyle okunur:
    /// gerçek dosyada aynı ortalanmış etiket 750 yükseklikte "\pxi4.78113" ve hiç "\px" olmayan kopyasında
    /// "\pi3585.8475" yazar (4,78113 × 750 = 3585,85); "\pxi17" 30 yükseklikte satırı 510'a kaydırır ve AutoCAD'in
    /// hesapladığı yazı genişliği (42) ancak öyle tutar. Hiç "\px" kodu olmayan eski biçimde değerler çizim birimidir:
    /// aynı etiketin 50 ve 0,5 yükseklikteki kopyalarında girintiler de yükseklikle orantılıdır. Kendi durağı olmayan
    /// sekmeler, sütunun sol kenarından ölçülen ve yazı yüksekliğinin 4 katı aralıklı varsayılan duraklara gider
    /// (girinti bu ızgarayı kaydırmaz). Girinti de sekme de yoksa paragraflar null.
    /// </summary>
    private static (string? Alignment, IReadOnlyList<DxfParagraph>? Paragraphs) ParagraphFormat(
        string raw,
        int attachment,
        double height
    )
    {
        // Paragraflar yazının satırlarıyla aynı yerlerde ayrılır: \P paragraf, \N sütun sonu.
        var coded = raw.Contains("\\p", StringComparison.Ordinal);
        var tabbed = raw.Contains("^I", StringComparison.Ordinal);
        if (!coded && !tabbed)
        {
            return (null, null);
        }

        var column = "lcr"[(attachment - 1) % 3];
        var align = column;
        var format = new DxfParagraph(0, 0, 0, [], 4 * Math.Abs(height));
        var alignments = new StringBuilder();
        var formats = new List<DxfParagraph>();
        var unit = 1.0;
        foreach (var paragraph in ParagraphBreak.Split(raw))
        {
            if (coded)
            {
                foreach (System.Text.RegularExpressions.Match m in ParagraphCode.Matches(paragraph))
                {
                    if (m.Groups[1].Value.StartsWith('x') && height != 0)
                    {
                        unit = Math.Abs(height);
                    }

                    (align, format) = ParagraphOptions(m.Groups[1].Value, align, format, column, unit);
                }
            }

            alignments.Append(align);
            formats.Add(format);
        }
        var value = alignments.ToString();
        return (value.All(c => c == column) ? null : value, tabbed || formats.Any(f => !f.IsPlain) ? formats : null);
    }

    /// <summary>
    /// Tek bir \p kodunun seçenekleri (baştaki x genişletilmiş biçim demektir): i ilk satır girintisi, l sol, r sağ
    /// girinti, q hiza, t sekme durakları (sonda, virgülle; ortalı "c", sağa "r" ve ondalık "d" duraklar sol durak
    /// sayılır). "*" seçeneği varsayılana döndürür. Satır aralığı (s) ve paragraf boşlukları (b, a) okunmaz. Uzunluklar
    /// <paramref name="unit"/> ile çarpılıp çizim birimine çevrilir. Değişmeyen biçim aynı örnek kalır.
    /// </summary>
    private static (char Align, DxfParagraph Format) ParagraphOptions(
        string s,
        char align,
        DxfParagraph format,
        char column,
        double unit
    )
    {
        double indent = format.Indent,
            left = format.Left,
            right = format.Right;
        var tabs = format.Tabs;
        var i = s.StartsWith('x') ? 1 : 0;
        while (i < s.Length)
        {
            switch (s[i++])
            {
                case 'i':
                    indent = Number(s, ref i) * unit ?? 0;
                    break;
                case 'l':
                    left = Number(s, ref i) * unit ?? 0;
                    break;
                case 'r':
                    right = Number(s, ref i) * unit ?? 0;
                    break;
                case 'q' when i < s.Length:
                    align = s[i++] switch
                    {
                        'c' => 'c',
                        'r' => 'r',
                        '*' => column,
                        _ => 'l',
                    };
                    break;
                case 't':
                    var stops = new List<double>();
                    while (i < s.Length)
                    {
                        var at = i;
                        if (Number(s, ref i) is { } stop)
                        {
                            stops.Add(stop * unit);
                        }
                        else if (i == at)
                        {
                            i++;
                        }
                    }
                    tabs = stops.Where(t => t > 0).Order().ToArray();
                    break;
            }
        }
        return (
            align,
            indent == format.Indent && left == format.Left && right == format.Right && tabs.SequenceEqual(format.Tabs)
                ? format
                : format with
                {
                    Indent = indent,
                    Left = left,
                    Right = right,
                    Tabs = tabs,
                }
        );

        // Ondalık sayı; "*" (varsayılan) ya da sayı yoksa null. "*" okunmuş sayılır, sayı olmayan karakter okunmaz.
        static double? Number(string s, ref int i)
        {
            if (i < s.Length && s[i] == '*')
            {
                i++;
                return null;
            }
            var start = i;
            if (i < s.Length && s[i] is '-' or '+')
            {
                i++;
            }

            while (i < s.Length && (char.IsAsciiDigit(s[i]) || s[i] == '.'))
            {
                i++;
            }

            if (
                double.TryParse(
                    s.AsSpan(start, i - start),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var value
                )
            )
            {
                return value;
            }

            i = start;
            return null;
        }
    }

    /// <summary>\p paragraf kodu ve seçenekleri: "\pxqc;", "\pxi-5,l5,qj;", "\pxsm1,qd;", "\pi*,l*,r*,q*,t;".</summary>
    private static readonly System.Text.RegularExpressions.Regex ParagraphCode = new(
        @"\\p([^;\\]*);",
        System.Text.RegularExpressions.RegexOptions.Compiled
    );

    /// <summary>Paragraf ayıracı: \P paragraf sonu, \N sütun sonu.</summary>
    private static readonly System.Text.RegularExpressions.Regex ParagraphBreak = new(
        @"\\[PN]",
        System.Text.RegularExpressions.RegexOptions.Compiled
    );

    /// <summary>
    /// Yazı okunurken geçerli biçim. Biçim kodları değiştirir; ayraçla açılan grup kapanınca önceki biçime dönülür.
    /// Renk boşsa yazının kendi rengidir.
    /// </summary>
    private record struct RunFormat(
        double Height,
        double WidthFactor,
        string? Font,
        bool Bold,
        bool Italic,
        int? Color = null,
        bool Underline = false,
        bool Overline = false,
        bool Strike = false,
        double Oblique = 0,
        double Tracking = 1,
        int VerticalAlign = 0
    )
    {
        public static RunFormat Of(double height, double widthFactor, TextFont? font, ParserState d) =>
            new(height, widthFactor, d.FontName(font?.Family), font?.Bold ?? false, font?.Italic ?? false);

        /// <summary>Aynı görünüm. Dikey hiza tek başına fark değildir: yalnızca boyları farklı bölümler yan yana gelince görünür.</summary>
        public readonly bool Looks(RunFormat o) =>
            Math.Abs(Height - o.Height) <= 1e-9 * Math.Max(1, Math.Abs(o.Height))
            && Math.Abs(WidthFactor - o.WidthFactor) <= 1e-9
            && Font == o.Font
            && Bold == o.Bold
            && Italic == o.Italic
            && Color == o.Color
            && Underline == o.Underline
            && Overline == o.Overline
            && Strike == o.Strike
            && Oblique == o.Oblique
            && Tracking == o.Tracking;
    }

    /// <summary>
    /// Yazının düz metni ve bölüm biçimleri. Biçim kodları okunur ve metinden çıkarılır: \H yükseklik ("\H2.5;" mutlak,
    /// "\H0.9x;" o anki yüksekliğe göre), \W genişlik çarpanı (aynı biçimde), \f ("\fArial|b1|i0|c162|p34;": aile,
    /// kalın, italik) ve \F (yazı tipi dosyası), \C renk (ACI; 256 katmanın, 0 bloğun rengi), \L/\l alt çizgi, \O/\o
    /// üst çizgi, \K/\k üstü çizili, \Q eğiklik açısı, \T harf aralığı, \A dikey hiza (0 taban, 1 orta, 2 üst) ve \S
    /// yığılmış yazı ("\S1/2;" kesir, "\S1#2;" eğik kesir, "\S+0.1^-0.2;" tolerans). Ayraçlar ({ }) biçimi gruplar:
    /// grup kapanınca önceki biçime dönülür. \P (paragraf) ve \N (sütun sonu) satır sonu, \~ bölünmez boşluk; \\, \{
    /// ve \} karakterin kendisidir. Paragraf biçimi (\p) <see cref="ParagraphFormat"/>'ta okunur. AutoCAD'in yazı
    /// kısaltmaları da çevrilir: %%c çap (Ø), %%d derece (°), %%p artı-eksi (±), %%% yüzde; %%u ve %%o alt ve üst
    /// çizgiyi açıp kapatır (TEXT'te de). DXF'in şapka kaçışları: ^I sekme, "^ " şapkanın kendisi. Gerçek renk (\c)
    /// ACI'ye çevrilmez, yok sayılır. Kod sanılan ama noktalı virgülü olmayan ters bölü metinde kalır.
    /// <para>
    /// <paramref name="start"/> kodlardan önceki biçimdir (kaydın yüksekliği, stilin genişlik çarpanı ve yazı tipi),
    /// <paramref name="whole"/> yazının bütününün biçimi (<see cref="DxfEntity"/>'nin kendi alanları): görünen her
    /// karakter o görünümdeyse ve yığın yoksa bölümler boştur. <paramref name="color"/> yazının kendi rengidir: ona
    /// dönen \C kodu fark sayılmaz.
    /// </para>
    /// </summary>
    private static (string Text, IReadOnlyList<DxfTextSpan>? Spans) RichText(
        string s,
        RunFormat start,
        RunFormat whole,
        int? color,
        ParserState d
    )
    {
        if (s.AsSpan().IndexOfAny("\\{}^%") < 0)
        {
            return (s, null);
        }

        var text = new StringBuilder(s.Length);
        var spans = new List<DxfTextSpan>();
        var groups = new Stack<RunFormat>();
        var f = start;
        RunFormat? open = null; // son bölümün biçimi; yığından sonra yeni bölüm başlar
        var looked = false; // son bölümün görünen bir karakteri yazının bütünüyle karşılaştırıldı mı
        var plain = true;

        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            switch (c)
            {
                case '{':
                    groups.Push(f);
                    continue;
                case '}':
                    if (groups.Count > 0)
                    {
                        f = groups.Pop();
                    }
                    continue;
                case '^' when i + 1 < s.Length && s[i + 1] is 'I' or ' ':
                    Add(s[++i] == 'I' ? '\t' : '^');
                    continue;
                case '%' when i + 2 < s.Length && s[i + 1] == '%' && "cdpuoCDPUO%".Contains(s[i + 2]):
                    i += 2;
                    switch (char.ToLowerInvariant(s[i]))
                    {
                        case 'u':
                            f.Underline = !f.Underline;
                            break;
                        case 'o':
                            f.Overline = !f.Overline;
                            break;
                        case var k:
                            Add(
                                k switch
                                {
                                    'c' => 'Ø',
                                    'd' => '°',
                                    'p' => '±',
                                    _ => '%',
                                }
                            );
                            break;
                    }
                    continue;
                case '\\' when i + 1 < s.Length && Code(ref i):
                    continue;
            }
            Add(c);
        }
        return (text.ToString(), plain ? null : spans);

        void Add(char ch)
        {
            if (open != f)
            {
                open = f;
                looked = false;
                spans.Add(Span(null, 0));
            }
            // Boşluklar görünmez: yalnızca biçimleri farklı boşluklar için bölüm tutulmaz.
            if (!looked && !char.IsWhiteSpace(ch))
            {
                (looked, plain) = (true, plain && f.Looks(whole));
            }

            text.Append(ch);
        }

        DxfTextSpan Span(char? stack, int split) =>
            new()
            {
                Start = text.Length,
                Height = f.Height,
                WidthFactor = f.WidthFactor,
                Font = f.Font,
                Bold = f.Bold,
                Italic = f.Italic,
                Color = f.Color,
                Underline = f.Underline,
                Overline = f.Overline,
                Strike = f.Strike,
                Oblique = f.Oblique,
                Tracking = f.Tracking,
                VerticalAlign = f.VerticalAlign,
                Stack = stack,
                Split = split,
            };

        // Ters bölüyle başlayan kod ya da kaçış; değilse (false) ters bölü metindir.
        bool Code(ref int i)
        {
            var code = s[i + 1];
            switch (code)
            {
                case 'P' or 'N':
                    i++;
                    Add('\n');
                    return true;
                case '~':
                    i++;
                    Add(' ');
                    return true;
                case '\\' or '{' or '}':
                    i++;
                    Add(code);
                    return true;
                case 'L' or 'l':
                    i++;
                    f.Underline = code == 'L';
                    return true;
                case 'O' or 'o':
                    i++;
                    f.Overline = code == 'O';
                    return true;
                case 'K' or 'k':
                    i++;
                    f.Strike = code == 'K';
                    return true;
            }
            var end = s.IndexOf(';', i + 2);
            if (!char.IsAsciiLetter(code) || end < 0 || s.AsSpan(i + 2, end - i - 2).Contains('\\'))
            {
                return false;
            }

            var value = s.AsSpan(i + 2, end - i - 2);
            i = end;
            switch (code)
            {
                case 'H':
                    f.Height = Size(value, f.Height);
                    break;
                case 'W':
                    f.WidthFactor = Size(value, f.WidthFactor);
                    break;
                case 'T':
                    f.Tracking = Math.Clamp(Size(value, f.Tracking), 0.75, 4);
                    break;
                case 'Q' when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var oblique):
                    f.Oblique = Math.Clamp(oblique, -85, 85);
                    break;
                case 'A' when value is ['0' or '1' or '2']:
                    f.VerticalAlign = value[0] - '0';
                    break;
                case 'C' when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var aci):
                    f.Color =
                        aci is > 0 and < 256 && aci != color ? aci
                        : aci == 256 && color is not (null or 256) ? 256
                        : null;
                    break;
                case 'c' when long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bgr):
                {
                    // Gerçek renk, 420 grubunun tersine bayt sırasıyla (0xBBGGRR): kırmızı en alttadır.
                    var rgb = DxfColor.FromRgb((int)((bgr & 0xFF) << 16 | (bgr & 0xFF00) | (bgr >> 16 & 0xFF)));
                    f.Color = rgb != color ? rgb : null;
                    break;
                }
                case 'f' or 'F':
                {
                    var parts = value.ToString().Split('|');
                    if (code == 'F')
                    {
                        var file = FontFile(parts[0]);
                        (f.Font, f.Bold, f.Italic) = (d.FontName(file.Family, decoded: true), file.Bold, file.Italic);
                    }
                    else if (parts[0].Trim().Length > 0)
                    {
                        (f.Font, f.Bold, f.Italic) = (
                            d.FontName(parts[0], decoded: true),
                            parts.Contains("b1"),
                            parts.Contains("i1")
                        );
                    }

                    break;
                }
                case 'S':
                    Stack(value);
                    break;
            }
            return true;
        }

        // Yığın tek bölümdür; kısımlardaki boşluklar satır bölünmesin diye bölünmez boşluk olur.
        void Stack(ReadOnlySpan<char> value)
        {
            var at = value.IndexOfAny("/#^");
            if (at < 0)
            {
                foreach (var ch in value)
                {
                    Add(ch);
                }

                return;
            }
            var kind = value[at];
            ReadOnlySpan<char> top = value[..at],
                bottom = value[(at + 1)..];
            if (kind == '^' && bottom is [' ', ..])
            {
                bottom = bottom[1..]; // DXF şapkayı "^ " diye yazar
            }

            if (top.IsEmpty && bottom.IsEmpty)
            {
                return;
            }

            spans.Add(Span(kind, top.Length));
            (open, plain) = (null, false);
            foreach (var ch in top)
            {
                text.Append(ch == ' ' ? ' ' : ch);
            }

            if (!top.IsEmpty && !bottom.IsEmpty)
            {
                text.Append(kind == '^' ? ' ' : '/');
            }

            foreach (var ch in bottom)
            {
                text.Append(ch == ' ' ? ' ' : ch);
            }
        }

        static double Size(ReadOnlySpan<char> value, double current)
        {
            value = value.Trim();
            var relative = value.EndsWith("x", StringComparison.OrdinalIgnoreCase);
            return
                double.TryParse(
                    relative ? value[..^1] : value,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var n
                )
                && n > 0
                ? relative
                    ? current * n
                    : n
                : current;
        }
    }
}
