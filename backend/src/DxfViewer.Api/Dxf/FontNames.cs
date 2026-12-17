using System.Text.RegularExpressions;

namespace DxfViewer.Api.Dxf;

/// <summary>
/// Çizimlerdeki yazı tipi adlarını görüntüleyicinin tanıdığı adlara çevirir. Stillerde aile adı elle yazılır ya da eski
/// programlardan gelir: "Times NewRoman", "Arail", "Calibry" gibi yazım hataları, dikey yazı varyantı "@" öneki ve aile
/// adı olarak yazılmış AutoCAD çizgi yazı tipleri ("RomanSTA") görülür. Bunlar en yakın bilinen aileye ya da SHX
/// dosyasına eşlenir; tanınmayan adlar olduğu gibi kalır (tarayıcıda o ad kuruluysa onunla, değilse varsayılanla çizilir).
/// </summary>
public static partial class FontNames
{
    /// <summary>Teknik çizimlerde ve Windows'ta yaygın TrueType aileleri (doğru yazımıyla).</summary>
    public static readonly IReadOnlyList<string> KnownFamilies =
    [
        "Arial",
        "Arial Narrow",
        "Arial Black",
        "Arial Unicode MS",
        "Times New Roman",
        "Calibri",
        "Calibri Light",
        "Cambria",
        "Candara",
        "Century Gothic",
        "Courier New",
        "Consolas",
        "Segoe UI",
        "Segoe UI Light",
        "Segoe UI Semibold",
        "Tahoma",
        "Verdana",
        "Georgia",
        "Trebuchet MS",
        "Comic Sans MS",
        "Garamond",
        "Book Antiqua",
        "Bookman Old Style",
        "Franklin Gothic Medium",
        "Lucida Console",
        "Lucida Sans Unicode",
        "Microsoft Sans Serif",
        "MS Gothic",
        "MS PGothic",
        "MS Mincho",
        "Microsoft JhengHei UI",
        "Microsoft YaHei",
        "SimSun",
        "Swis721 BT",
        "Swis721 Cn BT",
        "Swis721 LtCn BT",
        "Swis721 Lt BT",
        "Swis721 BlkCn BT",
        "Dutch801 Rm BT",
        "ISOCPEUR",
        "ISOCTEUR",
        "GOST type A",
        "GOST type B",
    ];

    /// <summary>AutoCAD'in ve yaygın Türkçe çizgi yazı tiplerinin adları: aile adı olarak yazılsalar da SHX dosyasıdır.</summary>
    [GeneratedRegex(
        @"^(roman[a-z]{0,4}|simplex|txt|monotxt|isoc[a-z]{0,3}\d?|complex|italic[ct]?|script[sc]|gothic[egi]|greek[cs]|cyril(lic|tlc)|sy(astro|map|math|meteo|music)|univch?|ltypeshp|wturkce)$",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex ShxName();

    [GeneratedRegex(@"[^a-z0-9]")]
    private static partial Regex NonAlphanumeric();

    private static readonly Dictionary<string, string> ByKey = KnownFamilies.ToDictionary(Key);

    private static string Key(string name) => NonAlphanumeric().Replace(name.ToLowerInvariant(), "");

    /// <summary>
    /// Görüntüleyicinin kullanacağı ad: SHX dosyaları küçük harfli dosya adıyla ("romansta.shx"), TrueType aileleri
    /// doğru yazımıyla. Boşluk, noktalama ve büyük/küçük harf farkı yok sayılır; bulunamazsa beş ve daha uzun adlarda
    /// bir, dokuz ve daha uzun adlarda iki harflik yazım hatası (eksik, fazla, yanlış ya da yer değiştirmiş harf)
    /// tek bir bilinen aileye uyuyorsa o aile alınır.
    /// </summary>
    public static string Canonical(string name)
    {
        name = name.Trim();
        // "@Ad": Doğu Asya yazı tiplerinin dikey yazı varyantı; yatay yazıda aynı ailedir.
        if (name.StartsWith('@'))
        {
            name = name[1..].TrimStart();
        }

        if (name.Length == 0)
        {
            return name;
        }

        if (DxfParser.IsShxFont(name))
        {
            return name.ToLowerInvariant();
        }

        if (ShxName().IsMatch(name))
        {
            return name.ToLowerInvariant() + ".shx";
        }

        var key = Key(name);
        if (key.Length == 0)
        {
            return name;
        }

        if (ByKey.TryGetValue(key, out var exact))
        {
            return exact;
        }

        if (key.Length < 5)
        {
            return name;
        }

        var allowed = key.Length >= 9 ? 2 : 1;
        string? best = null;
        var bestDistance = int.MaxValue;
        var tie = false;
        foreach (var (candidateKey, family) in ByKey)
        {
            if (Math.Abs(candidateKey.Length - key.Length) > allowed)
            {
                continue;
            }

            var d = Distance(key, candidateKey, allowed);
            if (d > allowed)
            {
                continue;
            }

            if (d < bestDistance)
            {
                (best, bestDistance, tie) = (family, d, false);
            }
            else if (d == bestDistance)
            {
                tie = true;
            }
        }
        // İki aileye eşit uzaklıktaysa hangisi kastedildiği bilinemez: ad olduğu gibi kalır.
        return best is not null && !tie ? best : name;
    }

    /// <summary>Damerau-Levenshtein uzaklığı (komşu harflerin yer değiştirmesi bir hata sayılır); <paramref name="limit"/> aşılınca erken biter.</summary>
    private static int Distance(string a, string b, int limit)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            var rowMin = int.MaxValue;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                var v = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    v = Math.Min(v, d[i - 2, j - 2] + 1);
                }

                d[i, j] = v;
                rowMin = Math.Min(rowMin, v);
            }
            if (rowMin > limit)
            {
                return rowMin;
            }
        }
        return d[a.Length, b.Length];
    }
}
