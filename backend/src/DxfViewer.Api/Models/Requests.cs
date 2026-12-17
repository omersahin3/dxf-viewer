namespace DxfViewer.Api.Models;

/// <summary>Proje oluşturma ve yeniden adlandırma.</summary>
public sealed record ProjectRequest(string? Name);

/// <param name="Kind">İşaretleme aracı (<see cref="MarkupShape.Kinds"/>); boşsa not iğnesi.</param>
/// <param name="X">Numara rozetinin konumu (çizim koordinatı ya da PDF sayfasında oran).</param>
/// <param name="Space">"dxf" ya da "pdf"; boşsa dosyanın türünden çıkarılır.</param>
public sealed record MarkupInput(
    double X,
    double Y,
    int Page,
    string? Text,
    string? Space = null,
    string? Kind = null,
    string? Shape = null,
    string? Color = null
);

/// <summary>Notu kapatma ya da yeniden açma.</summary>
public sealed record MarkupUpdateRequest(bool IsResolved);

/// <summary>Nota yazılan açıklama; boşsa açıklama silinir.</summary>
public sealed record MarkupResponseRequest(string? Text);

/// <summary>Tıklanan nokta ve tolerans: model koordinatında ya da <paramref name="Layout"/> verilmişse o düzenin kağıt koordinatında.</summary>
public sealed record PickRequest(
    double X,
    double Y,
    double Tolerance,
    string[]? HiddenLayers = null,
    int? Layout = null
);
