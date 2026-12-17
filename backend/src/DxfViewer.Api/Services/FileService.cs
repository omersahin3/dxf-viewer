using System.Text.RegularExpressions;
using DxfViewer.Api.Database;
using DxfViewer.Api.Dxf;
using DxfViewer.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace DxfViewer.Api.Services;

/// <summary>
/// Proje dosyaları: yükleme (DXF ya da PDF; PDF'e gömülü DXF çıkarılır), sürümleme, silme ve görüntüleyiciye açma.
/// </summary>
public sealed partial class FileService(
    DxfViewerDbContext db,
    IFileStore store,
    LocalUser user,
    TimeProvider clock,
    DxfPreparationWorker? dxfQueue = null
)
{
    /// <summary>Tek dosya ve PDF'ten çıkarılan DXF için boyut sınırı.</summary>
    public const long MaxFileSize = 2L * 1024 * 1024 * 1024;

    /// <summary>
    /// Adın sonundaki revizyon eki: ayraçtan (boşluk, tire, alt çizgi ya da parantez) sonra R1, R2… ya da Rev, Revize,
    /// Revizyon (ardından isteğe bağlı numara), ör. "-R2", "-Revize", "_rev2", " Rev.3", " (Revize)", "-Revizyon 2".
    /// Ayraçsız ("PLANREV") ya da numarasız R ("KAT-R") ek sayılmaz.
    /// </summary>
    [GeneratedRegex(
        @"(?:[\s_-]+\(?|\s*\()(?:R\d+|REV(?:[İIı]ZE|[İIı]ZYON)?(?:[\s._-]*\d+)?)\)?$",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex RevisionSuffix();

    /// <summary>
    /// Aynı paftanın sürümlerini eşleştirmek için anahtar: uzantısız, revizyon ekleri atılmış, büyük harfli dosya adı.
    /// Ör. "MIM-01.pdf", "MIM-01-R2.pdf" ve "MIM-01-Revize.pdf" aynı paftanın sürümleridir. Arka arkaya ekler
    /// ("A-R1-Revize") de atılır. Ön yüzdeki <c>sheetKey</c> ile aynı kuraldır.
    /// </summary>
    public static string SheetKey(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName).Trim();
        for (var i = 0; i < 3 && RevisionSuffix().Match(name) is { Success: true, Index: > 0 } m; i++)
        {
            name = name[..m.Index].TrimEnd();
        }

        return name.ToUpperInvariant();
    }

    /// <summary>
    /// Dosyayı projeye ekler. DXF bozuksa ya da sürümü okunamıyorsa reddedilir. PDF'in içinde tek bir DXF varsa çıkarılıp
    /// görüntüleyicide o açılır; yoksa PDF pafta olarak gösterilir ve nedeni uyarı olarak döner. Aynı disiplinde aynı
    /// pafta adıyla yüklenen dosya yeni sürümdür; önceki sürüm arşive alınır (silinmez).
    /// </summary>
    public async Task<UploadResult> UploadAsync(int projectId, string fileName, Stream content)
    {
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == projectId)
            ?? throw new NotFoundException("Proje bulunamadı.");
        fileName = Path.GetFileName(fileName).Trim();
        if (fileName.Length is 0 or > 200)
        {
            throw new BusinessRuleException("Geçersiz dosya adı.");
        }

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!DxfParser.IsDxfFile(fileName) && extension != ".pdf")
        {
            throw new BusinessRuleException("Yalnızca DXF ve PDF dosyaları açılabilir.");
        }

        var stored = await store.SaveAsync(
            new LimitedStream(content, MaxFileSize, "Dosya 2 GB sınırını aşıyor."),
            $"projects/{project.Id}",
            extension
        );
        if (stored.Size == 0)
        {
            DeleteQuietly(stored.Key);
            throw new BusinessRuleException("Boş dosya yüklenemez.");
        }

        EmbeddedDxf? embedded = null;
        string? warning = null;
        if (DxfParser.IsDxfFile(fileName))
        {
            if (await CheckDxfAsync(stored.Key) is { } problem)
            {
                DeleteQuietly(stored.Key);
                throw new BusinessRuleException(problem);
            }
        }
        else
        {
            (embedded, warning, var rejected) = await ExtractEmbeddedDxfAsync(stored.Key, project.Id);
            if (rejected)
            {
                DeleteQuietly(stored.Key);
                throw new BusinessRuleException(warning!);
            }
        }

        var discipline = Disciplines.FromFileName(fileName);
        var key = SheetKey(fileName);
        var previousVersions = (
            await db.Files.Where(d => d.ProjectId == project.Id && d.Discipline == discipline).ToListAsync()
        )
            .Where(d => SheetKey(d.FileName) == key)
            .ToList();
        foreach (var d in previousVersions)
        {
            d.IsCurrent = false;
        }

        var file = new ProjectFile
        {
            ProjectId = project.Id,
            Discipline = discipline,
            FileName = fileName,
            Version = previousVersions.Count == 0 ? 1 : previousVersions.Max(d => d.Version) + 1,
            IsCurrent = true,
            Size = stored.Size,
            Sha256 = stored.Sha256,
            StorageKey = stored.Key,
            UploadedBy = user.Name,
            UploadedAt = clock.Now(),
            EmbeddedDxfName = embedded?.Name,
            EmbeddedDxfKey = embedded?.Stored.Key,
            EmbeddedDxfSize = embedded?.Stored.Size,
            EmbeddedDxfSha256 = embedded?.Stored.Sha256,
        };
        db.Files.Add(file);
        project.UpdatedAt = clock.Now();
        await db.SaveChangesAsync();
        // DXF çizimi görüntüleyici için arka planda hazırlanır.
        dxfQueue?.Add(file);
        return new UploadResult(file.Id, file.FileName, file.Version, file.Discipline, warning);
    }

    private sealed record EmbeddedDxf(string Name, StoredFile Stored);

    /// <summary>DXF'in yapı ve sürüm denetimi: sorun varsa kullanıcıya gösterilecek neden, yoksa null.</summary>
    private async Task<string?> CheckDxfAsync(string key)
    {
        await using var s = store.Open(key);
        if (DxfParser.CheckStructure(s) is { } problem)
        {
            return problem;
        }

        s.Position = 0;
        return DxfParser.ReadVersion(s) is null ? "DXF sürümü okunamadı: dosyanın başlığı (HEADER) bozuk." : null;
    }

    /// <summary>
    /// PDF'in içindeki DXF'i depoya çıkarır. PDF/A olması aranmaz: içinde tek bir DXF varsa o alınır. DXF bulunamaz ya da
    /// açılamazsa nedeni uyarı olarak döner ve PDF pafta olarak gösterilir; dosya PDF değilse <c>Rejected</c> döner.
    /// </summary>
    private async Task<(EmbeddedDxf? Dxf, string? Problem, bool Rejected)> ExtractEmbeddedDxfAsync(
        string pdfKey,
        int projectId
    )
    {
        const string ShownAsPdf = " Pafta PDF olarak gösterilir.";
        StoredFile extracted;
        string name;
        await using (var s = store.Open(pdfKey))
        {
            PdfDocument document;
            try
            {
                document = PdfDocument.Open(s);
            }
            catch (PdfException e) when (e.NotPdf)
            {
                return (null, "Dosya PDF değil.", true);
            }
            catch (PdfException e)
            {
                return (null, $"PDF okunamadı, gömülü DXF aranamadı: {e.Message}", false);
            }
            if (document.IsEncrypted)
            {
                return (null, "PDF şifreli, gömülü DXF aranamadı." + ShownAsPdf, false);
            }

            List<PdfEmbeddedFile> dxfs;
            try
            {
                dxfs = document.EmbeddedFiles().Where(ProjectPdf.IsDxf).ToList();
            }
            catch (Exception e) when (e is PdfException or InvalidDataException)
            {
                return (null, $"PDF okunamadı, gömülü DXF aranamadı: {e.Message}", false);
            }
            if (dxfs.Count == 0)
            {
                return (null, "PDF'te gömülü DXF yok." + ShownAsPdf, false);
            }

            if (dxfs.Count > 1)
            {
                return (
                    null,
                    $"PDF'te birden çok gömülü DXF var ({string.Join(", ", dxfs.Select(f => f.Name))})." + ShownAsPdf,
                    false
                );
            }

            name = dxfs[0].Name.Length > 0 ? dxfs[0].Name : "proje.dxf";
            try
            {
                await using var data = new LimitedStream(
                    document.OpenEmbeddedFile(dxfs[0]),
                    MaxFileSize,
                    "Gömülü DXF dosyası 2 GB sınırını aşıyor."
                );
                extracted = await store.SaveAsync(data, $"projects/{projectId}", ".dxf");
            }
            catch (Exception e) when (e is PdfException or InvalidDataException)
            {
                return (null, $"Gömülü DXF dosyası ({name}) açılamadı: {e.Message}" + ShownAsPdf, false);
            }
        }

        var problem = extracted.Size == 0 ? "boş" : await CheckDxfAsync(extracted.Key);
        if (problem is null)
        {
            return (new EmbeddedDxf(name, extracted), null, false);
        }

        DeleteQuietly(extracted.Key);
        return (null, $"Gömülü DXF dosyası ({name}) okunamıyor: {problem}" + ShownAsPdf, false);
    }

    /// <summary>Okunan bayt sayısını sınırlar: dosyanın ve açılmış (sıkıştırması çözülmüş) gömülü dosyanın boyut sınırı.</summary>
    private sealed class LimitedStream(Stream inner, long limit, string message) : Stream
    {
        private long _read;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => _read;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
            Count(await inner.ReadAsync(buffer, ct));

        private int Count(int n)
        {
            _read += n;
            if (_read > limit)
            {
                throw new BusinessRuleException(message);
            }

            return n;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private void DeleteQuietly(string? key)
    {
        if (key is null)
        {
            return;
        }

        try
        {
            store.Delete(key);
        }
        catch (IOException)
        { /* Dosya başka bir süreçte açık olabilir; depoda artık kalır. */
        }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Dosyanın bu sürümünü notlarıyla birlikte siler. Güncel sürüm silinirse paftanın bir önceki sürümü güncel olur.
    /// </summary>
    public async Task DeleteAsync(int fileId)
    {
        var d = await db.Files.FirstOrDefaultAsync(x => x.Id == fileId)
            ?? throw new NotFoundException("Dosya bulunamadı.");
        if (d.IsCurrent)
        {
            var key = SheetKey(d.FileName);
            var previous = (
                await db
                    .Files.Where(x => x.ProjectId == d.ProjectId && x.Discipline == d.Discipline && x.Id != d.Id)
                    .ToListAsync()
            )
                .Where(x => SheetKey(x.FileName) == key)
                .MaxBy(x => x.Version);
            if (previous is not null)
            {
                previous.IsCurrent = true;
            }
        }
        db.Markups.RemoveRange(db.Markups.Where(m => m.FileId == d.Id));
        db.Files.Remove(d);
        await db.SaveChangesAsync();
        DeleteStored([d]);
    }

    /// <summary>Dosyaların içeriğini depodan siler (kayıtları silindikten sonra).</summary>
    public void DeleteStored(IEnumerable<ProjectFile> files)
    {
        foreach (var d in files)
        {
            DeleteQuietly(d.StorageKey);
            DeleteQuietly(d.EmbeddedDxfKey);
        }
    }

    public async Task<List<FileDto>> ListAsync(int projectId)
    {
        if (!await db.Projects.AnyAsync(p => p.Id == projectId))
        {
            throw new NotFoundException("Proje bulunamadı.");
        }

        var files = await db
            .Files.AsNoTracking()
            .Where(d => d.ProjectId == projectId)
            .OrderBy(d => d.Discipline)
            .ThenBy(d => d.FileName)
            .ThenByDescending(d => d.Version)
            .ToListAsync();
        return files
            .Select(d =>
            {
                var dto = new FileDto(
                    d.Id,
                    d.Discipline,
                    d.FileName,
                    d.Version,
                    d.IsCurrent,
                    d.Size,
                    d.Sha256,
                    d.UploadedBy,
                    d.UploadedAt
                )
                {
                    HasDxf = d.DxfKey is not null,
                    EmbeddedDxfName = d.EmbeddedDxfName,
                    EmbeddedDxfSize = d.EmbeddedDxfSize,
                };
                return dxfQueue?.GetStatus(d.Id, d.DxfSha256) is { } h
                    ? dto with
                    {
                        ViewerReadiness = h.Status,
                        ViewerError = h.Error,
                    }
                    : dto;
            })
            .ToList();
    }

    public async Task<(ProjectFile File, Stream Content)> OpenAsync(int fileId)
    {
        var d = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fileId)
            ?? throw new NotFoundException("Dosya bulunamadı.");
        return (d, store.Open(d.StorageKey));
    }

    /// <summary>
    /// Görüntüleyici için DXF çizimi: DXF dosyasının kendisi ya da PDF'ten çıkarılan gömülü DXF; ayrıştırma sonucu
    /// önbellekten paylaşılır.
    /// </summary>
    public async Task<(ProjectFile File, DxfView View)> DxfAsync(int fileId, DxfCache cache)
    {
        var d = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fileId)
            ?? throw new NotFoundException("Dosya bulunamadı.");
        if (d.DxfKey is not { } key || d.DxfSha256 is not { } sha)
        {
            throw new BusinessRuleException("Dosyada DXF çizimi yok.");
        }

        try
        {
            return (d, await cache.GetAsync(d.Id, sha, () => store.Open(key)));
        }
        catch (DxfException e)
        {
            throw new BusinessRuleException("DXF okunamadı: " + e.Message);
        }
    }

    /// <summary>PDF'ten çıkarılan gömülü DXF dosyasının içeriği (indirme için).</summary>
    public async Task<(string FileName, Stream Content)> OpenEmbeddedDxfAsync(int fileId)
    {
        var d = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fileId)
            ?? throw new NotFoundException("Dosya bulunamadı.");
        if (d.EmbeddedDxfKey is null)
        {
            throw new NotFoundException("Dosyada gömülü DXF yok.");
        }

        return (d.EmbeddedDxfName ?? Path.ChangeExtension(d.FileName, ".dxf"), store.Open(d.EmbeddedDxfKey));
    }
}
