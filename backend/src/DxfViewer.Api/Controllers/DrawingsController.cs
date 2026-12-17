using System.Text.Json;
using System.Text.Json.Serialization;
using DxfViewer.Api.Models;
using DxfViewer.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace DxfViewer.Api.Controllers;

/// <summary>Görüntüleyicinin çizim uç noktaları: DXF geometrisi, düzenler, yazı tipleri, nesne seçimi ve sürüm karşılaştırması.</summary>
[ApiController]
[Route("api/files/{id:int}")]
public sealed class DrawingsController(DrawingService drawings) : ControllerBase
{
    /// <summary>Görüntüleyici yanıtları milyonlarca varlık içerebilir; boş alanlar yazılmaz.</summary>
    private static readonly JsonSerializerOptions CompactJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>2B görüntüleyici için DXF geometrisi; büyük çizimlerde yalnızca özet (varlıklar <see cref="Entities"/> ile).</summary>
    [HttpGet("dxf")]
    public async Task<JsonResult> Drawing(int id) => Compact(await drawings.DrawingAsync(id));

    [HttpGet("dxf/layouts/{index:int}")]
    public async Task<JsonResult> Layout(int id, int index) => Compact(await drawings.LayoutAsync(id, index));

    [HttpGet("dxf/fonts")]
    public async Task<JsonResult> Fonts(int id) => Compact(await drawings.FontsAsync(id));

    /// <summary>Görünür alandaki varlıklar (çizim koordinatında alan ve bir ekran pikselinin boyu).</summary>
    [HttpGet("dxf/entities")]
    public async Task<JsonResult> Entities(
        int id,
        [BindRequired] double minX,
        [BindRequired] double minY,
        [BindRequired] double maxX,
        [BindRequired] double maxY,
        [BindRequired] double pixel
    ) => Compact(await drawings.EntitiesAsync(id, minX, minY, maxX, maxY, pixel));

    /// <summary>Tıklanan nesne; nesne yoksa 204.</summary>
    [HttpPost("dxf/pick")]
    public async Task<IActionResult> Pick(int id, PickRequest request) =>
        await drawings.PickAsync(id, request) is { } picked ? Compact(picked) : NoContent();

    [HttpGet("compare/{otherId:int}")]
    public async Task<JsonResult> Compare(int id, int otherId) => Compact(await drawings.CompareAsync(id, otherId));

    private static JsonResult Compact(object value) => new(value, CompactJson);
}
