using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DxfViewer.Api.Database;
using DxfViewer.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;

namespace DxfViewer.Api.Hosting;

/// <summary>
/// Masaüstü paketi (package.ps1): tek bir dxf-viewer.exe. Arayüz, ayarlar ve (paketlendiyse) örnek veri exe'nin içindedir;
/// veritabanı ve yüklenen dosyalar kullanıcının %LOCALAPPDATA%\dxf-viewer klasöründe tutulur. Konsol penceresi
/// açılmaz: arayüz adres çubuğu olmayan bir Edge (yoksa Chrome) penceresinde açılır, pencere kapanınca sunucu da
/// kapanır. Sunucu günlüğü veri klasöründeki dxf-viewer.log dosyasına yazılır.
/// </summary>
public static class Desktop
{
    /// <summary>
    /// Windows Türkçe mi (görüntüleme dili ya da bölge biçimi): ileti kutularının dili ve arayüzün ilk açılıştaki dili
    /// buna göre seçilir; arayüzde dil sonradan değiştirilebilir.
    /// </summary>
    private static readonly bool Turkish =
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr"
        || CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "tr";

    /// <summary>Pencere, ileti ve günlük yazılarındaki uygulama adı.</summary>
    public static string DisplayName => Turkish ? "DXF Görüntüleyici" : "DXF Viewer";

    /// <summary>Veri klasörü, günlük dosyası, tek örnek kilidi ve sağlık yanıtında kullanılan teknik ad.</summary>
    public const string TechnicalName = "dxf-viewer";

    /// <summary>package.ps1 yayımlarken runtimeconfig'e (exe'nin içine) yazılan anahtar.</summary>
    public static bool IsEnabled => AppContext.TryGetSwitch("DxfViewer.Desktop", out var enabled) && enabled;

