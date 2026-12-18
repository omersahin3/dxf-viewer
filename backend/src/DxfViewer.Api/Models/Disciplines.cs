namespace DxfViewer.Api.Models;

/// <summary>Proje dosyalarının disiplinleri; dosya adının önekinden belirlenir (MIM-01.pdf → MIM), bilinmeyen önek "DIG" sayılır.</summary>
public static class Disciplines
{
    public const string Other = "DIG";

    public static readonly IReadOnlyList<Discipline> All =
    [
        new("MIM", "Mimari Proje", "Architectural"),
        new("VAZ", "Vaziyet Planı", "Site plan"),
        new("STA", "Statik Proje", "Structural"),
        new("ELK", "Elektrik Projesi", "Electrical"),
        new("MEK", "Mekanik Tesisat Projesi", "Mechanical"),
        new("APL", "Aplikasyon Krokisi", "Setting-out plan"),
        new(Other, "Diğer", "Other"),
    ];

    public static string FromFileName(string fileName)
    {
        var prefix = Path.GetFileNameWithoutExtension(fileName).Split(['-', '_', ' ', '.'], 2)[0].ToUpperInvariant();
        return All.Any(d => d.Code == prefix) ? prefix : Other;
    }
}

/// <summary>Disiplin: dosya adı öneki ve okunur adı (isteğin dilinde).</summary>
public sealed record Discipline(string Code, string NameTr, string NameEn)
{
    public string Name => UiText.Of(NameTr, NameEn);
}
