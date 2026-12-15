using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.TestHost;
using Microsoft.IdentityModel.Tokens;
using Nexora.Models.Configurations;
using Nexora.Models.Entities.Identity;
using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using AutoMapper;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nexora.Api.Extensions;
using Nexora.Api.Filters;
using Nexora.Caching.Interfaces;
using Nexora.Data.DependencyInjection;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Interfaces;
using Shared.Application.Infrastructures.Authorization;
using Shared.Application.Interfaces;
using Swashbuckle.AspNetCore.Swagger;
using Xunit;

namespace Nexora.IntegrationTests.Api.Extensions;

public class AuthorizationRegistrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApiRegistersScopedAuthorizationAndSharedInfrastructure(bool geolocation)
    {
        WebApplicationBuilder builder = CreateBuilder(geolocation);
        IServiceCollection services = builder.Services;
        ServiceDescriptor registration = Assert.Single(services, x => x.ServiceType == typeof(IAuthorizationHandler)
            && x.ImplementationType == typeof(CustomAuthorizationHandler));
        Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);

        await using WebApplication app = builder.Build();
        await using AsyncServiceScope first = app.Services.CreateAsyncScope();
        await using AsyncServiceScope second = app.Services.CreateAsyncScope();
        IServiceProvider scoped = first.ServiceProvider;
        CustomAuthorizationHandler handler = Assert.Single(scoped.GetServices<IAuthorizationHandler>().OfType<CustomAuthorizationHandler>());
        Assert.Same(handler, Assert.Single(scoped.GetServices<IAuthorizationHandler>().OfType<CustomAuthorizationHandler>()));
        Assert.NotSame(handler, Assert.Single(second.ServiceProvider.GetServices<IAuthorizationHandler>().OfType<CustomAuthorizationHandler>()));

        AuthorizationPolicy? policy = await scoped.GetRequiredService<IAuthorizationPolicyProvider>().GetPolicyAsync("Authorization");
        Assert.IsType<AuthorizationRequirement>(Assert.Single(Assert.IsType<AuthorizationPolicy>(policy).Requirements));
        Assert.NotNull(scoped.GetRequiredService<IHttpContextAccessor>());
        IServiceFactory factory = scoped.GetRequiredService<IServiceFactory>();
        Assert.Same(scoped.GetRequiredService<IRoleClaimService>(), factory.GetService<IRoleClaimService>());
        Assert.Same(scoped.GetRequiredService<IMenuService>(), factory.GetService<IMenuService>());
        Assert.Single(scoped.GetServices<IValidator<CreateUpdateMenuRequest>>());
        scoped.GetRequiredService<IMapper>().ConfigurationProvider.AssertConfigurationIsValid();
        Assert.NotNull(scoped.GetRequiredService<ISwaggerProvider>());
        Assert.NotNull(scoped.GetRequiredService<ICacheService>());
        Assert.NotEmpty(scoped.GetServices<IExceptionHandler>());
        Assert.Single(scoped.GetRequiredService<IOptions<MvcOptions>>().Value.Filters.OfType<ServiceFilterAttribute>(),
            x => x.ServiceType == typeof(ValidationFilter));
        Assert.Equal(geolocation, scoped.GetService<IIpGeolocationService>() is not null);
    }

    [Fact]
    public async Task ApiRegistersJwtAuthenticator()
    {
        await using WebApplication app = CreateBuilder(false).Build();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IJwtAuthenticator authenticator = scope.ServiceProvider.GetRequiredService<IJwtAuthenticator>();
        Assert.Same(authenticator, scope.ServiceProvider.GetRequiredService<IJwtAuthenticator>());
        await using AsyncServiceScope second = app.Services.CreateAsyncScope();
        Assert.NotSame(authenticator, second.ServiceProvider.GetRequiredService<IJwtAuthenticator>());
    }

    [Fact]
    public async Task ApiRegistersBearerAuthentication()
    {
        await using WebApplication app = CreateBuilder(false).Build();
        IAuthenticationSchemeProvider? schemes = app.Services.GetService<IAuthenticationSchemeProvider>();
        Assert.NotNull(schemes);
        Assert.Single(await schemes.GetAllSchemesAsync(), x => x.Name == "Bearer");
    }

    [Theory]
    [InlineData("valid", HttpStatusCode.OK)]
    [InlineData("signature", HttpStatusCode.Unauthorized)]
    [InlineData("issuer", HttpStatusCode.Unauthorized)]
    [InlineData("audience", HttpStatusCode.Unauthorized)]
    [InlineData("lifetime", HttpStatusCode.Unauthorized)]
    [InlineData("algorithm", HttpStatusCode.Unauthorized)]
    public async Task BearerMiddlewareAuthenticatesOnlyMatchingTokens(string scenario, HttpStatusCode expected)
    {
        WebApplicationBuilder builder = CreateBuilder(false);
        builder.WebHost.UseTestServer();
        await using WebApplication app = builder.Build();
        app.ConfigurePipeline();
        app.MapGet("/jwt-probe", () => Results.Ok()).RequireAuthorization();
        await app.StartAsync();

        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        JwtSettings settings = scope.ServiceProvider.GetRequiredService<JwtSettings>();
        IJwtAuthenticator authenticator = scope.ServiceProvider.GetRequiredService<IJwtAuthenticator>();
        ApplicationUser user = new() { UserName = "reader", Email = "reader@example.invalid" };
        string token = Assert.IsType<string>((await authenticator.GenerateJwtToken(user, "Support")).Token);
        if (scenario != "valid")
        {
            DateTime now = DateTime.UtcNow;
            string secret = scenario == "signature" ? Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)) : settings.Secret!;
            SymmetricSecurityKey key = new(Encoding.UTF8.GetBytes(secret));
            JwtSecurityToken signedToken = new(
                issuer: scenario == "issuer" ? "untrusted-issuer" : settings.Issuer,
                audience: scenario == "audience" ? "untrusted-audience" : settings.Audience,
                notBefore: now.AddMinutes(-5),
                expires: scenario == "lifetime" ? now.AddMinutes(-1) : now.AddMinutes(5),
                signingCredentials: new SigningCredentials(key, scenario == "algorithm" ? SecurityAlgorithms.HmacSha384 : SecurityAlgorithms.HmacSha256));
            token = new JwtSecurityTokenHandler().WriteToken(signedToken);
        }

        using HttpClient client = app.GetTestClient();
        using HttpRequestMessage request = new(HttpMethod.Get, "https://localhost/jwt-probe");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using HttpResponseMessage response = await client.SendAsync(request);
        Assert.Equal(expected, response.StatusCode);
    }

    private static WebApplicationBuilder CreateBuilder(bool geolocation)
    {
        Dictionary<string, string?> settings = new()
        {
            ["ConnectionStrings:Nexora"] = "Server=(localdb)\\MSSQLLocalDB;Database=NexoraRegistrationTests;Integrated Security=true;Encrypt=false"
        };
        if (geolocation)
        {
            settings["IpGeolocation:Endpoint"] = "https://geo.example.invalid";
        }

        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        builder.Services.AddNexoraData().AddNexoraApi(builder.Configuration);
        return builder;
    }
}