    /// <summary>Veri klasörü; DXF_VIEWER_DATA ortam değişkeniyle değiştirilebilir (ör. aynı bilgisayarda ikinci bir deneme kurulumu).</summary>
    public static string DataFolder { get; } =
        Environment.GetEnvironmentVariable("DXF_VIEWER_DATA") is { Length: > 0 } custom
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), TechnicalName);

    /// <summary>Kullanıcının isteğe bağlı ayar dosyası (ör. port değiştirmek için "Urls").</summary>
    public static string SettingsFile => Path.Combine(DataFolder, "settings.json");

    public static string LogFile => Path.Combine(DataFolder, TechnicalName + ".log");

    /// <summary>Veritabanı dosyası; iş akışlı e-PYS uygulamasının epys.db'sinden ayrıdır.</summary>
    private static string Database => Path.Combine(DataFolder, "viewer.db");

    /// <summary>package.ps1 -SampleData ile exe'ye gömülen örnek veri (viewer.db ve files/).</summary>
    private static string SampleDataArchive => Path.Combine(AppContext.BaseDirectory, "sample-data.zip");

    /// <summary>
    /// Bu veri klasörüne kurulan örnek veriyi (arşivin özetini) yazar; exe'deki arşiv aynı kaldıkça kullanıcının verileri
    /// bir daha taşınmaz.
    /// </summary>
    private static string SampleDataMarker => Path.Combine(DataFolder, "sample-data.json");

    /// <summary>Önceki veriler yedeğe taşınırken yerinde kalanlar: kullanıcı ayarı, yazı tipleri, pencere profili ve günlük.</summary>
    private static readonly HashSet<string> KeptInPlace = new(StringComparer.OrdinalIgnoreCase)
    {
        "settings.json",
        "fonts",
        "browser",
        TechnicalName + ".log",
    };

    /// <summary>Aynı anda tek sunucu: ikinci exe yalnızca açık olanın penceresini açar.</summary>
    private static Mutex? SingleInstanceMutex;

    public static void Configure(ConfigurationManager c)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Console.Error.WriteLine(e.ExceptionObject);
            Show(
                Of(
                    $"{DisplayName} beklenmedik bir hatayla kapandı:\n\n{(e.ExceptionObject as Exception)?.Message}\n\nAyrıntılar: {LogFile}",
                    $"{DisplayName} closed because of an unexpected error:\n\n{(e.ExceptionObject as Exception)?.Message}\n\nDetails: {LogFile}"
                ),
                error: true
            );
        };
        Directory.CreateDirectory(DataFolder);
        // SHX yazı tipleri kullanıcının koyması için hazır dursun (AutoCAD kuruluysa onunkiler de bulunur).
        Directory.CreateDirectory(Path.Combine(DataFolder, "fonts"));
        c.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Urls"] = "http://localhost:5180",
                ["ConnectionStrings:DxfViewer"] = $"Data Source={Database}",
                ["Storage:LocalRoot"] = Path.Combine(DataFolder, "files"),
                ["Storage:CacheRoot"] = Path.Combine(DataFolder, "cache"),
                ["Storage:FontsRoot"] = Path.Combine(DataFolder, "fonts"),
                // Eski sürümün veritabanı yeni şemayla açılmazsa yeniden oluşturulur (bkz. DatabaseInitializer).
                ["Database:RecreateOnSchemaChange"] = "true",
                ["Logging:Console:FormatterOptions:ColorBehavior"] = "Disabled",
            }
        );
        c.AddJsonFile(SettingsFile, optional: true);
    }

    /// <summary>
    /// Başka bir DXF Görüntüleyici açıksa ya da açılıyorsa (ilk açılışta örnek veri çıkarılır) hazır olunca onun penceresi açılır;
    /// port başka bir programdaysa kullanıcı bilgilendirilir. Her iki durumda da bu örnek başlatılmaz.
    /// </summary>
    public static async Task<bool> ShouldNotStartAsync(IConfiguration c)
    {
        var address = Address(c);
        SingleInstanceMutex = new Mutex(true, @"Local\" + TechnicalName, out var first);
        if (first)
        {
            if (PortIsFree(address))
            {
                return false;
            }

            if (await IsRunningAsync(address))
            {
                OpenWindow(address);
                return true;
            }
            Show(
                Of(
                    $"{address} adresindeki port başka bir program tarafından kullanılıyor.\n\n"
                        + $"{SettingsFile} dosyasına {{ \"Urls\": \"http://localhost:5181\" }} yazıp yeniden deneyin.",
                    $"The port at {address} is used by another program.\n\n"
                        + $"Write {{ \"Urls\": \"http://localhost:5181\" }} into {SettingsFile} and try again."
                ),
                error: true
            );
            return true;
        }

        var deadline = DateTime.UtcNow.AddMinutes(2);
        while (DateTime.UtcNow < deadline)
        {
            if (await IsRunningAsync(address))
            {
                OpenWindow(address);
                return true;
            }
            await Task.Delay(500);
        }
        Show(
            Of(
                $"Açık olan {DisplayName} yanıt vermiyor. Ayrıntılar: {LogFile}",
                $"The {DisplayName} that is already open is not responding. Details: {LogFile}"
            ),
            error: true
        );
        return true;
    }

    /// <summary>Günlüğü açar ve gerekiyorsa exe'deki örnek veriyi kurar (sunucu başlamadan önce).</summary>
    public static void Prepare(ConfigurationManager c)
    {
        var log = new StreamWriter(new FileStream(LogFile, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
        {
            AutoFlush = true,
        };
        Console.SetOut(log);
        Console.SetError(log);
        InstallSampleData();
    }

    /// <summary>
    /// Exe'de örnek veri varsa ve veri klasöründe bu örnek veriyle kurulmuş bir veritabanı yoksa (ilk açılış, sıfırlama,
    /// örnek verisi değişmiş yeni bir exe ya da uygulamanın önceki bir sürümünden kalan veriler) örnek veri çıkarılır.
    /// Klasördeki önceki veriler silinmez, backup-… klasörüne taşınır.
    /// </summary>
    private static void InstallSampleData()
    {
        if (!File.Exists(SampleDataArchive))
        {
            return;
        }

        var archive = Fingerprint(SampleDataArchive);
        if (File.Exists(Database) && InstalledArchive() == archive)
        {
            return;
        }

        var previous = Directory
            .GetFileSystemEntries(DataFolder)
            .Select(Path.GetFileName)
            .Where(name =>
                !KeptInPlace.Contains(name!) && !name!.StartsWith("backup-", StringComparison.OrdinalIgnoreCase)
            )
            .ToList();
        if (previous.Count > 0)
        {
            var backup = Path.Combine(DataFolder, $"backup-{DateTime.Now:yyyyMMdd-HHmmss}");
            Directory.CreateDirectory(backup);
            foreach (var name in previous)
            {
                var entry = Path.Combine(DataFolder, name!);
                if (Directory.Exists(entry))
                {
                    Directory.Move(entry, Path.Combine(backup, name!));
                }
                else
                {
                    File.Move(entry, Path.Combine(backup, name!));
                }
            }
            Console.WriteLine($"Önceki veriler taşındı: {backup}");
        }
        ZipFile.ExtractToDirectory(SampleDataArchive, DataFolder, overwriteFiles: true);
        File.WriteAllText(
            SampleDataMarker,
            JsonSerializer.Serialize(new { Installed = DateTime.Now, Archive = archive })
        );
        Console.WriteLine("Örnek veriler kuruldu.");
    }

    /// <summary>Arşivin içerik özeti: girdilerin adı, boyutu ve CRC'si (arşivin yalnızca dizini okunur).</summary>
    private static string Fingerprint(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var entries = zip
            .Entries.OrderBy(e => e.FullName, StringComparer.Ordinal)
            .Select(e => $"{e.FullName}|{e.Length}|{e.Crc32:x8}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', entries))));
    }

    /// <summary>Veri klasörüne kurulmuş örnek verinin özeti; işaret dosyası yoksa ya da özet yazılmamışsa null.</summary>
    private static string? InstalledArchive()
    {
        try
        {
            using var marker = JsonDocument.Parse(File.ReadAllText(SampleDataMarker));
            return marker.RootElement.TryGetProperty("Archive", out var archive) ? archive.GetString() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Çizimleri önceden hazırlar (en yeni dosyalardan başlayarak); örnek verinin büyük çizimleri ilk açılışta
    /// görüntüleyiciyi bekletmesin. Önbellekte olanlar atlanır.
    /// </summary>
    public static async Task PrepareDrawingsAsync(IServiceProvider services)
    {
        try
        {
            using var scope = services.CreateScope();
            var queue = scope.ServiceProvider.GetRequiredService<DxfPreparationWorker>();
            var files = await scope
                .ServiceProvider.GetRequiredService<DxfViewerDbContext>()
                .Files.AsNoTracking()
                .OrderByDescending(f => f.Id)
                .ToListAsync();
            foreach (var f in files)
            {
                queue.Add(f);
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Çizimler önceden hazırlanamadı: {e}");
        }
    }

    public static string Address(IConfiguration c) => (c["Urls"] ?? "http://localhost:5180").Split(';')[0].TrimEnd('/');

    private static bool PortIsFree(string address)
    {
        try
        {
            var listener = new TcpListener(IPAddress.Loopback, new Uri(address).Port);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static async Task<bool> IsRunningAsync(string address)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            return (await http.GetStringAsync($"{address}/api/health")).Contains($"\"app\":\"{TechnicalName}\"");
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Arayüzü adres çubuğu olmayan bir uygulama penceresinde açar (Edge, yoksa Chrome; uygulamaya ayrılmış profille).
    /// <paramref name="closed"/> verilirse pencere(ler) kapanınca çağrılır: tarayıcı, profil klasöründeki "lockfile"
    /// dosyasını açık olduğu sürece kilitli tutar ve kapanınca siler. Uygun tarayıcı yoksa varsayılan tarayıcı açılır ve
    /// kapatmak için bir ileti kutusu gösterilir.
    /// </summary>
    public static void OpenWindow(string address, Action? closed = null)
    {
        var browser = FindBrowser();
        var profile = Path.Combine(DataFolder, "browser");
        try
        {
            var start = new ProcessStartInfo(browser ?? address) { UseShellExecute = browser is null };
            // Windows Türkçeyse --lang=tr: tarayıcı arayüzü Türkçe olur ve arayüz ilk açılışta Türkçe gelir (dil seçilmemişse
            // tarayıcının dilini alır). Öteki dillerde tarayıcı Windows'un dilinde açılır, arayüz İngilizce gelir.
            if (browser is not null)
            {
                foreach (
                    var arg in new[]
                    {
                        $"--app={address}",
                        $"--user-data-dir={profile}",
                        "--no-first-run",
                        "--no-default-browser-check",
                        "--start-maximized",
                    }
                )
                {
                    start.ArgumentList.Add(arg);
                }

                if (Turkish)
                {
                    start.ArgumentList.Add("--lang=tr");
                }
            }

            Process.Start(start)?.Dispose();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Pencere açılamadı: {e.Message}");
            browser = null;
        }
        if (closed is null)
        {
            return;
        }

        new Thread(() =>
        {
            var lockFile = Path.Combine(profile, "lockfile");
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (browser is not null && !IsLocked(lockFile))
            {
                if (DateTime.UtcNow > deadline)
                {
                    browser = null;
                }
                else
                {
                    Thread.Sleep(250);
                }
            }
            if (browser is null)
            {
                Show(
                    Of(
                        $"{DisplayName} çalışıyor: {address}\n\nKapatmak için Tamam'a basın.",
                        $"{DisplayName} is running: {address}\n\nPress OK to close it."
                    )
                );
            }
            else
            {
                while (IsLocked(lockFile))
                {
                    Thread.Sleep(1000);
                }
            }

            Console.WriteLine($"Pencere kapandı; {DisplayName} kapatılıyor.");
            closed();
        })
        {
            IsBackground = true,
            Name = TechnicalName + "-window",
        }.Start();
    }

    private static string? FindBrowser()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        foreach (var exe in new[] { "msedge.exe", "chrome.exe" })
        {
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using var key = hive.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exe}");
                if (key?.GetValue(null) is string path && File.Exists(path.Trim('"')))
                {
                    return path.Trim('"');
                }
            }
        }

        var edge = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            @"Microsoft\Edge\Application\msedge.exe"
        );
        return File.Exists(edge) ? edge : null;
    }

    private static bool IsLocked(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using var _ = new FileStream(
                path,
                FileMode.Open,
                FileAccess.ReadWrite,
                FileShare.ReadWrite | FileShare.Delete
            );
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false; // silinmek üzere: tarayıcı kapanıyor
        }
    }

    private const uint MbIconError = 0x10,
        MbIconInformation = 0x40,
        MbSetForeground = 0x10000;

    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(nint owner, string text, string caption, uint type);

    private static string Of(string tr, string en) => Turkish ? tr : en;

    private static void Show(string text, bool error = false)
    {
        Console.Error.WriteLine(text);
        if (OperatingSystem.IsWindows())
        {
            _ = MessageBox(0, text, DisplayName, (error ? MbIconError : MbIconInformation) | MbSetForeground);
        }
    }
}
