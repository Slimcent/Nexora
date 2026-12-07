using System.Security.Claims;
using Nexora.Models.Extensions;
using Xunit;

namespace Nexora.IntegrationTests.Unit.Models.Extensions;

[Trait("Category", "Unit")]
public class ClaimsPrincipalExtensionsTests
{
    [Fact]
    public void ClaimsResolveOnlyFromAuthenticatedIdentitiesAndAcceptLegacyId()
    {
        ClaimsIdentity anonymous = new([
            new Claim("Id", "untrusted"),
            new Claim(ClaimTypes.Name, "Untrusted"),
            new Claim(ClaimTypes.Role, "SuperAdmin"),
            new Claim("permission", "untrusted-value")
        ]);
        ClaimsIdentity authenticated = new([
            new Claim("Id", "legacy"),
            new Claim(ClaimTypes.NameIdentifier, "standard"),
            new Claim(ClaimTypes.Name, "Test user"),
            new Claim(ClaimTypes.Role, "Owner"),
            new Claim(ClaimTypes.Role, "owner"),
            new Claim("permission", "read"),
            new Claim("permission", "READ"),
            new Claim("permission", " ")
        ], "Tests");
        ClaimsPrincipal principal = new([anonymous, authenticated]);

        Assert.Equal("legacy", principal.GetUserId());
        Assert.Equal("Test user", principal.GetUsername());
        Assert.Equal(authenticated.Claims, principal.GetClaims());
        Assert.Equal("Owner", Assert.Single(principal.GetRoles()));
        Assert.Equal("read", Assert.Single(principal.GetClaimValues("permission")));
        Assert.True(principal.HasRole("OWNER"));
        Assert.True(principal.HasClaimValue("READ"));
        Assert.False(principal.HasRole("SuperAdmin"));
        Assert.False(principal.HasClaimValue("untrusted-value"));
    }

    [Fact]
    public void ClaimsSupportStandardIdentifierAndConfiguredNameAndRoleTypes()
    {
        ClaimsPrincipal principal = new(new ClaimsIdentity([
            new Claim("Id", " "),
            new Claim(ClaimTypes.NameIdentifier, "standard"),
            new Claim("name", "Test user"),
            new Claim("role", "Member")
        ], "Tests", "name", "role"));

        Assert.Equal("standard", principal.GetUserId());
        Assert.Equal("Test user", principal.GetUsername());
        Assert.Equal("Member", Assert.Single(principal.GetRoles()));
    }
}
