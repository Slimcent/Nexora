using System.Diagnostics;
using System.Net;
using System.Net.Mime;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Nexora.Caching.Extensions;
using Nexora.Api.Filters;
using Nexora.Models.Exceptions;
using NLog;
using NLog.Config;
using NLog.Web;
using Shared.Application.Extensions;

namespace Nexora.Api.Extensions;

internal static class ServiceCollectionExtensions
{
    internal static void ConfigureLogging(this WebApplicationBuilder builder)
    {
        if (!builder.Environment.IsDevelopment())
        {
            builder.WebHost.UseSetting(WebHostDefaults.DetailedErrorsKey, "false");
        }

        builder.Logging.ClearProviders();
        // UserManager debug events can include raw codes from custom validators.
        builder.Logging.AddFilter("Microsoft.AspNetCore.Identity.UserManager", Microsoft.Extensions.Logging.LogLevel.Information);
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

            if (builder.Environment.IsDevelopment())
            {
                NLog.Targets.DebuggerTarget startupOutput = new() { Name = "startupOutput", Layout = "${level:uppercase=true} ${message}" };
                configuration.AddRule(NLog.LogLevel.Warn, NLog.LogLevel.Fatal, startupOutput, typeof(Program).FullName!);
            }

            factory.Configuration = configuration;
            return factory;
        });
    }

    internal static IServiceCollection AddNexoraApi(this IServiceCollection services, IConfiguration? configuration = null)
    {
        services.AddAuthorization();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo { Title = "Nexora API", Version = "v1" });
            options.OperationFilter<Nexora.Api.Documentation.Filters.ApiDocumentationOperationFilter>();
            options.OperationFilter<Nexora.Api.Documentation.Filters.DeviceLocationHeaderOperationFilter>();
        });
        services.AddScoped<ValidationFilter>();
        services.AddControllers(options =>
        {
            options.Filters.AddService<ValidationFilter>();
        });
        services.AddProblemDetails(options => options.CustomizeProblemDetails = GlobalExceptionHandler.EnrichProblemDetails);
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.Configure<StatusCodePagesOptions>(options => options.HandleAsync = async statusContext =>
        {
            HttpContext context = statusContext.HttpContext;
            ProblemDetailsFactory factory = context.RequestServices.GetRequiredService<ProblemDetailsFactory>();
            ProblemDetails problem = factory.CreateProblemDetails(context, context.Response.StatusCode);
            await context.Response.WriteAsJsonAsync(problem, options: null, contentType: MediaTypeNames.Application.ProblemJson,
                cancellationToken: context.RequestAborted);
        });
        if (configuration is not null)
        {
            services.AddSharedServices(configuration);
            services.AddApplicationCaching(configuration);
            IPAddress[] trustedProxies = configuration.GetSection("ForwardedHeaders:KnownProxies")
                .GetChildren().Select(proxy => IPAddress.Parse(proxy.Value!)).ToArray();
            if (trustedProxies.Length > 0)
            {
                services.Configure<ForwardedHeadersOptions>(options =>
                {
                    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
                    options.ForwardLimit = 1;
                    options.KnownIPNetworks.Clear();
                    options.KnownProxies.Clear();
                    foreach (IPAddress proxy in trustedProxies)
                    {
                        options.KnownProxies.Add(proxy);
                    }
                });
            }
        }

        return services;
    }
}