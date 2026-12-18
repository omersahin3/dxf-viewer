using DxfViewer.Api.Services;
using Microsoft.AspNetCore.Diagnostics;

namespace DxfViewer.Api.Hosting;

/// <summary>Alan hatalarını HTTP durum kodlarına çevirir; beklenmeyen hatalarda iç ayrıntıyı istemciye sızdırmaz.</summary>
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        var (status, message) = exception switch
        {
            BusinessRuleException => (StatusCodes.Status400BadRequest, exception.Message),
            NotFoundException => (StatusCodes.Status404NotFound, exception.Message),
            BadHttpRequestException b => (b.StatusCode, UiText.Of("İstek geçersiz: ", "Invalid request: ") + b.Message),
            _ => (
                StatusCodes.Status500InternalServerError,
                UiText.Of(
                    "Beklenmeyen bir hata oluştu. Hata kaydı: ",
                    "An unexpected error occurred. Error reference: "
                ) + httpContext.TraceIdentifier
            ),
        };
        if (status >= 500)
        {
            log.LogError(exception, "İşlenmeyen hata {TraceId}", httpContext.TraceIdentifier);
        }

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(new { message, status }, cancellationToken);
        return true;
    }
}
