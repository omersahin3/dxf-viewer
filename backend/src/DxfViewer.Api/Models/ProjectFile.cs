using DxfViewer.Api.Dxf;

namespace DxfViewer.Api.Models;

/// <summary>
/// Projeye yüklenen dosyanın bir sürümü: DXF dosyası ya da PDF (içine DXF gömülü PDF/A-3 ya da yalnız pafta). Aynı
/// disiplinde aynı pafta adıyla (revizyon eki hariç) yüklenen dosya o paftanın yeni sürümüdür; eskisi arşivde kalır.
/// </summary>
public class ProjectFile
{
    public int Id { get; set; }
    public int ProjectId { get; set; }

    /// <summary>Disiplin kodu (<see cref="Disciplines"/>), dosya adının önekinden: MIM-01.pdf → MIM.</summary>
    public string Discipline { get; set; } = "";

    public string FileName { get; set; } = "";
    public int Version { get; set; }
    public bool IsCurrent { get; set; } = true;
    public long Size { get; set; }
    public string Sha256 { get; set; } = "";
    public string StorageKey { get; set; } = "";
    public string UploadedBy { get; set; } = "";
    public DateTime UploadedAt { get; set; }

    /// <summary>PDF/A dosyasından çıkarılan gömülü DXF: PDF içindeki adı, depodaki anahtarı, boyutu ve özeti.</summary>
    public string? EmbeddedDxfName { get; set; }
    public string? EmbeddedDxfKey { get; set; }
    public long? EmbeddedDxfSize { get; set; }
    public string? EmbeddedDxfSha256 { get; set; }

    /// <summary>Görüntüleyicinin okuduğu DXF: dosyanın kendisi (.dxf) ya da PDF/A'dan çıkarılan DXF; yoksa null.</summary>
    public string? DxfKey => DxfParser.IsDxfFile(FileName) ? StorageKey : EmbeddedDxfKey;

    /// <summary><see cref="DxfKey"/> içeriğinin SHA-256 özeti; DXF önbelleğinin anahtarıdır.</summary>
    public string? DxfSha256 => DxfParser.IsDxfFile(FileName) ? Sha256 : EmbeddedDxfSha256;
}
