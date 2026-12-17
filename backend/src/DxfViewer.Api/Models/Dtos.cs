namespace DxfViewer.Api.Models;

/// <param name="FileCount">Güncel dosya sayısı (eski sürümler sayılmaz).</param>
public sealed record ProjectDto(int Id, string Name, DateTime CreatedAt, DateTime UpdatedAt, int FileCount);

public sealed record FileDto(
    int Id,
    string Discipline,
    string FileName,
    int Version,
    bool IsCurrent,
    long Size,
    string Sha256,
    string UploadedBy,
    DateTime UploadedAt
)
{
    /// <summary>DXF çizimi olan dosyalarda görüntüleme için hazırlık durumu (arka planda ayrıştırma); diğer dosyalarda boş.</summary>
    public DxfReadiness? ViewerReadiness { get; init; }

    public string? ViewerError { get; init; }

    /// <summary>Dosya DXF'tir ya da içinden DXF çıkarılmıştır: görüntüleyici DXF görünümünde açar.</summary>
    public bool HasDxf { get; init; }

    /// <summary>PDF/A'dan çıkarılan gömülü DXF dosyasının adı ve boyutu.</summary>
    public string? EmbeddedDxfName { get; init; }

    public long? EmbeddedDxfSize { get; init; }
}

/// <param name="Warning">Dosya yüklendi ama dikkat edilmesi gereken bir durum var (ör. PDF'te gömülü DXF yok).</param>
public sealed record UploadResult(int Id, string FileName, int Version, string Discipline, string? Warning);

/// <summary>DXF çiziminin görüntüleme için hazırlık durumu (arka planda ayrıştırma).</summary>
public enum DxfReadiness
{
    None,
    Queued,
    Preparing,
    Ready,
    Error,
}
