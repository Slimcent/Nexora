using System.Security.Claims;
using Nexora.Models.Constants;

namespace Nexora.Models.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static string? GetUsername(this ClaimsPrincipal user) =>
        AuthenticatedIdentities(user).Select(identity => identity.Name)
            .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name));

    public static string? GetUserId(this ClaimsPrincipal user) =>
        user.GetClaimValues(AppConstants.Identity.LegacyUserIdClaim).FirstOrDefault()
            ?? user.GetClaimValues(ClaimTypes.NameIdentifier).FirstOrDefault();

    public static IEnumerable<string> GetRoles(this ClaimsPrincipal user) =>
        DistinctValues(AuthenticatedIdentities(user).SelectMany(identity => identity.FindAll(identity.RoleClaimType)));

    public static IEnumerable<Claim> GetClaims(this ClaimsPrincipal user) =>
        AuthenticatedIdentities(user).SelectMany(identity => identity.Claims);

    public static IEnumerable<string> GetClaimValues(this ClaimsPrincipal user, string claimType) =>
        DistinctValues(AuthenticatedIdentities(user).SelectMany(identity => identity.FindAll(claimType)));

    public static bool HasClaimValue(this ClaimsPrincipal user, string claimValue) =>
        !string.IsNullOrWhiteSpace(claimValue) &&
        user.GetClaims().Any(claim => string.Equals(claim.Value, claimValue, StringComparison.OrdinalIgnoreCase));

    public static bool HasRole(this ClaimsPrincipal user, string role) =>
        user.GetRoles().Contains(role, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<ClaimsIdentity> AuthenticatedIdentities(ClaimsPrincipal user) =>
        user.Identities.Where(identity => identity.IsAuthenticated);

    private static IEnumerable<string> DistinctValues(IEnumerable<Claim> claims) =>
        claims.Select(claim => claim.Value).Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase);
}