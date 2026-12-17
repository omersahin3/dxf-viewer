using System.Collections.Concurrent;
using DxfViewer.Api.Dxf;

namespace DxfViewer.Api.Services;

/// <summary>
/// AutoCAD çizgi yazı tipleri (SHX). Yazı tipleri Autodesk'in lisanslı dosyalarıdır, uygulamayla gelmez: yönetici
/// kendi AutoCAD kurulumundaki dosyaları (romans.shx, simplex.shx…) yazı tipi klasörüne koyar. Klasörler sırayla
/// aranır; ad büyük-küçük harf duyarsızdır. Çizimin istediği yazı tipi yoksa AutoCAD'in FONTALT ayarı gibi yedeği
/// (ayardaki, yoksa simplex, romans, txt) kullanılır; hiçbiri yoksa görüntüleyici kendi yazı tipiyle çizer.
/// Karmaşık çizgi tiplerinin şekil dosyaları (ltypeshp.shx) da buradan okunur. Okunan dosyalar uygulama boyunca
/// bellekte tutulur.
/// </summary>
public sealed class ShxFontStore(ILogger<ShxFontStore> log, IReadOnlyList<string> folders, string? alternate = null)
{
    /// <summary>Bu boyuttan büyük dosya yazı tipi sayılmaz (büyük yazı tipleri bile birkaç MB'tır).</summary>
    private const long MaxFileSize = 16 << 20;

    private readonly ConcurrentDictionary<string, ShxFont> _loaded = new(StringComparer.OrdinalIgnoreCase);

    private readonly string[] _alternates = new[] { alternate, "simplex.shx", "romans.shx", "txt.shx" }
        .Where(n => !string.IsNullOrWhiteSpace(n))
        .Select(n => Path.HasExtension(n) ? n!.Trim() : n!.Trim() + ".shx")
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    public IReadOnlyList<string> Folders => folders;

    /// <summary>
    /// Yazı tipi ve gerçekte okunan dosyanın adı (istenen yoksa yedeğin adı); hiçbiri bulunamazsa boş.
    /// </summary>
    public (ShxFont Font, string File)? Find(string name)
    {
        if (Load(name) is { IsFont: true } font)
        {
            return (font, name);
        }

        foreach (var alternate in _alternates)
        {
            if (Load(alternate) is { IsFont: true } substitute)
            {
                return (substitute, alternate);
            }
        }

        return null;
    }

    /// <summary>
    /// Şekil dosyasındaki numaralı şekil (karmaşık çizgi tipleri). ltypeshp.shx yoksa (ya da şekil onda yoksa) AutoCAD'in
    /// standart çizgi tiplerindeki şekillerin karşılıkları kullanılır; başka dosyada şekil yoksa boş.
    /// </summary>
    public ShxGlyph? Shape(string file, int number)
    {
        if (Load(file)?.Glyph(number) is { } glyph)
        {
            return glyph;
        }

        return file.Equals("ltypeshp.shx", StringComparison.OrdinalIgnoreCase)
            ? ShxFont.StandardLinetypeShapes.Glyph(number)
            : null;
    }

    private ShxFont? Load(string name)
    {
        if (_loaded.TryGetValue(name, out var known))
        {
            return known;
        }

        if (FindFile(name) is not { } path)
        {
            return null;
        }

        try
        {
            var info = new FileInfo(path);
            if (info.Length > MaxFileSize)
            {
                return null;
            }

            if (ShxFont.Read(File.ReadAllBytes(path)) is not { } font)
            {
                log.LogWarning("SHX yazı tipi okunamadı (büyük yazı tipi ya da şekil dosyası olabilir): {Path}", path);
                return null;
            }
            return _loaded[name] = font;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.LogWarning(e, "SHX yazı tipi açılamadı: {Path}", path);
            return null;
        }
    }

    /// <summary>Klasörlerdeki dosya; ad çizimden geldiği için yalnızca yalın dosya adı kabul edilir (klasör yolu değil).</summary>
    private string? FindFile(string name)
    {
        if (
            name.Length == 0
            || name != Path.GetFileName(name)
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || !name.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)
        )
        {
            return null;
        }

        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            var direct = Path.Combine(folder, name);
            if (File.Exists(direct))
            {
                return direct;
            }
            // Büyük-küçük harf duyarlı dosya sistemlerinde (Linux) ad farklı yazılmış olabilir.
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                if (Path.GetFileName(file).Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return file;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Bu bilgisayardaki AutoCAD kurulumlarının yazı tipi ve destek klasörleri (Windows; en yeni sürüm önce): programın
    /// Fonts ve Support klasörleri, kullanıcının destek klasörü (%APPDATA%\Autodesk\AutoCAD 20xx\R…\enu\Support;
    /// ltypeshp.shx çoğunlukla oradadır).
    /// </summary>
    public static IEnumerable<string> AutoCadFolders()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }

        var program = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Autodesk");
        var user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Autodesk");
        try
        {
            static IEnumerable<string> Children(string folder) =>
                Directory.Exists(folder) ? Directory.EnumerateDirectories(folder) : [];
            var installed = Children(program)
                .SelectMany(d => new[] { Path.Combine(d, "Fonts"), Path.Combine(d, "Support") });
            var support = Children(user)
                .SelectMany(Children)
                .SelectMany(Children)
                .Select(d => Path.Combine(d, "Support"));
            return installed
                .Concat(support)
                .Where(Directory.Exists)
                .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
