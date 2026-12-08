using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;

namespace Nexora.Models.Middlewares;

public sealed class CorrelationIdMiddleware
{
    public const string HeaderName = AppConstants.Http.CorrelationIdHeader;
    public const string ItemName = RequestContextKeys.CorrelationId;

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        StringValues values = context.Request.Headers[HeaderName];
        string? suppliedId = values.Count == 1 ? values[0] : null;
        string correlationId = suppliedId is { Length: > 0 and <= AppConstants.Http.MaxCorrelationIdLength } && suppliedId.All(IsAllowed)
            ? suppliedId
            : Guid.NewGuid().ToString("N");

        context.Items[ItemName] = correlationId;
        Activity.Current?.SetTag(AppConstants.Http.CorrelationIdActivityTag, correlationId);
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using IDisposable? scope = _logger.BeginScope(new Dictionary<string, object> { [ItemName] = correlationId });
        await _next(context);
    }

    private static bool IsAllowed(char character) => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.';
}