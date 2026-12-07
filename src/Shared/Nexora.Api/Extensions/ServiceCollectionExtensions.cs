using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Nexora.Models.Exceptions;
using NLog;
using NLog.Config;
using NLog.Web;

namespace Nexora.Api.Extensions;

internal static class ServiceCollectionExtensions
{
    internal static void ConfigureLogging(this WebApplicationBuilder builder)
    {
        builder.Logging.ClearProviders();
        builder.UseNLog(new NLogAspNetCoreOptions
        {
            IncludeScopes = true,
            RegisterHttpContextAccessor = false,
            RemoveLoggerFactoryFilter = false,
            ShutdownOnDispose = true
        }, services =>
        {
            LogFactory factory = new();
            factory.Setup().SetupExtensions(extensions => extensions.RegisterLayoutRenderer("activity-trace-id", _ =>
                Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity ? activity.TraceId.ToHexString() : string.Empty));

            XmlLoggingConfiguration configuration = new(Path.Combine(AppContext.BaseDirectory, "Logging", "nlog.config"), factory);
            string? directory = services.GetRequiredService<IConfiguration>()["Logging:File:Directory"];
            if (!string.IsNullOrWhiteSpace(directory))
            {
                configuration.Variables["logDirectory"] = directory;
            }

            factory.Configuration = configuration;
            return factory;
        });
    }

    internal static IServiceCollection AddNexoraApi(this IServiceCollection services)
    {
        services.AddAuthorization();
        services.AddOpenApi();
        services.AddMvcCore();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = GlobalExceptionHandler.EnrichProblemDetails);
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.Configure<StatusCodePagesOptions>(options => options.HandleAsync = async statusContext =>
        {
            HttpContext context = statusContext.HttpContext;
            ProblemDetailsFactory factory = context.RequestServices.GetRequiredService<ProblemDetailsFactory>();
            ProblemDetails problem = factory.CreateProblemDetails(context, context.Response.StatusCode);
            await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json",
                cancellationToken: context.RequestAborted);
        });
        return services;
    }
}
