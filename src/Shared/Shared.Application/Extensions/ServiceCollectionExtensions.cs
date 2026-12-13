using FluentValidation;
using Microsoft.AspNetCore.DataProtection;
using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Models.Interfaces;
using Nexora.Models.Validators.Request;
using Shared.Application.Interfaces;
using Nexora.Models.Mappings;
using Shared.Application.Services;

namespace Shared.Application.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSharedServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDataProtection();
        services.AddValidatorsFromAssembly(typeof(CreateUpdateMenuRequestValidator).Assembly);
        services.AddAutoMapper(
            cfg => { },
            typeof(MenuMappingProfile).Assembly);
        services.AddScoped<IServiceFactory, ServiceFactory>();
        services.AddScoped<IRoleClaimService, RoleClaimService>();
        services.AddScoped<IMenuService, MenuService>();

        IConfigurationSection settings = configuration.GetSection("IpGeolocation");
        string? endpoint = settings["Endpoint"];
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return services;
        }

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? address) || address.Scheme != Uri.UriSchemeHttps
            || address.UserInfo.Length != 0 || address.Query.Length != 0 || address.Fragment.Length != 0)
        {
            throw new InvalidOperationException("IpGeolocation:Endpoint must be an HTTPS base URI without credentials, a query or a fragment.");
        }

        Uri baseAddress = new(address.AbsoluteUri.TrimEnd('/') + "/");
        int timeoutSeconds = settings.GetValue("TimeoutSeconds", 3);
        if (timeoutSeconds is < 1 or > 30)
        {
            throw new InvalidOperationException("IpGeolocation:TimeoutSeconds must be between 1 and 30.");
        }

        string? token = settings["BearerToken"];
        services.AddHttpClient<IIpGeolocationService, IpGeolocationService>(client =>
        {
            client.BaseAddress = baseAddress;
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
            client.MaxResponseContentBufferSize = 64 * 1024;
            if (!string.IsNullOrWhiteSpace(token))
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
        })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();

        return services;
    }
}