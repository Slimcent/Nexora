using Shared.Application.BackgroundTasks;

using System.Net.Http.Headers;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Models.Interfaces;
using Nexora.Models.Mappings;
using Nexora.Models.Validators.Request;
using Shared.Application.Infrastructures.Authorization;
using Shared.Application.Infrastructures.Authorization.Jwt;
using Shared.Application.Interfaces;
using Shared.Application.Services;

namespace Shared.Application.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSharedServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDataProtection();
        services.AddHttpContextAccessor();

        services.ConfigureValidation();
        services.ConfigureMapping();
        services.ConfigureApplicationServices();
        services.ConfigureIpGeolocation(configuration);

        return services;
    }

    private static IServiceCollection ConfigureValidation(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(CreateUpdateMenuRequestValidator).Assembly);

        return services;
    }

    private static IServiceCollection ConfigureMapping(this IServiceCollection services)
    {
        services.AddAutoMapper(options => { }, typeof(MenuMappingProfile).Assembly);

        return services;
    }

    private static IServiceCollection ConfigureApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<IServiceFactory, ServiceFactory>();
        services.AddScoped<IRoleClaimService, RoleClaimService>();
        services.AddScoped<IMenuService, MenuService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IAuditTrailService, AuditTrailService>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        services.AddScoped<StaffService>();
        services.AddScoped<IStaffService>(provider => provider.GetRequiredService<StaffService>());
        services.AddScoped<IOrganisationService, OrganisationService>();
        services.AddScoped<IOrganisationInvitationService, OrganisationInvitationService>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<SendCreateUserEmailTask>();
        services.AddScoped<SendResetPasswordEmailTask>();
        services.AddScoped<SendChangeEmailTask>();
        services.AddScoped<SendOrganisationInvitationEmailTask>();
        services.AddScoped<IJwtAuthenticator, JwtAuthenticator>();

        return services;
    }


    public static IServiceCollection ConfigureAuthorization(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();

        services.AddAuthorization(options =>
        {
            options.AddPolicy("Authorization", policy =>
            {
                policy.Requirements.Add(new AuthorizationRequirement());
            });
        });

        services.AddScoped<IAuthorizationHandler, CustomAuthorizationHandler>();

        return services;
    }


    private static IServiceCollection ConfigureIpGeolocation(this IServiceCollection services, IConfiguration configuration)
    {
        IConfigurationSection settings = configuration.GetSection("IpGeolocation");

        string? endpoint = settings["Endpoint"];

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return services;
        }

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? address) ||
            address.Scheme != Uri.UriSchemeHttps ||
            address.UserInfo.Length != 0 ||
            address.Query.Length != 0 ||
            address.Fragment.Length != 0)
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
        .ConfigurePrimaryHttpMessageHandler(() =>
            new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false
            })
        .RemoveAllLoggers();

        return services;
    }
}