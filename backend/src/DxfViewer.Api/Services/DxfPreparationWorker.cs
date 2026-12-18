using System.Collections.Concurrent;
using System.Threading.Channels;
using DxfViewer.Api.Models;

namespace DxfViewer.Api.Services;

/// <summary>Dosya listesinde gösterilen hazırlık durumu; <see cref="Error"/> yalnızca <see cref="DxfReadiness.Error"/> durumunda doludur.</summary>
public sealed record DxfReadinessInfo(DxfReadiness Status, string? Error = null);

/// <summary>
/// Yüklenen DXF çizimlerini arka planda hazırlar (ayrıştırma ve disk kaydı); görüntüleyici ilk
/// açılışta ayrıştırmayı beklemez. Prototipte süreç içi bir kuyruktur; üretimde RabbitMQ kuyruğu ve yatay ölçeklenen
/// işçi servisleriyle değiştirilir (PYP R-05). İşler sırayla yürütülür, çünkü büyük çizimlerin ayrıştırılması çok
/// bellek kullanır. Kuyrukta bekleyen işler süreç kapanınca kaybolur; o dosyalar ilk açılışta hazırlanır.
/// </summary>
public sealed class DxfPreparationWorker(DxfCache cache, IFileStore store, ILogger<DxfPreparationWorker> log)
    : BackgroundService
{
    private sealed record WorkItem(int FileId, string Sha256, string StorageKey);

    private readonly Channel<WorkItem> _queue = Channel.CreateUnbounded<WorkItem>(
        new UnboundedChannelOptions { SingleReader = true }
    );
    private readonly ConcurrentDictionary<int, byte> _pending = new();
    private readonly ConcurrentDictionary<int, Exception> _errors = new();

    /// <summary>Dosyanın DXF çizimini (DXF dosyası ya da PDF/A'dan çıkarılan gömülü DXF) kuyruğa ekler.</summary>
    public void Add(ProjectFile d)
    {
        if (
            d.DxfKey is not { } key
            || d.DxfSha256 is not { } sha
            || cache.ExistsOnDisk(sha)
            || !_pending.TryAdd(d.Id, 0)
        )
        {
            return;
        }
        // Kuyruk yalnızca süreç kapanırken yazmayı reddeder; dosya "bekliyor" durumunda takılı kalmamalı.
        if (!_queue.Writer.TryWrite(new WorkItem(d.Id, sha, key)))
        {
            _pending.TryRemove(d.Id, out _);
        }
    }

    /// <summary>Dosyanın DXF çiziminin hazırlık durumu (<paramref name="dxfSha256"/>: DXF içeriğinin özeti); DXF'i olmayan dosyalar için null.</summary>
    public DxfReadinessInfo? GetStatus(int fileId, string? dxfSha256)
    {
        if (dxfSha256 is null)
        {
            return null;
        }

        var status = cache.GetStatus(fileId, dxfSha256);
        if (status != DxfReadiness.None)
        {
            return new(status);
        }

        if (_pending.ContainsKey(fileId))
        {
            return new(DxfReadiness.Queued);
        }

        return _errors.TryGetValue(fileId, out var error)
            ? new(DxfReadiness.Error, error.Message)
            : new(DxfReadiness.None);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var (id, sha, key) in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                if (!cache.ExistsOnDisk(sha))
                {
                    await cache.GetAsync(id, sha, () => store.Open(key));
                }

                _errors.TryRemove(id, out _);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Bozuk dosya beklenen bir durumdur; ayrıntı kullanıcıya dosya listesinde, isteğin dilinde gösterilir.
                _errors[id] = e;
                log.LogWarning("DXF {FileId} hazırlanamadı: {Error}", id, e.Message);
            }
            finally
            {
                _pending.TryRemove(id, out _);
            }
        }
    }
}
