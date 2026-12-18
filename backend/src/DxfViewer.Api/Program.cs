using System.Text.Json;
using System.Text.Json.Serialization;
using DxfViewer.Api;
using DxfViewer.Api.Database;
using DxfViewer.Api.Hosting;
using DxfViewer.Api.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

// Masaüstü paketinde arayüz exe'nin içinden açılan klasördedir (AppContext.BaseDirectory).
var builder = WebApplication.CreateBuilder(
    new WebApplicationOptions { Args = args, ContentRootPath = Desktop.IsEnabled ? AppContext.BaseDirectory : null }
);
if (Desktop.IsEnabled)
{
    Desktop.Configure(builder.Configuration);
    if (await Desktop.ShouldNotStartAsync(builder.Configuration))
    {
        return;
    }

    Desktop.Prepare(builder.Configuration);
}
const string LocalRequestHeader = "X-Dxf-Viewer";
const long MaxRequestSize = 2L * 1024 * 1024 * 1024 + 10 * 1024 * 1024; // 2 GB dosya + form alanları

builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = MaxRequestSize);
builder.Services.Configure<FormOptions>(f => f.MultipartBodyLengthLimit = MaxRequestSize);

// Controller yanıtları ve ara katmanın yazdığı hata yanıtları aynı JSON ayarlarıyla yazılır.
static void ConfigureJson(JsonSerializerOptions o)
{
    o.Converters.Add(new JsonStringEnumConverter());
    o.ReferenceHandler = ReferenceHandler.IgnoreCycles;
}
builder.Services.ConfigureHttpJsonOptions(o => ConfigureJson(o.SerializerOptions));
builder
    .Services.AddControllers()
    .AddJsonOptions(o => ConfigureJson(o.JsonSerializerOptions))
    // Hatalı istek (bozuk JSON, eksik parametre ya da dosya) diğer hatalar gibi { message, status } olarak döner.
    .ConfigureApiBehaviorOptions(o =>
        o.InvalidModelStateResponseFactory = ctx =>
        {
            var error = ctx
                .ModelState.Values.SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage is { Length: > 0 } m ? m : e.Exception?.Message)
                .FirstOrDefault(m => !string.IsNullOrEmpty(m));
            return new BadRequestObjectResult(
                new
                {
                    message = UiText.Of("İstek geçersiz", "Invalid request") + (error is null ? "." : ": " + error),
                    status = StatusCodes.Status400BadRequest,
                }
            );
        }
    );

// Veriler SQLite veritabanında ve dosya klasöründe tutulur; varsayılan yer "data/viewer" klasörüdür
// ("ConnectionStrings:DxfViewer", "Storage:LocalRoot", "Storage:CacheRoot" ile değiştirilebilir).
var config = builder.Configuration;
var contentRoot = builder.Environment.ContentRootPath;
var dataRoot = Path.Combine(contentRoot, "data", "viewer");
var connection = config.GetConnectionString("DxfViewer");
if (connection is null)
{
    Directory.CreateDirectory(dataRoot);
    connection = $"Data Source={Path.Combine(dataRoot, "viewer.db")}";
}
builder.Services.AddDbContext<DxfViewerDbContext>(o => o.UseSqlite(connection));

builder.Services.AddSingleton<IFileStore>(
    new LocalFileStore(config["Storage:LocalRoot"] ?? Path.Combine(dataRoot, "files"))
);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(
    new LocalUser(config["Viewer:UserName"] is { Length: > 0 } name ? name : Environment.UserName)
);

// Ayrıştırılmış DXF çizimlerinin disk kayıtları (türetilmiş veri; silinirse yeniden üretilir).
var cacheRoot = config["Storage:CacheRoot"] ?? Path.Combine(dataRoot, "cache");
builder.Services.AddSingleton(sp => new DxfCache(sp.GetRequiredService<ILogger<DxfCache>>(), cacheRoot));

