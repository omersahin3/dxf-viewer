namespace DxfViewer.Api.Models;

/// <summary>Proje dosyalarının disiplinleri; dosya adının önekinden belirlenir (MIM-01.pdf → MIM), bilinmeyen önek "DIG" sayılır.</summary>
public static class Disciplines
{
    public const string Other = "DIG";

    public static readonly IReadOnlyList<(string Code, string Name)> All =
    [
        ("MIM", "Mimari Proje"),
        ("VAZ", "Vaziyet Planı"),
        ("STA", "Statik Proje"),
        ("ELK", "Elektrik Projesi"),
        ("MEK", "Mekanik Tesisat Projesi"),
        ("APL", "Aplikasyon Krokisi"),
        (Other, "Diğer"),
    ];

    public static string FromFileName(string fileName)
    {
        var prefix = Path.GetFileNameWithoutExtension(fileName).Split(['-', '_', ' ', '.'], 2)[0].ToUpperInvariant();
        return All.Any(d => d.Code == prefix) ? prefix : Other;
    }
}
