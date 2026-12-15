using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Nexora.Models.Configurations;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Shared.Application.Extensions;
using Shared.Application.Infrastructures.Authorization.Jwt;
using Shared.Application.Interfaces;
using Xunit;

namespace Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;

public class JwtAuthenticatorTests
{
    [Theory]
    [InlineData(null, 120)]
    [InlineData(" ", 120)]
    [InlineData("15", 15)]
    public async Task TokenUsesConfiguredIdentitySignatureAndExpiration(string? expires, int lifetime)
    {
        RecordingLogger<JwtAuthenticator> logger = new();
        using ServiceProvider provider = CreateProvider(logger);
        using IServiceScope scope = provider.CreateScope();
        JwtSettings settings = CreateSettings();
        JwtAuthenticator authenticator = new(scope.ServiceProvider.GetRequiredService<IServiceFactory>(), settings);
        ApplicationUser user = new() { UserName = "reader", Email = "reader@example.invalid" };
        DateTime before = DateTime.UtcNow;
        JwtTokenResponse response = await authenticator.GenerateJwtToken(user, "Support", expires);
        JwtSecurityTokenHandler handler = new();
        ClaimsPrincipal principal = handler.ValidateToken(response.Token, new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Secret!)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidIssuer = settings.Issuer,
            ValidAudience = settings.Audience,
            ClockSkew = TimeSpan.Zero
        }, out SecurityToken validatedToken);
        JwtSecurityToken token = Assert.IsType<JwtSecurityToken>(validatedToken);

        Assert.Equal(user.Id, token.Subject);
        Assert.Equal(user.Id, principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(user.UserName, principal.FindFirstValue(ClaimTypes.Name));
        Assert.Equal(user.Email, principal.FindFirstValue(ClaimTypes.Email));
        Assert.Equal("Support", principal.FindFirstValue(ClaimTypes.Role));
        Assert.True(Guid.TryParse(token.Id, out _));
        Assert.Equal(settings.Issuer, token.Issuer);
        Assert.Equal(settings.Audience, Assert.Single(token.Audiences));
        Assert.Equal(settings.Issuer, response.Issuer);
        Assert.Equal(SecurityAlgorithms.HmacSha256, token.Header.Alg);
        Assert.InRange(response.IssuedAt, before, DateTime.UtcNow);
        Assert.InRange((response.IssuedAt - token.IssuedAt).TotalSeconds, 0, 1);
        Assert.Equal(token.IssuedAt, token.ValidFrom);
        DateTime expiresAt = Assert.IsType<DateTime>(response.Expires);
        Assert.Equal(TimeSpan.FromMinutes(lifetime), expiresAt - response.IssuedAt);
        Assert.InRange((expiresAt - token.ValidTo).TotalSeconds, 0, 1);
        Assert.DoesNotContain(token.Claims, claim => claim.Type == "organisation_id");

        (LogLevel level, IReadOnlyList<KeyValuePair<string, object?>> fields) = Assert.Single(logger.Events);
        Assert.Equal(LogLevel.Information, level);
        Assert.Equal(new[] { "UserId", "Role", "{OriginalFormat}" }, fields.Select(x => x.Key));
        Assert.Equal(user.Id, fields[0].Value);
        Assert.Equal("Support", fields[1].Value);
        Assert.DoesNotContain(fields, x => Equals(x.Value, response.Token) || Equals(x.Value, settings.Secret));
    }

    [Fact]
    public async Task TokenIncludesAdditionalClaimsAndGeneratesDistinctIds()
    {
        using ServiceProvider provider = CreateProvider(new RecordingLogger<JwtAuthenticator>());
        using IServiceScope scope = provider.CreateScope();
        JwtAuthenticator authenticator = new(scope.ServiceProvider.GetRequiredService<IServiceFactory>(), CreateSettings());
        ApplicationUser user = new() { UserName = "reader", Email = "reader@example.invalid" };
        string organisationId = Guid.NewGuid().ToString();
        JwtSecurityTokenHandler handler = new();
        JwtSecurityToken first = handler.ReadJwtToken((await authenticator.GenerateJwtToken(user, "Owner", additionalClaims:
            [new Claim("organisation_id", organisationId), new Claim("custom", "additional")])).Token);
        JwtSecurityToken second = handler.ReadJwtToken((await authenticator.GenerateJwtToken(user, "Owner")).Token);
        Assert.Equal(organisationId, Assert.Single(first.Claims, x => x.Type == "organisation_id").Value);
        Assert.Equal("additional", Assert.Single(first.Claims, x => x.Type == "custom").Value);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Theory]
    [InlineData("SUB")]
    [InlineData(ClaimTypes.NameIdentifier)]
    [InlineData(ClaimTypes.Name)]
    [InlineData(ClaimTypes.Email)]
    [InlineData(JwtRegisteredClaimNames.Jti)]
    [InlineData(ClaimTypes.Role)]
    [InlineData("role")]
    [InlineData("roles")]
    [InlineData("iss")]
    [InlineData("aud")]
    [InlineData("exp")]
    [InlineData("nbf")]
    [InlineData("iat")]
    public async Task AdditionalClaimsCannotOverrideProtectedIdentity(string claimType)
    {
        using ServiceProvider provider = CreateProvider(new RecordingLogger<JwtAuthenticator>());
        using IServiceScope scope = provider.CreateScope();
        JwtAuthenticator authenticator = new(scope.ServiceProvider.GetRequiredService<IServiceFactory>(), CreateSettings());
        ApplicationUser user = new() { UserName = "reader", Email = "reader@example.invalid" };
        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() =>
            authenticator.GenerateJwtToken(user, "Support", additionalClaims: [new Claim(claimType, "override")]));
        Assert.Equal("additionalClaims", error.ParamName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrganisationClaimRejectsEmptyOrDuplicateValues(bool duplicate)
    {
        using ServiceProvider provider = CreateProvider(new RecordingLogger<JwtAuthenticator>());
        using IServiceScope scope = provider.CreateScope();
        JwtAuthenticator authenticator = new(scope.ServiceProvider.GetRequiredService<IServiceFactory>(), CreateSettings());
        ApplicationUser user = new() { UserName = "reader", Email = "reader@example.invalid" };
        List<Claim> claims = duplicate
            ? [new Claim("organisation_id", "one"), new Claim("ORGANISATION_ID", "two")]
            : [new Claim("organisation_id", " ")];
        await Assert.ThrowsAsync<ArgumentException>(() => authenticator.GenerateJwtToken(user, "Owner", additionalClaims: claims));
    }

    private static JwtSettings CreateSettings() => new()
    {
        Secret = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),
        Issuer = "test-issuer",
        Audience = "test-audience",
        Expires = "2"
    };

    private static ServiceProvider CreateProvider(RecordingLogger<JwtAuthenticator> logger) =>
        new ServiceCollection().AddLogging().AddSharedServices(new ConfigurationBuilder().Build())
            .AddSingleton<ILogger<JwtAuthenticator>>(logger).BuildServiceProvider(validateScopes: true);
}

internal sealed class RecordingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, IReadOnlyList<KeyValuePair<string, object?>> Fields)> Events { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (state is IReadOnlyList<KeyValuePair<string, object?>> fields)
        {
            Events.Add((logLevel, fields));
        }
    }
}