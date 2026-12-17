using System.Globalization;

namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    /// <summary>1'den farklı, pozitif genişlik çarpanı; değilse boş (varsayılan 1).</summary>
    private static double? WidthFactor(double? value) => value is > 0 and var w && Math.Abs(w - 1) > 1e-9 ? w : null;

    /// <summary>Yazı stili: genişlik çarpanı, yazı tipi ve sabit yükseklik (0: yazının kendi yüksekliği).</summary>
    private sealed record TextStyle(double Width, TextFont? Font, double Height = 0);

    /// <summary>Yazı tipi; ailesi boşsa (bilinmeyen) görüntüleyicinin varsayılanı kullanılır. Aile adı ham (çözülmemiş); SHX'te dosya adı.</summary>
    private readonly record struct TextFont(string? Family, bool Bold, bool Italic);

    /// <summary>Windows'un eski dil takma adları: "Arial Tur" = Arial'in Türkçe karakter kümesi.</summary>
    private static readonly System.Text.RegularExpressions.Regex CharsetSuffix = new(
        @"\s+(Tur|CE|Cyr|Greek|Baltic)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase
    );

    /// <summary>Stilde aile adı yoksa yazı tipi dosyasından tanınan aileler (dosya adı → aile, kalın, italik).</summary>
    private static readonly Dictionary<string, TextFont> FontFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["arial"] = new("Arial", false, false),
        ["arialbd"] = new("Arial", true, false),
        ["ariali"] = new("Arial", false, true),
        ["arialbi"] = new("Arial", true, true),
        ["arialn"] = new("Arial Narrow", false, false),
        ["arialnb"] = new("Arial Narrow", true, false),
        ["times"] = new("Times New Roman", false, false),
        ["timesbd"] = new("Times New Roman", true, false),
        ["timesi"] = new("Times New Roman", false, true),
        ["timesbi"] = new("Times New Roman", true, true),
        ["calibri"] = new("Calibri", false, false),
        ["calibrib"] = new("Calibri", true, false),
        ["verdana"] = new("Verdana", false, false),
        ["tahoma"] = new("Tahoma", false, false),
        ["cour"] = new("Courier New", false, false),
        ["gothic"] = new("Century Gothic", false, false),
        ["segoeui"] = new("Segoe UI", false, false),
        ["segoeuil"] = new("Segoe UI Light", false, false),
        ["swiss"] = new("Swis721 BT", false, false),
        ["swissb"] = new("Swis721 BT", true, false),
        ["swissc"] = new("Swis721 Cn BT", false, false),
        ["swisscb"] = new("Swis721 Cn BT", true, false),
        ["swisscl"] = new("Swis721 LtCn BT", false, false),
    };

    /// <summary>
    /// Yazı stilinin yazı tipi: AutoCAD TrueType stillerinde aile adını ve kalın/italik bayraklarını ACAD genişletilmiş
    /// verisine yazar (1000, 1071: 0x2000000 kalın, 0x1000000 italik); yoksa yazı tipi dosyasından (3) tanınır.
    /// </summary>
    private static TextFont? StyleFont(List<(int Code, string Value)> fields)
    {
        var acad = false;
        string? family = null;
        var flags = 0L;
        foreach (var (code, value) in fields)
        {
            if (code == 1001)
            {
                acad = value == "ACAD";
            }
            else if (acad && code == 1000 && family is null)
            {
                family = value;
            }
            else if (acad && code == 1071)
            {
                long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out flags);
            }
        }
        return !string.IsNullOrWhiteSpace(family)
            ? new TextFont(family, (flags & 0x2000000) != 0, (flags & 0x1000000) != 0)
            : FontFile(StringValue(fields, 3));
    }

    /// <summary>
    /// Yazı tipi dosyasının ailesi. AutoCAD'in çizgi yazı tiplerinde (SHX; uzantısız adlar da öyle aranır) aile,
    /// dosyanın küçük harfli adıdır ("romans.shx"): görüntüleyici yazı tipini sunucudan ister. Tanınmayanlarda boş.
    /// </summary>
    private static TextFont FontFile(string? file)
    {
        var name = Path.GetFileNameWithoutExtension(file?.Trim() ?? "");
        if (FontFiles.TryGetValue(name, out var known))
        {
            return known;
        }

        if (name.Length == 0)
        {
            return default;
        }
        // Bilinmeyen TrueType dosyalarının adı çoğunlukla ailenin adıdır ("MS PGothic.ttf").
        return Path.GetExtension(file!.Trim()).ToLowerInvariant() switch
        {
            ".ttf" or ".ttc" or ".otf" => new TextFont(name, false, false),
            ".shx" or "" => new TextFont(name.ToLowerInvariant() + ".shx", false, false),
            _ => default,
        };
    }

    /// <summary>Yazı tipi adı AutoCAD çizgi yazı tipi (SHX) mi.</summary>
    public static bool IsShxFont(string? font) => font?.EndsWith(".shx", StringComparison.OrdinalIgnoreCase) == true;
}
