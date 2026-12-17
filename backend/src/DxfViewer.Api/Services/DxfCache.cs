using System.Diagnostics;
using DxfViewer.Api.Dxf;
using DxfViewer.Api.Models;

namespace DxfViewer.Api.Services;

/// <summary>
/// Görüntüleyici için ayrıştırılmış DXF çizimlerini tutar. Önce bellek (en son kullanılan birkaç
/// çizim), sonra diskteki ikili kayıt (<see cref="DxfBinary"/>) denenir; ikisi de yoksa dosya ayrıştırılır ve kayıt
/// diske yazılır. Yüklenen dosyalar değiştirilemediğinden bellekte dosya kimliği ve özeti, diskte içerik özeti (SHA-256)
/// anahtardır; aynı dosya için eş zamanlı istekler tek bir hazırlığı bekler.
/// Üretimde disk kaydı nesne depolamadaki türetilmiş veri alanına taşınır.
/// </summary>
public sealed class DxfCache(ILogger<DxfCache> log, string? diskRoot = null)
{
    private const int MaxDrawings = 4;
    private readonly Dictionary<(int FileId, string Sha256), (Task<DxfView> Job, long LastAccess)> _entries = [];
    private readonly Lock _lock = new();

    public async Task<DxfView> GetAsync(int fileId, string sha256, Func<Stream> open)
    {
        Task<DxfView> job;
        lock (_lock)
        {
            if (_entries.TryGetValue((fileId, sha256), out var entry))
            {
                job = entry.Job;
            }
            else
            {
                if (_entries.Count >= MaxDrawings)
                {
                    _entries.Remove(_entries.MinBy(k => k.Value.LastAccess).Key);
                }

                job = Task.Run(() => Prepare(fileId, sha256, open));
            }
            _entries[(fileId, sha256)] = (job, Environment.TickCount64);
        }

        try
        {
            return await job;
        }
        catch
        {
            lock (_lock)
            {
                if (_entries.TryGetValue((fileId, sha256), out var k) && k.Job == job)
                {
                    _entries.Remove((fileId, sha256));
                }
            }

            throw;
        }
    }

    /// <summary>Çizim bellekte ya da diskte hazır mı, şu anda hazırlanıyor mu.</summary>
    public DxfReadiness GetStatus(int fileId, string sha256)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue((fileId, sha256), out var k))
            {
                return k.Job.IsCompletedSuccessfully ? DxfReadiness.Ready
                    : k.Job.IsCompleted ? DxfReadiness.None
                    : DxfReadiness.Preparing;
            }
        }

        return DiskPath(sha256) is { } path && File.Exists(path) ? DxfReadiness.Ready : DxfReadiness.None;
    }

    /// <summary>Çizimin disk kaydı var mı (arka plan hazırlığı bunu üretir).</summary>
    public bool ExistsOnDisk(string sha256) => DiskPath(sha256) is { } path && File.Exists(path);

    private string? DiskPath(string sha256) =>
        diskRoot is null || sha256.Length < 16
            ? null
            : Path.Combine(diskRoot, "dxf", $"{sha256}.v{DxfBinary.Version}.dxfc");

    private DxfView Prepare(int fileId, string sha256, Func<Stream> open)
    {
        var lifetime = Stopwatch.StartNew();
        var path = DiskPath(sha256);
        if (path is not null && File.Exists(path))
        {
            try
            {
                using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
                if (DxfBinary.Read(f) is { } cached)
                {
                    var g = new DxfView(cached);
                    log.LogInformation(
                        "DXF {FileId} disk kaydından yüklendi: {EntityCount} varlık, {ElapsedMs} ms",
                        fileId,
                        cached.Entities.Count,
                        lifetime.ElapsedMilliseconds
                    );
                    return g;
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException)
            {
                log.LogWarning(e, "DXF {FileId} disk kaydı okunamadı; dosya yeniden ayrıştırılıyor", fileId);
            }
        }

        DxfDrawing drawing;
        using (var stream = open())
        {
            drawing = DxfParser.Parse(stream);
        }

        var view = new DxfView(drawing);
        log.LogInformation(
            "DXF {FileId} ayrıştırıldı: {EntityCount} varlık, {SheetCount} pafta, {ElapsedMs} ms",
            fileId,
            drawing.Entities.Count,
            view.Regions.Count,
            lifetime.ElapsedMilliseconds
        );
        // Disk kaydı büyük çizimlerde birkaç saniye sürer; çizimi bekleyen isteği geciktirmemek için arka planda yazılır.
        if (path is not null)
        {
            _ = Task.Run(() => WriteToDisk(fileId, drawing, path));
        }

        return view;
    }

    /// <summary>Geçici dosyaya yazıp yeniden adlandırır: yarım kalan yazma bozuk kayıt bırakmaz.</summary>
    private void WriteToDisk(int fileId, DxfDrawing drawing, string path)
    {
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            {
                DxfBinary.Write(drawing, f);
            }

            File.Move(temp, path, overwrite: true);
            // Ayrıştırıcının eski sürümleriyle yazılmış kayıtlar artık okunmaz. Yollar olağan biçimde karşılaştırılır:
            // önbellek klasörü "C:/…" gibi farklı ayraçla verilse de yeni yazılan kayıt silinmez.
            var current = Path.GetFullPath(path);
            foreach (
                var old in Directory.EnumerateFiles(
                    Path.GetDirectoryName(current)!,
                    Path.GetFileName(current).Split(".v")[0] + ".v*.dxfc"
                )
            )
            {
                if (!Path.GetFullPath(old).Equals(current, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(old);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.LogWarning(e, "DXF {FileId} disk kaydı yazılamadı", fileId);
            try
            {
                File.Delete(temp);
            }
            catch (IOException) { }
        }
    }
}
