using DxfViewer.Api.Database;
using DxfViewer.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace DxfViewer.Api.Services;

/// <summary>Projeler: oluşturma, adlandırma, listeleme ve dosyalarıyla birlikte silme.</summary>
public sealed class ProjectService(DxfViewerDbContext db, FileService files, TimeProvider clock)
{
    public const int MaxNameLength = 200;

    public async Task<List<ProjectDto>> ListAsync() =>
        await db
            .Projects.AsNoTracking()
            .OrderByDescending(p => p.UpdatedAt)
            .Select(p => new ProjectDto(p.Id, p.Name, p.CreatedAt, p.UpdatedAt, p.Files.Count(f => f.IsCurrent)))
            .ToListAsync();

    public async Task<ProjectDto> GetAsync(int id) =>
        await db
            .Projects.AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new ProjectDto(p.Id, p.Name, p.CreatedAt, p.UpdatedAt, p.Files.Count(f => f.IsCurrent)))
            .FirstOrDefaultAsync()
        ?? throw new NotFoundException(UiText.Of("Proje bulunamadı.", "Project not found."));

    public async Task<Project> CreateAsync(string? name)
    {
        var project = new Project
        {
            Name = CheckName(name),
            CreatedAt = clock.Now(),
            UpdatedAt = clock.Now(),
        };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        return project;
    }

    public async Task<ProjectDto> RenameAsync(int id, string? name)
    {
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == id)
            ?? throw new NotFoundException(UiText.Of("Proje bulunamadı.", "Project not found."));
        project.Name = CheckName(name);
        project.UpdatedAt = clock.Now();
        await db.SaveChangesAsync();
        return await GetAsync(id);
    }

    /// <summary>Projeyi bütün dosyaları, sürümleri ve notlarıyla siler.</summary>
    public async Task DeleteAsync(int id)
    {
        var project = await db.Projects.Include(p => p.Files).FirstOrDefaultAsync(p => p.Id == id)
            ?? throw new NotFoundException(UiText.Of("Proje bulunamadı.", "Project not found."));
        var stored = project.Files.ToList();
        db.Markups.RemoveRange(db.Markups.Where(m => m.ProjectId == id));
        db.Files.RemoveRange(project.Files);
        db.Projects.Remove(project);
        await db.SaveChangesAsync();
        files.DeleteStored(stored);
    }

    private static string CheckName(string? name)
    {
        name = name?.Trim() ?? "";
        if (name.Length == 0)
        {
            throw new BusinessRuleException(UiText.Of("Proje adı boş olamaz.", "The project name cannot be empty."));
        }

        if (name.Length > MaxNameLength)
        {
            throw new BusinessRuleException(
                UiText.Of(
                    $"Proje adı en çok {MaxNameLength} karakter olabilir.",
                    $"The project name can be at most {MaxNameLength} characters."
                )
            );
        }

        return name;
    }
}
