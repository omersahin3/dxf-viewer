using DxfViewer.Api.Models;

namespace DxfViewer.Tests;

/// <summary>İşaretleme şekillerinin doğrulaması ve saklanan biçimi.</summary>
public class MarkupShapeTests
{
    [Theory]
    [InlineData("pin", null, null, "", "Not boş olamaz.")]
    [InlineData("star", null, null, "x", "Bilinmeyen işaretleme aracı.")]
    [InlineData("line", "{\"points\":[[0,0],[1,1]]}", "red", "", "Geçersiz işaretleme rengi.")]
    [InlineData("rect", "{\"points\":[[0,0]]}", null, "", "Dikdörtgen için 2 nokta gerekir.")]
    [InlineData("line", "{\"points\":[[0,0],[0,0]]}", null, "", "Çizgi için iki farklı nokta gerekir.")]
    [InlineData("circle", "{\"points\":[[0,0],[\"a\",1]]}", null, "", "Daire için 2 nokta gerekir.")]
    [InlineData("polyline", "{\"points\":[[0,0]]}", null, "", "Çoklu çizgi 2–1000 noktadan oluşmalıdır.")]
    [InlineData("text", "{\"points\":[[0,0]]}", null, "BURASI", "Metin yüksekliği geçersiz.")]
    [InlineData("text", "{\"points\":[[0,0]],\"height\":2}", null, " ", "Metin işaretlemesinin yazısı boş olamaz.")]
    [InlineData("arrow", "[1,2]", null, "", "İşaretlemenin şekli okunamadı.")]
    [InlineData("cloud", null, null, "", "İşaretlemenin şekli eksik.")]
    [InlineData("highlight", "{\"entity\":{\"points\":[[0,0]]}}", null, "", "Vurgulanacak nesne eksik ya da geçersiz.")]
    public void Invalid_markups_are_rejected(string kind, string? shape, string? color, string note, string message) =>
        Assert.Equal(message, MarkupShape.Validate(kind, shape, color, note, out _));

    [Fact]
    public void Valid_shapes_are_stored_in_normal_form()
    {
        Assert.Null(
            MarkupShape.Validate(
                "polyline",
                "{ \"points\": [[0, 0], [1.5, 2], [3, 4]], \"extra\": 1 }",
                "#00ff00",
                "",
                out var polyline
            )
        );
        Assert.Equal("{\"points\":[[0,0],[1.5,2],[3,4]]}", polyline);
        Assert.Null(
            MarkupShape.Validate("text", "{\"points\":[[5,6]],\"height\":2.5}", null, "KOT +0.00", out var text)
        );
        Assert.Equal("{\"points\":[[5,6]],\"height\":2.5}", text);
        Assert.Null(MarkupShape.Validate("pin", null, null, "Not", out var pin));
        Assert.Null(pin);
        // Vurgulanan nesnenin kopyası olduğu gibi saklanır.
        Assert.Null(
            MarkupShape.Validate(
                "highlight",
                "{\"entity\":{\"type\":\"LINE\",\"layer\":\"DUVAR\",\"points\":[[0,0],[1,1]]}}",
                null,
                "",
                out var highlight
            )
        );
        Assert.Equal("{\"entity\":{\"type\":\"LINE\",\"layer\":\"DUVAR\",\"points\":[[0,0],[1,1]]}}", highlight);
        // Serbest çizim en çok 5000 nokta.
        var many = string.Join(",", Enumerable.Range(0, 5001).Select(i => $"[{i},0]"));
        Assert.NotNull(MarkupShape.Validate("freehand", $"{{\"points\":[{many}]}}", null, "", out _));
    }
}
