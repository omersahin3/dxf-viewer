using DxfViewer.Api.Services;
using Microsoft.AspNetCore.Diagnostics;

namespace DxfViewer.Api.Hosting;

/// <summary>Alan hatalarını HTTP durum kodlarına çevirir; beklenmeyen hatalarda iç ayrıntıyı istemciye sızdırmaz.</summary>
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception e, CancellationToken ct)
    {
        var (status, message) = e switch
        {
            BusinessRuleException => (StatusCodes.Status400BadRequest, e.Message),
            NotFoundException => (StatusCodes.Status404NotFound, e.Message),
            BadHttpRequestException b => (b.StatusCode, "İstek geçersiz: " + b.Message),
            _ => (StatusCodes.Status500InternalServerError, "Beklenmeyen bir hata oluştu. Hata kaydı: " + ctx.TraceIdentifier)
        };
        if (status >= 500) log.LogError(e, "İşlenmeyen hata {TraceId}", ctx.TraceIdentifier);

        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(new { message, status }, ct);
        return true;
    }
}
