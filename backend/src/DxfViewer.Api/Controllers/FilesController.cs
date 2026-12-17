using DxfViewer.Api.Models;
using DxfViewer.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace DxfViewer.Api.Controllers;

/// <summary>Proje dosyaları: listeleme, yükleme (DXF ya da PDF), indirme ve silme.</summary>
[ApiController]
[Route("api")]
public sealed class FilesController(FileService files) : ControllerBase
{
    [HttpGet("projects/{projectId:int}/files")]
    public Task<List<FileDto>> List(int projectId) => files.ListAsync(projectId);

    [HttpPost("projects/{projectId:int}/files")]
    public async Task<UploadResult> Upload(int projectId, IFormFile file)
    {
        await using var stream = file.OpenReadStream();
        return await files.UploadAsync(projectId, file.FileName, stream);
    }

    /// <summary>Dosyanın kendisi; PDF görüntüleyicide açılır, parça parça (Range) okunabilir.</summary>
    [HttpGet("files/{id:int}/content")]
    public async Task<IActionResult> Download(int id)
    {
        var (file, stream) = await files.OpenAsync(id);
        var type = Path.GetExtension(file.FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
            ? "application/pdf"
            : "application/octet-stream";
        return File(stream, type, file.FileName, enableRangeProcessing: true);
    }

    /// <summary>PDF'ten çıkarılan gömülü DXF: CAD programında açmak için indirilebilir.</summary>
    [HttpGet("files/{id:int}/embedded-dxf")]
    public async Task<IActionResult> EmbeddedDxf(int id)
    {
        var (name, stream) = await files.OpenEmbeddedDxfAsync(id);
        return File(stream, "image/vnd.dxf", name);
    }

    [HttpDelete("files/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await files.DeleteAsync(id);
        return NoContent();
    }
}
