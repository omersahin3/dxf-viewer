using DxfViewer.Api.Database;
using DxfViewer.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace DxfViewer.Api.Services;

/// <summary>
/// İşaretlemeler ve notlar (EPYS-0018). İşaretlemeler ayrı kayıtlardır, orijinal dosyaya dokunulmaz. Nota açıklama
/// yazılır; not kapatılır ya da yeniden açılır. Açıklama yazılmış ya da kapatılmış not silinmez, yalnızca kapatılır.
/// </summary>
public sealed class MarkupService(DxfViewerDbContext db, LocalUser user, TimeProvider clock)
{
    public async Task<List<Markup>> ListAsync(int projectId, int? fileId)
    {
        if (!await db.Projects.AnyAsync(p => p.Id == projectId))
        {
            throw new NotFoundException(UiText.Of("Proje bulunamadı.", "Project not found."));
        }

        var q = db.Markups.AsNoTracking().Where(i => i.ProjectId == projectId);
        if (fileId is { } d)
        {
            q = q.Where(i => i.FileId == d);
        }

        return await q.OrderBy(i => i.Date).ToListAsync();
    }

    public async Task<Markup> AddAsync(int fileId, MarkupInput i)
    {
        var d = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == fileId)
            ?? throw new NotFoundException(UiText.Of("Dosya bulunamadı.", "File not found."));
        if (!double.IsFinite(i.X) || !double.IsFinite(i.Y))
        {
            throw new BusinessRuleException(UiText.Of("Geçersiz konum.", "Invalid position."));
        }

        var isPdf = Path.GetExtension(d.FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
        var space = i.Space?.Trim().ToLowerInvariant() ?? (isPdf ? "pdf" : "dxf");
        if (space is not ("dxf" or "pdf") || space == "pdf" && !isPdf || space == "dxf" && d.DxfKey is null)
        {
            throw new BusinessRuleException(UiText.Of("Geçersiz işaretleme görünümü.", "Invalid markup view."));
        }

        var kind = string.IsNullOrWhiteSpace(i.Kind) ? MarkupShape.Pin : i.Kind.Trim().ToLowerInvariant();
        // PDF paftasında yalnızca not bırakılır; çizim araçları DXF görünümündedir.
        if (space == "pdf" && kind != MarkupShape.Pin)
        {
            throw new BusinessRuleException(
                UiText.Of("PDF görünümünde yalnızca not eklenebilir.", "Only notes can be added in the PDF view.")
            );
        }

        if (MarkupShape.Validate(kind, i.Shape, i.Color, i.Text, out var shape) is { } error)
        {
            throw new BusinessRuleException(error);
        }

        var marker = new Markup
        {
            FileId = d.Id,
            ProjectId = d.ProjectId,
            Author = user.Name,
            X = i.X,
            Y = i.Y,
            Page = Math.Max(1, i.Page),
            Space = space,
            Text = i.Text?.Trim() ?? "",
            Kind = kind == MarkupShape.Pin ? null : kind,
            Shape = shape,
            Color = i.Color?.ToLowerInvariant(),
            Date = clock.Now(),
        };
        db.Markups.Add(marker);
        await db.SaveChangesAsync();
        return marker;
    }

    /// <summary>Notu kapatır ya da yeniden açar.</summary>
    public async Task<Markup> SetResolvedAsync(int id, bool resolved)
    {
        var marker = await FindAsync(id);
        if (marker.IsResolved == resolved)
        {
            return marker;
        }

        marker.IsResolved = resolved;
        marker.ResolvedBy = resolved ? user.Name : null;
        marker.ResolvedAt = resolved ? clock.Now() : null;
        await db.SaveChangesAsync();
        return marker;
    }

    /// <summary>Nota açıklama yazar; kapatılmış notta değiştirilemez. Boş açıklama siler.</summary>
    public async Task<Markup> RespondAsync(int id, string? text)
    {
        var marker = await FindAsync(id);
        if (marker.IsResolved)
        {
            throw new BusinessRuleException(
                UiText.Of("Kapatılmış nota açıklama yazılamaz.", "A resolved note cannot be answered.")
            );
        }

        text = text?.Trim() ?? "";
        if (text.Length > MarkupShape.MaxNoteLength)
        {
            throw new BusinessRuleException(
                UiText.Of(
                    $"Açıklama en çok {MarkupShape.MaxNoteLength} karakter olabilir.",
                    $"The response can be at most {MarkupShape.MaxNoteLength} characters."
                )
            );
        }

        marker.Response = text.Length == 0 ? null : text;
        marker.ResponseBy = text.Length == 0 ? null : user.Name;
        marker.ResponseAt = text.Length == 0 ? null : clock.Now();
        await db.SaveChangesAsync();
        return marker;
    }

    /// <summary>İşaretlemeyi siler; açıklama yazılmış ya da kapatılmış not silinmez (yazışma kaybolmasın).</summary>
    public async Task DeleteAsync(int id)
    {
        var marker = await FindAsync(id);
        if (marker.Response is not null || marker.IsResolved)
        {
            throw new BusinessRuleException(
                UiText.Of(
                    "Açıklama yazılmış ya da kapatılmış işaretleme silinemez; notu kapatabilirsiniz.",
                    "A markup that has a response or is resolved cannot be deleted; you can resolve the note instead."
                )
            );
        }

        db.Markups.Remove(marker);
        await db.SaveChangesAsync();
    }

    private async Task<Markup> FindAsync(int id) =>
        await db.Markups.FirstOrDefaultAsync(x => x.Id == id)
        ?? throw new NotFoundException(UiText.Of("İşaretleme bulunamadı.", "Markup not found."));
}
