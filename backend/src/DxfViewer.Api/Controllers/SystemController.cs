using DxfViewer.Api.Hosting;
using DxfViewer.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace DxfViewer.Api.Controllers;

/// <summary>Uygulamanın durumu ve sabit listeler.</summary>
[ApiController]
[Route("api")]
public sealed class SystemController : ControllerBase
{
    /// <summary>Uygulama çalışıyor mu; masaüstü paketi ikinci kez açılınca bununla açık olanı bulur (bkz. Desktop).</summary>
    [HttpGet("health")]
    public object Health() =>
        new
        {
            status = "running",
            app = Desktop.TechnicalName,
            time = DateTime.UtcNow,
        };

    [HttpGet("disciplines")]
    public IEnumerable<object> ListDisciplines() => Disciplines.All.Select(d => new { code = d.Code, name = d.Name });
}
