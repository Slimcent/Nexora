
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Nexora.Models.Configurations;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Shared.Application.Interfaces;

namespace Shared.Application.Infrastructures.Authorization.Jwt;

public class JwtAuthenticator : IJwtAuthenticator
{
    private readonly JwtSettings _jwtSettings;
    private readonly ILogger<JwtAuthenticator> _logger;

    public JwtAuthenticator(IServiceFactory serviceFactory, JwtSettings jwtSettings)
    {
        _jwtSettings = jwtSettings;
        _logger = serviceFactory.GetService<ILogger<JwtAuthenticator>>();
    }

    public Task<JwtTokenResponse> GenerateJwtToken(ApplicationUser user, string role, string? expires = null, List<Claim>? additionalClaims = null)
    {
        DateTime issuedAt = DateTime.UtcNow;

        JwtSecurityTokenHandler jwtTokenHandler = new();

        byte[] key = Encoding.UTF8.GetBytes(_jwtSettings.Secret!);

        List<Claim> claims = new()
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id),
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Name, user.UserName!),
            new Claim(ClaimTypes.Email, user.Email!),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, role)
        };

        if (additionalClaims is not null)
        {
            foreach (Claim claim in additionalClaims)
            {
                if (string.Equals(claim.Type, JwtRegisteredClaimNames.Sub,
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, ClaimTypes.NameIdentifier,
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, ClaimTypes.Name,
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, ClaimTypes.Email,
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, JwtRegisteredClaimNames.Jti,
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, ClaimTypes.Role,
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, "role",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, "roles",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, "iss",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, "aud",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, "exp",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, "nbf",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(claim.Type, "iat",
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException(
                        $"The claim type '{claim.Type}' cannot be supplied as an additional claim.",
                        nameof(additionalClaims));
                }

                if (string.Equals(claim.Type, "organisation_id",
                        StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(claim.Value) || claims.Any(x => string.Equals(x.Type, "organisation_id", StringComparison.OrdinalIgnoreCase)))
                    {
                        throw new ArgumentException("Only one non-empty Organisation ID is allowed.", nameof(additionalClaims));
                    }
                }

                claims.Add(claim);
            }
        }

        DateTime expiresAt = string.IsNullOrWhiteSpace(expires)
            ? issuedAt.AddHours(double.Parse(_jwtSettings.Expires))
            : issuedAt.AddMinutes(double.Parse(expires));

        SecurityTokenDescriptor tokenDescriptor = new()
        {
            Subject = new ClaimsIdentity(claims),
            IssuedAt = issuedAt,
            NotBefore = issuedAt,
            Expires = expiresAt,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(key),
                SecurityAlgorithms.HmacSha256Signature),
            Issuer = _jwtSettings.Issuer,
            Audience = _jwtSettings.Audience
        };

        SecurityToken token = jwtTokenHandler.CreateToken(tokenDescriptor);
        string jwtToken = jwtTokenHandler.WriteToken(token);

        JwtTokenResponse result = new()
        {
            Token = jwtToken,
            IssuedAt = issuedAt,
            Issuer = tokenDescriptor.Issuer,
            Expires = expiresAt
        };

        _logger.LogInformation(
            "JWT token generated for user {UserId} with role {Role}",
            user.Id,
            role);

        return Task.FromResult(result);
    }
}
