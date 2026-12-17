namespace DxfViewer.Api.Models;

/// <summary>
/// Görüntüleyicide çizim ya da pafta üzerine bırakılan işaretleme ve notu (EPYS-0018). Orijinal dosyayı değiştirmez.
/// Nota açıklama yazılabilir; not kapatılabilir ve yeniden açılabilir.
/// </summary>
public class Markup
{
    public int Id { get; set; }
    public int FileId { get; set; }
    public int ProjectId { get; set; }
    public string Author { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public int Page { get; set; } = 1;

    /// <summary>
    /// Notun koordinat düzlemi: "dxf" (çizim koordinatı) ya da "pdf" (sayfa üzerinde oran). DXF gömülü PDF/A'da iki
    /// görünümün notları ayrı tutulur.
    /// </summary>
    public string? Space { get; set; }

    public string Text { get; set; } = "";

    /// <summary>
    /// İşaretleme aracı (<see cref="MarkupShape.Kinds"/>): pin (yalnız not), line, polyline, rect, circle, cloud,
    /// arrow, freehand, text, dimension, highlight. Boşsa not iğnesidir.
    /// </summary>
    public string? Kind { get; set; }

    /// <summary>Şeklin geometrisi (JSON, çizim koordinatı): köşeler, metin yüksekliği ya da vurgulanan nesnenin kopyası.</summary>
    public string? Shape { get; set; }

    /// <summary>Çizim rengi, "#rrggbb".</summary>
    public string? Color { get; set; }

    public bool IsResolved { get; set; }
    public DateTime Date { get; set; }

    /// <summary>Nota yazılan açıklama (ör. düzeltmenin nasıl yapıldığı); yazanı ve zamanı.</summary>
    public string? Response { get; set; }
    public string? ResponseBy { get; set; }
    public DateTime? ResponseAt { get; set; }

    /// <summary>Notu kapatan ve zamanı.</summary>
    public string? ResolvedBy { get; set; }
    public DateTime? ResolvedAt { get; set; }
}
