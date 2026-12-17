namespace DxfViewer.Api.Dxf;

/// <summary>
/// DXF gömülü PDF/A proje dosyasının denetim sonucu. <see cref="Problem"/> boşsa dosya kabul edilir ve gömülü DXF
/// <see cref="Document"/> üzerinden <see cref="Dxf"/> ile açılır.
/// </summary>
public sealed record ProjectPdfInspection(
    string? Problem,
    PdfDocument? Document = null,
    PdfEmbeddedFile? Dxf = null,
    int? PdfAPart = null,
    string? PdfAConformance = null
)
{
    /// <summary>"PDF/A-3b" biçiminde tanım; PDF/A değilse null.</summary>
    public string? PdfAName => PdfAPart is { } part ? $"PDF/A-{part}{PdfAConformance?.ToLowerInvariant()}" : null;
}

/// <summary>
/// Proje dosyası denetimi (REQ-M05-04…06): dosya PDF/A olmalı, içine başka türden dosya gömülmesine izin veren
/// PDF/A-3 (ya da PDF/A-4f) olmalı ve içinde tek bir DXF dosyası bulunmalıdır. PDF/A uygunluğu XMP üst verisindeki
/// tanımlayıcıdan ve şifresizlikten anlaşılır; ISO 19005'in tam doğrulaması üretimde veraPDF gibi bir doğrulayıcıyla
/// yapılır. DXF'in sürüm ve yapı denetimi çıkarıldıktan sonra yapılır.
/// </summary>
public static class ProjectPdf
{
    public const string NotPdfA = "Dosya PDF/A formatında değildir.";
    public const string NoEmbeddedDxf = "PDF/A dosyasında gömülü DXF dosyası bulunamadı.";

    /// <summary>Gömülü dosya DXF mi: adı .dxf ile biter ya da MIME türü DXF'tir (ör. image/vnd.dxf).</summary>
    public static bool IsDxf(PdfEmbeddedFile f) =>
        DxfParser.IsDxfFile(f.Name) || f.MimeType?.Contains("dxf", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Dosyayı denetler; akış, dönen <see cref="ProjectPdfInspection.Document"/> kullanıldığı sürece açık kalmalıdır.
    /// </summary>
    public static ProjectPdfInspection Inspect(Stream pdf)
    {
        PdfDocument document;
        try
        {
            document = PdfDocument.Open(pdf);
        }
        catch (PdfException e)
        {
            return new(e.NotPdf ? $"{NotPdfA} {e.Message}" : $"Dosya bozuk ya da okunamıyor: {e.Message}");
        }

        if (document.IsEncrypted)
        {
            return new($"{NotPdfA} Dosya şifreli; PDF/A dosyaları şifrelenemez.");
        }

        try
        {
            if (document.PdfAIdentification() is not { } identification)
            {
                return new(
                    $"{NotPdfA} Dosyanın üst verisinde PDF/A tanımlayıcısı (pdfaid:part) yok; dosya PDF/A olarak kaydedilmemiş."
                );
            }

            var (part, conformance) = identification;

            var files = document.EmbeddedFiles();
            var dxfs = files.Where(IsDxf).ToList();
            if (dxfs.Count == 0)
            {
                return new(
                    files.Count == 0
                        ? NoEmbeddedDxf
                        : $"{NoEmbeddedDxf} Dosyadaki gömülü dosyalar: {string.Join(", ", files.Select(f => f.Name))}.",
                    document,
                    null,
                    part,
                    conformance
                );
            }

            if (dxfs.Count > 1)
            {
                return new(
                    $"PDF/A dosyasında birden çok gömülü DXF dosyası var ({string.Join(", ", dxfs.Select(f => f.Name))}); "
                        + "her proje dosyasına projenin tek DXF dosyası gömülmelidir.",
                    document,
                    null,
                    part,
                    conformance
                );
            }
            // PDF/A-1 ve PDF/A-2 içine PDF/A olmayan dosya gömülmesine izin vermez; DXF gömülü dosya bu sürümlere uymaz.
            if (part != 3 && !(part == 4 && conformance == "F"))
            {
                return new(
                    $"{NotPdfA} İçine DXF gömülebilen PDF/A-3 olmalıdır; dosya PDF/A-{part}{conformance?.ToLowerInvariant()} olarak "
                        + "işaretlenmiş ve bu sürüm başka türden dosya gömülmesine izin vermez.",
                    document,
                    dxfs[0],
                    part,
                    conformance
                );
            }

            return new(null, document, dxfs[0], part, conformance);
        }
        catch (Exception e) when (e is PdfException or InvalidDataException)
        {
            return new($"Dosya bozuk ya da okunamıyor: {e.Message}");
        }
    }
}
