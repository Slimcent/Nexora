using Nexora.Models.Dtos.Responses;
using System.Security.Claims;
using Nexora.Models.Entities.Identity;

namespace Shared.Application.Interfaces
{
    public interface IJwtAuthenticator
    {
        Task<JwtTokenResponse> GenerateJwtToken(ApplicationUser user, string role, string? expires = null, List<Claim>? additionalClaims = null);
    }
}