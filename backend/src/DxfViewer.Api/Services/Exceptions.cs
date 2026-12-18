namespace DxfViewer.Api.Services;

/// <summary>İş kuralı ihlali (HTTP 400).</summary>
public sealed class BusinessRuleException(string message) : Exception(message);

/// <summary>Kayıt bulunamadı (HTTP 404).</summary>
public sealed class NotFoundException(string? message = null)
    : Exception(message ?? UiText.Of("Kayıt bulunamadı.", "Record not found."));
