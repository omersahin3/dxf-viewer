using System.Text;
using System.Text.RegularExpressions;

namespace DxfViewer.Api.Dxf;

public sealed record PdfInfo(
    bool HasValidHeader,
    string? Version,
    bool HasEof,
    bool IsEncrypted,
    int? PdfAPart,
    string? PdfAConformance,
    int EstimatedPageCount
);

/// <summary>
/// PDF dosyasının yapısal ön incelemesi: başlık, sürüm, şifreleme ve XMP içindeki PDF/A tanımlayıcısı
/// (pdfaid:part / pdfaid:conformance). Tam PDF/A uygunluk doğrulaması üretimde veraPDF gibi bir
/// doğrulayıcı ile yapılmalıdır; bu inceleme hızlı ön kontrol içindir.
/// </summary>
public static partial class PdfInspector
{
    private const int ChunkSize = 1 << 20;
    private const int Overlap = 512;

    [GeneratedRegex(@"pdfaid:part\s*(?:=\s*[""']|>)\s*(\d)", RegexOptions.IgnoreCase)]
    private static partial Regex PdfAPartPattern();

    [GeneratedRegex(@"pdfaid:conformance\s*(?:=\s*[""']|>)\s*([ABUabu])", RegexOptions.IgnoreCase)]
    private static partial Regex PdfAConformancePattern();

    [GeneratedRegex(@"/Encrypt\s")]
    private static partial Regex PasswordPattern();

    [GeneratedRegex(@"/Type\s*/Page[^s]")]
    private static partial Regex PagePattern();

    public static PdfInfo Inspect(Stream stream)
    {
        var start = new byte[16];
        var n = stream.Read(start, 0, start.Length);
        var title = Encoding.Latin1.GetString(start, 0, n);
        var valid = title.StartsWith("%PDF-", StringComparison.Ordinal);
        string? version = valid && title.Length >= 8 ? title.Substring(5, 3) : null;

        stream.Seek(0, SeekOrigin.Begin);
        var buffer = new byte[ChunkSize + Overlap];
        var previous = 0;
        var isEncrypted = false;
        int? part = null;
        string? conformance = null;
        var page = 0;
        var end = "";
        int loaded;
        while ((loaded = stream.Read(buffer, previous, ChunkSize)) > 0)
        {
            var total = previous + loaded;
            var text = Encoding.Latin1.GetString(buffer, 0, total);

            if (!isEncrypted && PasswordPattern().IsMatch(text))
            {
                isEncrypted = true;
            }

            if (part is null && PdfAPartPattern().Match(text) is { Success: true } mp)
            {
                part = mp.Groups[1].Value[0] - '0';
            }

            if (conformance is null && PdfAConformancePattern().Match(text) is { Success: true } cm)
            {
                conformance = cm.Groups[1].Value.ToUpperInvariant();
            }
            // Tamamı önceki parçadan taşınan örtüşme bölgesinde kalan eşleşmeler zaten sayıldı.
            page += PagePattern().Matches(text).Count(m => m.Index + m.Length > previous);
            end = text;

            previous = Math.Min(Overlap, total);
            Buffer.BlockCopy(buffer, total - previous, buffer, 0, previous);
        }
        var eof = end.IndexOf("%%EOF", Math.Max(0, end.Length - 1024), StringComparison.Ordinal) >= 0;

        return new PdfInfo(valid, version, eof, isEncrypted, part, conformance, page);
    }
}
