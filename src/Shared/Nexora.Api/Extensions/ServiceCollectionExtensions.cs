
using System.Diagnostics;
using System.Net;
using System.Net.Mime;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.IdentityModel.Tokens;
using Nexora.Api.Filters;
using Nexora.Caching.Extensions;
using Nexora.Models.Configurations;
using Nexora.Models.Configurations.ConfigurationsBinder;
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

            factory.Setup().SetupExtensions(extensions =>
                extensions.RegisterLayoutRenderer(
                    "activity-trace-id",
                    _ => Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity
                        ? activity.TraceId.ToHexString()
                        : string.Empty));

            XmlLoggingConfiguration configuration = new(Path.Combine(AppContext.BaseDirectory, "Logging", "nlog.config"), factory);

            string? directory = services.GetRequiredService<IConfiguration>()["Logging:File:Directory"];

            if (!string.IsNullOrWhiteSpace(directory))
            {
                configuration.Variables["logDirectory"] = directory;
            }

            if (builder.Environment.IsDevelopment())
            {
                NLog.Targets.DebuggerTarget startupOutput = new()
                {
                    Name = "startupOutput",
                    Layout = "${level:uppercase=true} ${message}"
                };

                configuration.AddRule(
                    NLog.LogLevel.Warn,
                    NLog.LogLevel.Fatal,
                    startupOutput,
                    typeof(Program).FullName!);
            }

            factory.Configuration = configuration;

            return factory;
        });
    }

    internal static IServiceCollection AddNexoraApi(this IServiceCollection services,
        IConfiguration? configuration = null)
    {
        services.ConfigureAuthorization();
        services.ConfigureSwagger();
        services.ConfigureControllers();
        services.ConfigureExceptionHandling();

        if (configuration is not null)
        {
            services.BindConfigurations(configuration);
            services.ConfigureJwtAuthentication();
            services.AddSharedServices(configuration);
            services.AddApplicationCaching(configuration);
            services.ConfigureForwardedHeaders(configuration);
        }

        return services;
    }

    private static void ConfigureJwtAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<JwtSettings>((options, settings) =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Secret!)),
                ValidateIssuer = true,
                ValidIssuer = settings.Issuer,
                ValidateAudience = true,
                ValidAudience = settings.Audience,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.Zero
            };
        });
    }

    private static IServiceCollection ConfigureSwagger(this IServiceCollection services)
    {
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
            {
                Title = "Nexora API",
                Version = "v1"
            });

            options.OperationFilter<Documentation.Filters.ApiDocumentationOperationFilter>();

            options.OperationFilter<Documentation.Filters.DeviceLocationHeaderOperationFilter>();
        });

        return services;
    }

    private static IServiceCollection ConfigureControllers(this IServiceCollection services)
    {
        services.AddScoped<ValidationFilter>();

        services.AddControllers(options =>
        {
            options.Filters.AddService<ValidationFilter>();
        }).AddJsonOptions(options => options.JsonSerializerOptions.AllowDuplicateProperties = false);

        return services;
    }

    private static IServiceCollection ConfigureExceptionHandling(this IServiceCollection services)
    {
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = GlobalExceptionHandler.EnrichProblemDetails;
        });

        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.Configure<StatusCodePagesOptions>(options =>
        {
            options.HandleAsync = async statusContext =>
            {
                HttpContext context = statusContext.HttpContext;

                ProblemDetailsFactory factory = context.RequestServices
                    .GetRequiredService<ProblemDetailsFactory>();

                ProblemDetails problem = factory.CreateProblemDetails(context, context.Response.StatusCode);

                await context.Response.WriteAsJsonAsync(problem, options: null, contentType: MediaTypeNames.Application.ProblemJson,
                    cancellationToken: context.RequestAborted);
            };
        });

        return services;
    }

    private static IServiceCollection ConfigureForwardedHeaders(this IServiceCollection services, IConfiguration configuration)
    {
        IPAddress[] trustedProxies = configuration
            .GetSection("ForwardedHeaders:KnownProxies")
            .GetChildren()
            .Select(proxy => IPAddress.Parse(proxy.Value!))
            .ToArray();

        if (trustedProxies.Length == 0)
        {
            return services;
        }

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

        return services;
    }
}
