using DxfViewer.Api.Models;
using DxfViewer.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace DxfViewer.Api.Controllers;

/// <summary>Projeler: listeleme, oluşturma, yeniden adlandırma ve dosyalarıyla birlikte silme.</summary>
[ApiController]
[Route("api/projects")]
public sealed class ProjectsController(ProjectService projects) : ControllerBase
{
    [HttpGet]
    public Task<List<ProjectDto>> List() => projects.ListAsync();

    [HttpPost]
    public async Task<IActionResult> Create(ProjectRequest request)
    {
        var project = await projects.CreateAsync(request.Name);
        return Created($"/api/projects/{project.Id}", new { project.Id, project.Name });
    }

    [HttpGet("{id:int}")]
    public Task<ProjectDto> Get(int id) => projects.GetAsync(id);

    [HttpPut("{id:int}")]
    public Task<ProjectDto> Rename(int id, ProjectRequest request) => projects.RenameAsync(id, request.Name);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await projects.DeleteAsync(id);
        return NoContent();
    }
}
