using System.Text;

namespace DxfViewer.Api.Dxf;

public static partial class DxfParser
{
    /// <summary>Çizimin kod sayfası ($DWGCODEPAGE): eski SHX yazı tiplerinde harfler bu kodlamadaki bayt değeriyle aranır.</summary>
    public static Encoding CodePageOf(DxfDrawing drawing) =>
        FindCodePage(drawing.Header.TryGetValue("$DWGCODEPAGE", out var k) && k.Count > 0 ? k[0].Value : null);

    /// <summary>AutoCAD'in \U+XXXX kaçışı: tam 4 onaltılık hane (ardından gelen harf metne aittir).</summary>
    private static readonly System.Text.RegularExpressions.Regex UnicodeEscape = new(
        @"\\U\+([0-9A-Fa-f]{4})",
        System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase
    );

    /// <summary>Geçersiz baytta hata veren UTF-8: metnin gerçekten UTF-8 olup olmadığını anlamak için.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true
    );

    static DxfParser() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>
    /// AutoCAD kod sayfası adı → kodlama: ANSI_1254 (Türkçe Windows), DOS857 (Türkçe DOS), ANSI_1252 vb.
    /// Tanınmayan ya da bildirilmemiş kod sayfasında Türkçe Windows (1254) varsayılır.
    /// </summary>
    private static Encoding FindCodePage(string? name)
    {
        var m = name is null
            ? null
            : System.Text.RegularExpressions.Regex.Match(
                name.Trim(),
                @"^(?:ANSI|DOS)_?(\d+)$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            );
        if (m is { Success: true } && int.TryParse(m.Groups[1].Value, out var no))
        {
            try
            {
                return Encoding.GetEncoding(no);
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException) { }
        }

        return Encoding.GetEncoding(1254);
    }
}
