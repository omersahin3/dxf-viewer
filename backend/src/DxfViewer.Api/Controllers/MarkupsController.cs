using DxfViewer.Api.Models;
using DxfViewer.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace DxfViewer.Api.Controllers;

/// <summary>Görüntüleyicide bırakılan işaretlemeler ve notlar (EPYS-0018): ekleme, açıklama, kapatma ve silme.</summary>
[ApiController]
[Route("api")]
public sealed class MarkupsController(MarkupService markups) : ControllerBase
{
    /// <summary>Projenin notları; <paramref name="fileId"/> verilirse yalnızca o dosyanınkiler.</summary>
    [HttpGet("projects/{projectId:int}/markups")]
    public Task<List<Markup>> List(int projectId, int? fileId) => markups.ListAsync(projectId, fileId);

    [HttpPost("files/{fileId:int}/markups")]
    public Task<Markup> Add(int fileId, MarkupInput input) => markups.AddAsync(fileId, input);

    [HttpPatch("markups/{id:int}")]
    public Task<Markup> SetResolved(int id, MarkupUpdateRequest request) =>
        markups.SetResolvedAsync(id, request.IsResolved);

    [HttpPut("markups/{id:int}/response")]
    public Task<Markup> Respond(int id, MarkupResponseRequest request) => markups.RespondAsync(id, request.Text);

    [HttpDelete("markups/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await markups.DeleteAsync(id);
        return NoContent();
    }
}
