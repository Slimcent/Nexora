using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Nexora.Api.Extensions;
using Nexora.Data.DependencyInjection;
using Nexora.Models.Configurations;
using Nexora.Models.Configurations.ConfigurationsBinder;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Shared.Application.Interfaces;
using Xunit;

namespace Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;

public class JwtSettingsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApiResolvesSettingsFromEnvironmentSourcesAndProducesAValidToken(bool fromLocalFile)
    {
        Dictionary<string, string?> values = JwtTestConfiguration.Values();
        DirectoryInfo directory = Directory.CreateTempSubdirectory("nexora-jwt-");
        string path = Path.Combine(directory.FullName, ".env");
        string prefix = $"NEXORA_TEST_{Guid.NewGuid():N}_";
        try
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = directory.FullName,
                EnvironmentName = Environments.Development
            });

            if (fromLocalFile)
            {
                builder.Configuration.Sources.Clear();
                await File.WriteAllLinesAsync(path, values.Select(x => $"{x.Key.Replace(":", "__")}={x.Value}"));
                builder.AddLocalEnvironment();
            }
            else
            {
                foreach ((string key, string? value) in values)
                {
                    Environment.SetEnvironmentVariable(prefix + key.Replace(":", "__"), value);
                }
                builder.Configuration.AddEnvironmentVariables(prefix);
            }

            builder.Services.AddNexoraData().AddNexoraApi(builder.Configuration);
            await using WebApplication app = builder.Build();
            await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
            JwtSettings settings = scope.ServiceProvider.GetRequiredService<JwtSettings>();
            Assert.Same(settings, app.Services.GetRequiredService<JwtSettings>());
            Assert.True(!string.IsNullOrWhiteSpace(settings.Secret) &&
                string.Equals(values["JwtSettings:Secret"], settings.Secret, StringComparison.Ordinal), "The configured test key must be bound.");
            Assert.True(double.TryParse(settings.Expires, NumberStyles.Float, CultureInfo.InvariantCulture, out double hours) && hours > 0);
            Assert.Equal(values["JwtSettings:Issuer"], settings.Issuer);
            Assert.Equal(values["JwtSettings:Audience"], settings.Audience);

            IJwtAuthenticator authenticator = scope.ServiceProvider.GetRequiredService<IJwtAuthenticator>();
            ApplicationUser user = new() { UserName = "reader", Email = "reader@example.invalid" };
            string organisationId = Guid.NewGuid().ToString();
            JwtTokenResponse response = await authenticator.GenerateJwtToken(user, "Owner", additionalClaims:
                [new Claim("organisation_id", organisationId), new Claim("custom", "reports")]);

            string token = Assert.IsType<string>(response.Token);
            string[] segments = token.Split('.');
            Assert.True(segments.Length == 3 && segments.All(segment => segment.Length > 0 &&
                segment.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')), "Expected a three-segment compact JWT.");
            JwtSecurityTokenHandler handler = new();
            JwtSecurityToken parsed = handler.ReadJwtToken(token);
            ClaimsPrincipal principal = handler.ValidateToken(token, new TokenValidationParameters
            {
                ValidIssuer = settings.Issuer,
                ValidAudience = settings.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Secret!)),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ValidateIssuerSigningKey = true,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            }, out _);

            Assert.Equal(user.Id, parsed.Subject);
            Assert.Equal(organisationId, principal.FindFirstValue("organisation_id"));
            Assert.Equal("reports", principal.FindFirstValue("custom"));
            Assert.Equal(TimeSpan.FromHours(hours), Assert.IsType<DateTime>(response.Expires) - response.IssuedAt);
        }
        finally
        {
            if (fromLocalFile)
            {
                File.Delete(path);
            }
            else
            {
                foreach (string key in values.Keys)
                {
                    Environment.SetEnvironmentVariable(prefix + key.Replace(":", "__"), null);
                }
            }

            directory.Delete();
        }
    }

    [Theory]
    [InlineData("Secret", null, "The JWT secret was not found.")]
    [InlineData("Secret", "", "The JWT secret was not found.")]
    [InlineData("Secret", " ", "The JWT secret was not found.")]
    [InlineData("Expires", null, "The JWT expiration value must be greater than zero.")]
    [InlineData("Expires", "0", "The JWT expiration value must be greater than zero.")]
    [InlineData("Expires", "-1", "The JWT expiration value must be greater than zero.")]
    [InlineData("Issuer", null, "The JWT issuer was not found.")]
    [InlineData("Audience", null, "The JWT audience was not found.")]
    public void ExplicitBinderRejectsMissingOrInvalidValuesBeforeGeneration(string field, string? value, string message)
    {
        Dictionary<string, string?> values = JwtTestConfiguration.Values();
        values[$"JwtSettings:{field}"] = value;
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        IServiceCollection services = new ServiceCollection();
        Assert.Equal(message, Assert.Throws<InvalidOperationException>(() => services.BindConfigurations(configuration)).Message);
        Assert.DoesNotContain(services, x => x.ServiceType == typeof(JwtSettings));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-numeric")]
    public void ExplicitBinderRejectsUnparseableExpiration(string expires)
    {
        Dictionary<string, string?> values = JwtTestConfiguration.Values();
        values["JwtSettings:Expires"] = expires;
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().BindConfigurations(configuration));
    }

    [Theory]
    [InlineData("Secret", null)]
    [InlineData("Secret", "short-test-key")]
    [InlineData("Expires", null)]
    [InlineData("Expires", "NaN")]
    [InlineData("Expires", "Infinity")]
    [InlineData("Expires", "0")]
    [InlineData("Expires", "-1")]
    [InlineData("Issuer", " ")]
    [InlineData("Audience", null)]
    public void ApiRegistrationRejectsInvalidSettingsBeforeHostBuild(string field, string? value)
    {
        Dictionary<string, string?> values = JwtTestConfiguration.Values();
        values[$"JwtSettings:{field}"] = value;
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Configuration.AddInMemoryCollection(values);

        Assert.Throws<InvalidOperationException>(() => builder.Services.AddNexoraApi(builder.Configuration));
        Assert.DoesNotContain(builder.Services, x => x.ServiceType == typeof(JwtSettings));
    }

    [Fact]
    public async Task ApiAcceptsPositiveFractionalHours()
    {
        Dictionary<string, string?> values = JwtTestConfiguration.Values();
        values["JwtSettings:Expires"] = 0.5.ToString(CultureInfo.CurrentCulture);
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(values);
        builder.Services.AddNexoraApi(builder.Configuration).AddNexoraData();
        await using WebApplication app = builder.Build();
        JwtSettings settings = app.Services.GetRequiredService<JwtSettings>();
        Assert.Equal(0.5, double.Parse(settings.Expires, CultureInfo.CurrentCulture));
    }

}

internal static class JwtTestConfiguration
{
    internal static Dictionary<string, string?> Values() => new()
    {
        ["JwtSettings:Secret"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
        ["JwtSettings:Expires"] = "2",
        ["JwtSettings:Issuer"] = "test-issuer",
        ["JwtSettings:Audience"] = "test-audience",
        ["EmailSettings:Server"] = "localhost",
        ["EmailSettings:Port"] = "587",
        ["EmailSettings:AppUrl"] = "https://app.example.test",
        ["EmailSettings:SenderEmail"] = "sender@example.test",
        ["EmailSettings:SenderName"] = "Test sender",
        ["EmailSettings:Password"] = "fake-test-password"
    };
}