// SHX yazı tipleri: yazı tipi klasörü (Storage:FontsRoot), sonra bu bilgisayardaki AutoCAD kurulumlarınınkiler;
// istenen yoksa Dxf:FontAlternate (AutoCAD'in FONTALT'ı).
var fontsRoot = config["Storage:FontsRoot"] ?? Path.Combine(contentRoot, "data", "fonts");
builder.Services.AddSingleton(sp => new ShxFontStore(
    sp.GetRequiredService<ILogger<ShxFontStore>>(),
    [fontsRoot, .. ShxFontStore.AutoCadFolders()],
    config["Dxf:FontAlternate"]
));
builder.Services.AddSingleton<DxfPreparationWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<DxfPreparationWorker>());

builder.Services.AddScoped<ProjectService>();
builder.Services.AddScoped<FileService>();
builder.Services.AddScoped<MarkupService>();
builder.Services.AddScoped<DrawingService>();

builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();

await DatabaseInitializer.InitializeAsync(app.Services);

// İsteğin dili: hata ve uyarı iletileri arayüzün gönderdiği Accept-Language başlığındaki dilde yazılır (UiText).
app.Use(
    async (ctx, next) =>
    {
        UiText.English = UiText.PrefersEnglish(ctx.Request.Headers.AcceptLanguage);
        await next();
    }
);
app.UseExceptionHandler();
app.Use(
    async (ctx, next) =>
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "SAMEORIGIN";
        h["Referrer-Policy"] = "no-referrer";
        // Giriş yoktur; uygulama yalnızca bu bilgisayarda kullanılır. Değişiklik yapan API istekleri arayüzün gönderdiği
        // başlığı taşımalıdır: başka bir sitedeki sayfa bu başlığı gönderemez (tarayıcının ön kontrolü engeller), bu yüzden
        // açık bir web sayfası yerel uygulamada dosya yükleyemez ya da silemez.
        if (
            ctx.Request.Path.StartsWithSegments("/api")
            && !HttpMethods.IsGet(ctx.Request.Method)
            && !HttpMethods.IsHead(ctx.Request.Method)
            && ctx.Request.Headers[LocalRequestHeader] != "1"
        )
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsJsonAsync(
                new
                {
                    message = UiText.Of(
                        "İstek reddedildi: yalnızca DXF Görüntüleyici arayüzünden yapılabilir.",
                        "Request refused: it can only be made from the DXF Viewer interface."
                    ),
                }
            );
            return;
        }
        await next();
    }
);

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();

// Angular tek sayfa uygulaması: /api dışındaki bilinmeyen yollar index.html'e yönlenir.
app.MapFallback(async ctx =>
{
    if (ctx.Request.Path.StartsWithSegments("/api"))
    {
        ctx.Response.StatusCode = StatusCodes.Status404NotFound;
        await ctx.Response.WriteAsJsonAsync(new { message = UiText.Of("Uç nokta bulunamadı.", "Endpoint not found.") });
        return;
    }
    var index = Path.Combine(app.Environment.WebRootPath ?? "", "index.html");
    if (File.Exists(index))
    {
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.SendFileAsync(index);
    }
    else
    {
        ctx.Response.StatusCode = StatusCodes.Status404NotFound;
        await ctx.Response.WriteAsync(
            UiText.Of(
                "Arayüz derlenmemiş. 'frontend' klasöründe 'npm run build' çalıştırın veya geliştirme sunucusunu kullanın.",
                "The interface has not been built. Run 'npm run build' in the 'frontend' folder or use the development server."
            )
        );
    }
});

if (Desktop.IsEnabled)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        var address = Desktop.Address(app.Configuration);
        Console.WriteLine($"{Desktop.DisplayName} çalışıyor: {address}");
        Console.WriteLine($"Veriler: {Desktop.DataFolder}");
        _ = Desktop.PrepareDrawingsAsync(app.Services);
        // Konsol penceresi yoktur: uygulama penceresi kapanınca sunucu da kapanır.
        if (app.Configuration.GetValue("Desktop:OpenBrowser", true))
        {
            Desktop.OpenWindow(address, app.Lifetime.StopApplication);
        }
    });
}

app.Run();

public partial class Program;
