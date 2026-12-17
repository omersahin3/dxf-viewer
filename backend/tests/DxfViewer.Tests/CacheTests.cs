using System.Text;
using DxfViewer.Api.Dxf;
using DxfViewer.Api.Models;
using DxfViewer.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace DxfViewer.Tests;

public sealed class CacheTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "dxf-viewer-cache-" + Guid.NewGuid().ToString("N")
    );

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException) { }
    }

    /// <summary>Tüm isteğe bağlı alanları kullanan çizim: renk, kapalı çizgi, yay açıları, dönük yazı, tarama halkaları ve deseni.</summary>
    private static readonly byte[] MixedDxf = Encoding.UTF8.GetBytes(
        "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1015\n9\n$INSUNITS\n70\n6\n0\nENDSEC\n"
            + "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nLAYER\n0\nLAYER\n2\nYAPI\n62\n-3\n70\n1\n0\nENDTAB\n0\nENDSEC\n"
            + "0\nSECTION\n2\nENTITIES\n"
            + "0\nLWPOLYLINE\n8\nYAPI\n62\n5\n70\n1\n10\n0\n20\n0\n10\n18\n20\n0\n10\n18\n20\n20\n10\n0\n20\n20\n"
            + "0\nARC\n8\nKAPI\n10\n1\n20\n2\n40\n0.9\n50\n0\n51\n90\n"
            + "0\nTEXT\n8\nMAHAL\n10\n3\n20\n4\n40\n0.3\n50\n30\n1\nSALON 31,6 m²\n"
            + "0\nHATCH\n8\nT\n2\nANSI31\n70\n0\n91\n2\n"
            + "92\n3\n72\n0\n73\n1\n93\n4\n10\n0\n20\n0\n10\n10\n20\n0\n10\n10\n20\n10\n10\n0\n20\n10\n97\n0\n"
            + "92\n2\n72\n0\n73\n1\n93\n3\n10\n2\n20\n2\n10\n4\n20\n2\n10\n3\n20\n4\n97\n0\n75\n0\n"
            + "0\nENDSEC\n0\nEOF\n"
    );

    private static void AssertSameDrawing(DxfDrawing a, DxfDrawing b)
    {
        Assert.Equal(
            (a.Version, a.Unit, a.UnsupportedEntityCount, a.BlockReferenceCount),
            (b.Version, b.Unit, b.UnsupportedEntityCount, b.BlockReferenceCount)
        );
        Assert.Equal(
            a.Layers.Select(k => (k.Name, k.Color, k.IsOff, k.IsFrozen)),
            b.Layers.Select(k => (k.Name, k.Color, k.IsOff, k.IsFrozen))
        );
        Assert.Equal(a.Entities.Count, b.Entities.Count);
        for (var i = 0; i < a.Entities.Count; i++)
        {
            DxfEntity x = a.Entities[i],
                y = b.Entities[i];
            Assert.Equal(x with { Points = [], Rings = null }, y with { Points = [], Rings = null });
            Assert.Equal(x.Points, y.Points);
            Assert.Equal(x.Rings ?? [], y.Rings ?? []);
        }
    }

    [Fact]
    public void Binary_record_round_trips_drawing()
    {
        foreach (var bytes in new[] { MixedDxf, SampleFiles.Dxf(new DxfSampleOptions()) })
        {
            var original = DxfParser.Parse(new MemoryStream(bytes));
            var entry = new MemoryStream();
            DxfBinary.Write(original, entry);
            entry.Position = 0;
            var loaded = DxfBinary.Read(entry)!;
            AssertSameDrawing(original, loaded);
            // Katman adları okunan çizimde de tek örnek olarak paylaşılır.
            var layers = loaded.Entities.GroupBy(v => v.Layer).ToList();
            Assert.All(layers, g => Assert.All(g, v => Assert.Same(g.First().Layer, v.Layer)));
        }
    }

    [Fact]
    public void Record_from_another_version_is_ignored()
    {
        var entry = new MemoryStream();
        DxfBinary.Write(DxfParser.Parse(new MemoryStream(MixedDxf)), entry);
        var bytes = entry.ToArray();
        BitConverter.GetBytes(DxfBinary.Version + 1).CopyTo(bytes, 4); // imzadan sonraki sürüm alanı
        Assert.Null(DxfBinary.Read(new MemoryStream(bytes)));
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(25);
        }

        Assert.True(condition(), "Beklenen durum 5 sn içinde oluşmadı.");
    }

    [Fact]
    public async Task Old_versions_are_pruned_but_new_record_stays_with_forward_slash_root()
    {
        const string Sha = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";
        // Önbellek klasörü ayarda "C:/…" biçiminde verilmiş olabilir.
        var root = _root.Replace('\\', '/');
        Directory.CreateDirectory(Path.Combine(_root, "dxf"));
        var old = Path.Combine(_root, "dxf", $"{Sha}.v1.dxfc");
        await File.WriteAllBytesAsync(old, [1, 2, 3], TestContext.Current.CancellationToken);
        var cache = new DxfCache(NullLogger<DxfCache>.Instance, root);
        await cache.GetAsync(1, Sha, () => new MemoryStream(MixedDxf));
        await WaitUntil(() => !File.Exists(old));
        Assert.True(cache.ExistsOnDisk(Sha));
    }

    [Fact]
    public async Task Cache_writes_parsed_drawing_to_disk_and_loads_it_back()
    {
        const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        var first = new DxfCache(NullLogger<DxfCache>.Instance, _root);
        Assert.Equal(DxfReadiness.None, first.GetStatus(1, Sha));
        var g = await first.GetAsync(1, Sha, () => new MemoryStream(MixedDxf));
        await WaitUntil(() => first.ExistsOnDisk(Sha));

        // Yeni süreç (ör. sunucu yeniden başladı): dosya hiç açılmadan disk kaydından yüklenir.
        var second = new DxfCache(NullLogger<DxfCache>.Instance, _root);
        Assert.Equal(DxfReadiness.Ready, second.GetStatus(1, Sha));
        var y = await second.GetAsync(1, Sha, () => throw new InvalidOperationException("Dosya açılmamalıydı."));
        AssertSameDrawing(g.Drawing, y.Drawing);
        Assert.Equal(g.Regions, y.Regions);
    }

    [Fact]
    public async Task Queue_prepares_uploaded_dxf_and_reports_errors()
    {
        var store = new LocalFileStore(Path.Combine(_root, "files"));
        var cache = new DxfCache(NullLogger<DxfCache>.Instance, Path.Combine(_root, "onbellek"));
        var queue = new DxfPreparationWorker(cache, store, NullLogger<DxfPreparationWorker>.Instance);
        await queue.StartAsync(CancellationToken.None);
        try
        {
            async Task<ProjectFile> Upload(int id, string name, byte[] content)
            {
                var k = await store.SaveAsync(new MemoryStream(content), "test", Path.GetExtension(name));
                return new ProjectFile
                {
                    Id = id,
                    FileName = name,
                    Sha256 = k.Sha256,
                    StorageKey = k.Key,
                };
            }
            var valid = await Upload(1, "VAZ-01.dxf", MixedDxf);
            var corrupt = await Upload(2, "VAZ-02.dxf", "bu bir dxf degil\nx\n"u8.ToArray());
            var pdf = await Upload(3, "MIM-01.pdf", SampleFiles.Pdf("a", "b"));
            // PDF/A'dan çıkarılan DXF: hazırlık gömülü DXF'in özetiyle yapılır.
            var project = await Upload(4, "STA-01.pdf", SampleFiles.Pdf("a", "b"));
            var embedded = await store.SaveAsync(
                new MemoryStream(SampleFiles.Dxf(new DxfSampleOptions { BuildingWidth = 11 })),
                "test",
                ".dxf",
                TestContext.Current.CancellationToken
            );
            project.EmbeddedDxfKey = embedded.Key;
            project.EmbeddedDxfSha256 = embedded.Sha256;
            queue.Add(valid);
            queue.Add(corrupt);
            queue.Add(pdf);
            queue.Add(project);

            Assert.Null(queue.GetStatus(pdf.Id, pdf.DxfSha256));
            await WaitUntil(() =>
                cache.ExistsOnDisk(valid.Sha256)
                && cache.ExistsOnDisk(embedded.Sha256)
                && queue.GetStatus(corrupt.Id, corrupt.DxfSha256)?.Error is not null
            );
            Assert.Equal(DxfReadiness.Ready, queue.GetStatus(valid.Id, valid.DxfSha256)!.Status);
            Assert.Equal(DxfReadiness.Ready, queue.GetStatus(project.Id, project.DxfSha256)!.Status);
            var h = queue.GetStatus(corrupt.Id, corrupt.DxfSha256)!;
            Assert.Equal(DxfReadiness.Error, h.Status);
            Assert.Contains("ASCII DXF", h.Error);
        }
        finally
        {
            await queue.StopAsync(CancellationToken.None);
        }
    }
}
