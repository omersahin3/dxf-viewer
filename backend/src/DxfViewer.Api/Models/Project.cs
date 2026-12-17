namespace DxfViewer.Api.Models;

/// <summary>Bir yapının çizimlerini bir arada tutan proje: disiplinler üst üste açılır, aynı paftanın sürümleri karşılaştırılır.</summary>
public class Project
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<ProjectFile> Files { get; set; } = [];
}
