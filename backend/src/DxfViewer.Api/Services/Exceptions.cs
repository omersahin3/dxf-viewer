namespace DxfViewer.Api.Services;

/// <summary>İş kuralı ihlali (HTTP 400).</summary>
public sealed class BusinessRuleException(string message) : Exception(message);

/// <summary>Kayıt bulunamadı (HTTP 404).</summary>
public sealed class NotFoundException(string message = "Kayıt bulunamadı.") : Exception(message);
