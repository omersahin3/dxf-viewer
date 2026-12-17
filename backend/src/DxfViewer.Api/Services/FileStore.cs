using System.Security.Cryptography;

namespace DxfViewer.Api.Services;

public sealed record StoredFile(string Key, long Size, string Sha256);

/// <summary>
/// Proje dosyaları için nesne deposu soyutlaması. Üretimde S3 uyumlu nesne depolama ile,
/// geliştirmede yerel dosya sistemi ile gerçekleştirilir. Nesneler değiştirilemez:
/// her yükleme yeni bir anahtar üretir, mevcut nesnelerin üzerine yazılmaz.
/// </summary>
public interface IFileStore
{
    Task<StoredFile> SaveAsync(Stream content, string prefix, string extension, CancellationToken ct = default);
    Stream Open(string key);

    /// <summary>Yalnızca hiçbir kayda bağlanmamış (reddedilen) yüklemeleri temizlemek için kullanılır.</summary>
    void Delete(string key);
}

public sealed class LocalFileStore : IFileStore
{
    private readonly string _root;

    public LocalFileStore(string root)
    {
        _root = Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
    }

    public async Task<StoredFile> SaveAsync(
        Stream content,
        string prefix,
        string extension,
        CancellationToken ct = default
    )
    {
        var key = $"{prefix.Trim('/')}/{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        var path = ResolvePath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long size = 0;
        var buffer = new byte[81920];
        try
        {
            await using var target = new FileStream(
                path,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                buffer.Length,
                useAsync: true
            );
            int n;
            while ((n = await content.ReadAsync(buffer, ct)) > 0)
            {
                sha.AppendData(buffer, 0, n);
                await target.WriteAsync(buffer.AsMemory(0, n), ct);
                size += n;
            }
        }
        catch
        {
            // Kaynak okunurken hata (ör. bozuk sıkıştırılmış veri, bağlantı kopması): yarım nesne bırakılmaz.
            try
            {
                File.Delete(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
        return new StoredFile(key, size, Convert.ToHexStringLower(sha.GetHashAndReset()));
    }

    public Stream Open(string key) => new FileStream(ResolvePath(key), FileMode.Open, FileAccess.Read, FileShare.Read);

    public void Delete(string key) => File.Delete(ResolvePath(key));

    private string ResolvePath(string key)
    {
        var path = Path.GetFullPath(Path.Combine(_root, key));
        if (!path.StartsWith(_root, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Geçersiz depolama anahtarı.");
        }

        return path;
    }
}
