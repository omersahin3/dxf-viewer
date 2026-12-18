using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DxfViewer.Api.Models;

/// <summary>
/// İşaretleme araçları ve şekillerinin doğrulaması (REQ-M05-28). Şekil JSON olarak saklanır, koordinatlar çizim
/// birimindedir: <c>{"points":[[x,y],…]}</c>; metinde ayrıca <c>"height"</c> (yazı yüksekliği), nesne vurgulamada
/// <c>{"entity":{…}}</c> (vurgulanan DXF nesnesinin görüntüleyicideki kopyası; çizim sonradan değişse de işaretleme
/// bıraktığı yerde kalır).
/// </summary>
public static partial class MarkupShape
{
    public const string Pin = "pin";
    public const string Text = "text";
    public const string Highlight = "highlight";

    /// <summary>Araçlar ve okunur adları (Türkçe, İngilizce).</summary>
    public static readonly IReadOnlyDictionary<string, (string Tr, string En)> Kinds = new Dictionary<
        string,
        (string Tr, string En)
    >
    {
        [Pin] = ("Not", "Note"),
        ["line"] = ("Çizgi", "Line"),
        ["polyline"] = ("Çoklu çizgi", "Polyline"),
        ["rect"] = ("Dikdörtgen", "Rectangle"),
        ["circle"] = ("Daire", "Circle"),
        ["cloud"] = ("Revizyon bulutu", "Revision cloud"),
        ["arrow"] = ("Ok", "Arrow"),
        ["freehand"] = ("Serbest çizim", "Freehand"),
        [Text] = ("Metin", "Text"),
        ["dimension"] = ("Ölçü", "Dimension"),
        [Highlight] = ("Nesne vurgulama", "Object highlight"),
    };

    /// <summary>Aracın isteğin dilindeki adı.</summary>
    private static string KindName(string kind) => UiText.Of(Kinds[kind].Tr, Kinds[kind].En);

    /// <summary>Şekil JSON'unun en büyük uzunluğu (vurgulanan tarama gibi çok noktalı nesneler için).</summary>
    public const int MaxShapeLength = 512 * 1024;

    public const int MaxNoteLength = 1000;

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColorPattern();

    /// <summary>Araca göre nokta sayısı sınırları (en az, en çok).</summary>
    private static (int Min, int Max) PointCount(string kind) =>
        kind switch
        {
            "polyline" => (2, 1000),
            "freehand" => (2, 5000),
            Text => (1, 1),
            _ => (2, 2),
        };

    /// <summary>
    /// İşaretlemeyi denetler: geçerliyse null döner ve <paramref name="normalized"/> saklanacak şekil JSON'udur (not
    /// iğnesinde null); değilse kullanıcıya gösterilecek ileti. Not iğnesi ve metin notsuz olamaz; öteki araçlarda not
    /// isteğe bağlıdır.
    /// </summary>
    public static string? Validate(string kind, string? shape, string? color, string? note, out string? normalized)
    {
        normalized = null;
        if (!Kinds.ContainsKey(kind))
        {
            return UiText.Of("Bilinmeyen işaretleme aracı.", "Unknown markup tool.");
        }

        if (color is not null && !ColorPattern().IsMatch(color))
        {
            return UiText.Of("Geçersiz işaretleme rengi.", "Invalid markup color.");
        }

        note = note?.Trim() ?? "";
        if (note.Length > MaxNoteLength)
        {
            return UiText.Of(
                $"İşaretleme notu en çok {MaxNoteLength} karakter olabilir.",
                $"The markup note can be at most {MaxNoteLength} characters."
            );
        }

        if (kind is Pin or Text && note.Length == 0)
        {
            return kind == Pin
                ? UiText.Of("Not boş olamaz.", "The note cannot be empty.")
                : UiText.Of("Metin işaretlemesinin yazısı boş olamaz.", "The text markup cannot be empty.");
        }

        if (kind == Pin)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(shape))
        {
            return UiText.Of("İşaretlemenin şekli eksik.", "The markup shape is missing.");
        }

        if (shape.Length > MaxShapeLength)
        {
            return UiText.Of("İşaretlemenin şekli çok büyük.", "The markup shape is too large.");
        }

        JsonObject root;
        try
        {
            root = JsonNode.Parse(shape) as JsonObject ?? throw new JsonException();
        }
        catch (JsonException)
        {
            return UiText.Of("İşaretlemenin şekli okunamadı.", "Could not read the markup shape.");
        }

        if (kind == Highlight)
        {
            // Vurgulanan nesnenin kopyası olduğu gibi saklanır; görüntüleyicinin çizebilmesi için tür ve noktalar gerekir.
            if (
                root["entity"] is not JsonObject entity
                || entity["type"]?.GetValueKind() != JsonValueKind.String
                || ReadPoints(entity["points"], 1, 200_000) is null
            )
            {
                return UiText.Of(
                    "Vurgulanacak nesne eksik ya da geçersiz.",
                    "The object to highlight is missing or invalid."
                );
            }

            normalized = new JsonObject { ["entity"] = entity.DeepClone() }.ToJsonString();
            return null;
        }

        var (min, max) = PointCount(kind);
        if (ReadPoints(root["points"], min, max) is not { } points)
        {
            return min == max
                ? UiText.Of($"{KindName(kind)} için {min} nokta gerekir.", $"{KindName(kind)} needs {min} points.")
                : UiText.Of(
                    $"{KindName(kind)} {min}–{max} noktadan oluşmalıdır.",
                    $"{KindName(kind)} must have {min}–{max} points."
                );
        }

        if (kind is not ("polyline" or "freehand" or Text) && points[0] == points[1])
        {
            return UiText.Of(
                $"{KindName(kind)} için iki farklı nokta gerekir.",
                $"{KindName(kind)} needs two different points."
            );
        }

        var result = new JsonObject
        {
            ["points"] = new JsonArray(points.Select(p => (JsonNode)new JsonArray(p.X, p.Y)).ToArray()),
        };
        if (kind == Text)
        {
            if (
                root["height"] is not JsonValue h
                || !h.TryGetValue(out double height)
                || !double.IsFinite(height)
                || height <= 0
            )
            {
                return UiText.Of("Metin yüksekliği geçersiz.", "Invalid text height.");
            }

            result["height"] = height;
        }
        normalized = result.ToJsonString();
        return null;
    }

    private static List<(double X, double Y)>? ReadPoints(JsonNode? node, int min, int max)
    {
        if (node is not JsonArray list || list.Count < min || list.Count > max)
        {
            return null;
        }

        var points = new List<(double X, double Y)>(list.Count);
        foreach (var item in list)
        {
            if (
                item is not JsonArray { Count: 2 } pair
                || pair[0] is not JsonValue a
                || pair[1] is not JsonValue b
                || !a.TryGetValue(out double x)
                || !b.TryGetValue(out double y)
                || !double.IsFinite(x)
                || !double.IsFinite(y)
            )
            {
                return null;
            }

            points.Add((x, y));
        }
        return points;
    }
}
