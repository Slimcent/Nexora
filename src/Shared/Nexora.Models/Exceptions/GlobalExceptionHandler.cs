using System.Diagnostics;
using System.Net.Mime;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexora.Models.Configurations;

namespace Nexora.Models.Exceptions;

public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (context.Response.HasStarted)
        {
            return false;
        }

        if (cancellationToken.IsCancellationRequested || context.RequestAborted.IsCancellationRequested)
        {
            context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return true;
        }

        (int status, string detail) = exception switch
        {
            BadHttpRequestException { StatusCode: StatusCodes.Status400BadRequest } =>
                (StatusCodes.Status400BadRequest, "The request is invalid."),
            InvalidCredentialsException => (StatusCodes.Status401Unauthorized, "Authentication failed."),
            ForbiddenException => (StatusCodes.Status403Forbidden, "Access to the requested resource is forbidden."),
            NotFoundException => (StatusCodes.Status404NotFound, "The requested resource was not found."),
            ConflictException => (StatusCodes.Status409Conflict, "The request conflicts with the current resource state."),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred.")
        };

        if (status == StatusCodes.Status500InternalServerError)
        {
            _logger.LogError("Unhandled exception {ExceptionType}. Trace ID {TraceId}. Correlation ID {CorrelationId}.",
                exception.GetType().FullName, GetTraceId(context), context.Items[RequestContextKeys.CorrelationId]);
        }

        ProblemDetailsFactory factory = context.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        ProblemDetails problem = factory.CreateProblemDetails(context, status, detail: detail);
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(problem, options: null, contentType: MediaTypeNames.Application.ProblemJson,
            cancellationToken: cancellationToken);
        return true;
    }

    public static void EnrichProblemDetails(ProblemDetailsContext context)
    {
        HttpContext httpContext = context.HttpContext;
        ProblemDetails problem = context.ProblemDetails;
        problem.Instance ??= httpContext.Request.Path.Value;
        problem.Detail ??= problem.Title;
        problem.Extensions["traceId"] = GetTraceId(httpContext);
        if (httpContext.Items[RequestContextKeys.CorrelationId] is string correlationId)
        {
            problem.Extensions["correlationId"] = correlationId;
        }
    }

    private static string GetTraceId(HttpContext context) =>
        Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity
            ? activity.TraceId.ToHexString()
            : context.TraceIdentifier;
}