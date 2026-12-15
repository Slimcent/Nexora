using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Enums;
using Shared.Application.Extensions;
using Shared.Application.Infrastructures.Authorization;
using Xunit;

namespace Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;

public class CustomAuthorizationHandlerTests
{
    private const string EndpointCode = "reports-read";

    [Theory]
    [InlineData("unauthenticated", false)]
    [InlineData("missing user ID", false)]
    [InlineData("missing endpoint", false)]
    [InlineData("missing scope", false)]
    [InlineData("unnamed endpoint", false)]
    [InlineData("blank endpoint", false)]
    [InlineData("missing user", false)]
    [InlineData("inactive user", false)]
    [InlineData("no grants", false)]
    [InlineData("role", true)]
    [InlineData("direct", true)]
    [InlineData("both", true)]
    [InlineData("inactive assignment", false)]
    [InlineData("inactive role", false)]
    [InlineData("inactive role type", false)]
    [InlineData("inactive role claim", false)]
    [InlineData("different role claim", false)]
    [InlineData("wrong role claim type", false)]
    [InlineData("wrong direct claim type", false)]
    [InlineData("inactive direct claim", false)]
    [InlineData("different direct claim", false)]
    [InlineData("organisation catalogue permission", true)]
    [InlineData("other role has grant", true)]
    [InlineData("organisation assignment is not platform", false)]
    public async Task PlatformChecksEndpointUserAndEitherGrant(string scenario, bool allowed)
    {
        await using AuthorizationDatabase database = new();
        ApplicationUser user = await database.AddUser();
        string roleCode = scenario == "organisation assignment is not platform" ? SeedingConstants.Roles.OwnerCode : SeedingConstants.Roles.SupportCode;
        ApplicationRole role = await database.Context.Roles.Include(x => x.RoleType).SingleAsync(x => x.Code == roleCode);
        if (scenario is not ("direct" or "inactive direct claim" or "different direct claim" or "wrong direct claim type" or "no grants"))
        {
            database.Context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, RoleId = role.Id, Active = scenario != "inactive assignment" });
            database.Context.RoleClaims.Add(new ApplicationRoleClaim { RoleId = role.Id, ClaimType = scenario == "wrong role claim type" ? "profile" : SeedingConstants.Administration.ClaimType, ClaimValue = scenario == "different role claim" ? "other" : " REPORTS-READ ", Active = scenario != "inactive role claim" });
        }
        if (scenario is "direct" or "both" or "inactive direct claim" or "different direct claim" or "wrong direct claim type")
        {
            database.Context.UserClaims.Add(new ApplicationUserClaim { UserId = user.Id, ClaimType = scenario == "wrong direct claim type" ? "profile" : SeedingConstants.Administration.ClaimType, ClaimValue = scenario == "different direct claim" ? "other" : " REPORTS-READ ", Active = scenario != "inactive direct claim" });
        }
        if (scenario == "other role has grant")
        {
            ApplicationRole other = await database.Context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.CustomerCode);
            database.Context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, RoleId = other.Id });
        }
        if (scenario == "organisation catalogue permission")
        {
            long organisationTypeId = await database.Context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.OrganisationCode).Select(x => x.Id).SingleAsync();
            database.Context.Permissions.Add(new Permission { Name = "Read reports", ClaimValue = EndpointCode, RoleTypeId = organisationTypeId });
        }
        user.Active = scenario != "inactive user";
        role.Active = scenario != "inactive role";
        role.RoleType.Active = scenario != "inactive role type";
        await database.Context.SaveChangesAsync();

        string? userId = scenario == "missing user ID" ? null : scenario == "missing user" ? Guid.NewGuid().ToString() : user.Id;
        string? endpoint = scenario == "unnamed endpoint" ? null : scenario == "blank endpoint" ? " " : " RePortS-ReAd ";
        Assert.Equal(allowed, await database.Authorize(userId, endpoint, scenario == "missing scope" ? null : AuthorizationScope.Platform, scenario != "unauthenticated", scenario != "missing endpoint"));
    }

    [Theory]
    [InlineData("role", true)]
    [InlineData("direct", true)]
    [InlineData("both", true)]
    [InlineData("neither", false)]
    [InlineData("inactive membership", false)]
    [InlineData("inactive organisation", false)]
    [InlineData("inactive role", false)]
    [InlineData("inactive role type", false)]
    [InlineData("inactive role grant", false)]
    [InlineData("inactive direct grant", false)]
    [InlineData("inactive permission", false)]
    [InlineData("wrong permission type", false)]
    [InlineData("different endpoint", false)]
    [InlineData("wrong role", false)]
    [InlineData("missing organisation claim", false)]
    [InlineData("conflicting organisation claims", false)]
    public async Task OrganisationChecksActiveMembershipAndScopedGrants(string scenario, bool allowed)
    {
        await using AuthorizationDatabase database = new();
        ApplicationUser user = await database.AddUser();
        ApplicationRole role = await database.Context.Roles.Include(x => x.RoleType).SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        Organisation organisation = new() { Name = "Organisation", Active = scenario != "inactive organisation" };
        OrganisationMembership membership = new() { UserId = user.Id, Organisation = organisation, Role = role, Active = scenario != "inactive membership" };
        long permissionType = scenario == "wrong permission type"
            ? await database.Context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync()
            : role.RoleTypeId;
        Permission permission = new() { Name = "Read reports", ClaimValue = scenario == "different endpoint" ? "other" : EndpointCode, RoleTypeId = permissionType, Active = scenario != "inactive permission" };
        database.Context.AddRange(membership, permission);

        if (scenario is not ("direct" or "inactive direct grant" or "neither"))
        {
            string grantRoleId = scenario == "wrong role"
                ? await database.Context.Roles.Where(x => x.Code == SeedingConstants.Roles.MemberCode).Select(x => x.Id).SingleAsync()
                : role.Id;
            database.Context.OrganisationRoleClaims.Add(new OrganisationRoleClaim { Organisation = organisation, RoleId = grantRoleId, Permission = permission, Active = scenario != "inactive role grant" });
        }
        if (scenario is "direct" or "inactive direct grant" or "both")
        {
            database.Context.OrganisationUserClaims.Add(new OrganisationUserClaim { OrganisationMembership = membership, Permission = permission, Active = scenario != "inactive direct grant" });
        }
        role.Active = scenario != "inactive role";
        role.RoleType.Active = scenario != "inactive role type";
        await database.Context.SaveChangesAsync();

        string[] organisations = scenario switch
        {
            "missing organisation claim" => [],
            "conflicting organisation claims" => [organisation.Id, Guid.NewGuid().ToString()],
            _ => [organisation.Id]
        };
        Assert.Equal(allowed, await database.Authorize(user.Id, EndpointCode, AuthorizationScope.Organisation, organisationIds: organisations));
    }

    [Theory]
    [InlineData(null, true, "both", false)]
    [InlineData(null, true, "role", false)]
    [InlineData(null, true, "direct", false)]
    [InlineData(null, false, "both", true)]
    [InlineData(null, true, "different endpoint", true)]
    [InlineData(null, true, "different user", true)]
    [InlineData(null, false, "no grants", false)]
    [InlineData("matching menu", true, "both", false)]
    [InlineData("different menu", true, "both", false)]
    public async Task PlatformBlacklistPrecedesEndpointGrants(string? menuScope, bool active, string grants, bool allowed)
    {
        await using AuthorizationDatabase database = new();
        ApplicationUser user = await database.AddUser();
        ApplicationRole role = await database.Context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
        Menu assignedMenu = new() { Name = "Assigned" };
        Menu differentMenu = new() { Name = "Different" };
        database.Context.Menus.AddRange(assignedMenu, differentMenu);
        if (grants is "both" or "role" or "different endpoint" or "different user")
        {
            database.Context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, RoleId = role.Id });
            database.Context.RoleClaims.Add(new ApplicationRoleClaim { RoleId = role.Id, ClaimType = "permission", ClaimValue = EndpointCode, Menu = assignedMenu, Active = true });
        }
        if (grants is "both" or "direct")
        {
            database.Context.UserClaims.Add(new ApplicationUserClaim { UserId = user.Id, ClaimType = "permission", ClaimValue = EndpointCode, Menu = assignedMenu });
        }
        string blacklistedUserId = grants == "different user" ? (await database.AddUser()).Id : user.Id;
        database.Context.Add(new UserClaimBlacklist
        {
            UserId = blacklistedUserId, Active = active, Claim = grants == "different endpoint" ? "other" : EndpointCode,
            Menu = menuScope == "matching menu" ? assignedMenu : menuScope == "different menu" ? differentMenu : null
        });
        await database.Context.SaveChangesAsync();
        Assert.Equal(allowed, await database.Authorize(user.Id, EndpointCode, AuthorizationScope.Platform));
    }

    [Theory]
    [InlineData("none")]
    [InlineData("organisation-wide")]
    [InlineData("menu-specific")]
    [InlineData("global")]
    public async Task OrganisationMembershipsDoNotShareGrantsOrExclusions(string blacklistScope)
    {
        await using AuthorizationDatabase database = new();
        ApplicationUser user = await database.AddUser();
        ApplicationRole owner = await database.Context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        ApplicationRole member = await database.Context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.MemberCode);
        Organisation first = new() { Name = "First" };
        Organisation second = new() { Name = "Second" };
        OrganisationMembership firstMembership = new() { UserId = user.Id, Organisation = first, Role = owner };
        OrganisationMembership secondMembership = new() { UserId = user.Id, Organisation = second, Role = member };
        Permission firstPermission = new() { Name = "Read reports", ClaimValue = EndpointCode, RoleTypeId = owner.RoleTypeId };
        Permission secondPermission = new() { Name = "Export reports", ClaimValue = "reports-export", RoleTypeId = owner.RoleTypeId };
        database.Context.AddRange(firstMembership, secondMembership,
            new OrganisationRoleClaim { Organisation = first, Role = owner, Permission = firstPermission },
            new OrganisationUserClaim { OrganisationMembership = secondMembership, Permission = secondPermission });
        if (blacklistScope != "none")
        {
            database.Context.Add(new UserClaimBlacklist
            {
                UserId = user.Id, Organisation = blacklistScope == "global" ? null : first, Claim = EndpointCode,
                Menu = blacklistScope == "menu-specific" ? new Menu { Name = "Reports" } : null
            });
        }
        await database.Context.SaveChangesAsync();
        Assert.False(await database.Authorize(user.Id, EndpointCode, AuthorizationScope.Organisation, organisationIds: [second.Id]));
        Assert.False(await database.Authorize(user.Id, "reports-export", AuthorizationScope.Organisation, organisationIds: [first.Id]));
        Assert.True(await database.Authorize(user.Id, "reports-export", AuthorizationScope.Organisation, organisationIds: [second.Id]));
        Assert.False(await database.Authorize(user.Id, EndpointCode, AuthorizationScope.Organisation, organisationIds: [Guid.NewGuid().ToString()]));
        database.Context.OrganisationUserClaims.Add(new OrganisationUserClaim { OrganisationMembershipId = secondMembership.Id, PermissionId = firstPermission.Id });
        await database.Context.SaveChangesAsync();
        Assert.Equal(blacklistScope != "global", await database.Authorize(user.Id, EndpointCode, AuthorizationScope.Organisation, organisationIds: [second.Id]));
        Assert.Equal(blacklistScope == "none", await database.Authorize(user.Id, EndpointCode, AuthorizationScope.Organisation, organisationIds: [first.Id]));
    }

    [Fact]
    public async Task EvaluatedRequestsLogStructuredOutcomesWithoutClaimsOrTokens()
    {
        await using AuthorizationDatabase database = new();
        ApplicationUser user = await database.AddUser();
        database.Context.UserClaims.Add(new ApplicationUserClaim { UserId = user.Id, ClaimType = "permission", ClaimValue = EndpointCode });
        await database.Context.SaveChangesAsync();
        string[] sensitiveValues = ["test-private-claim", "test-bearer-token", "test-signing-secret"];
        Assert.True(await database.Authorize(user.Id, EndpointCode, AuthorizationScope.Platform, sensitiveValues: sensitiveValues));
        Assert.False(await database.Authorize(user.Id, "other", AuthorizationScope.Platform, sensitiveValues: sensitiveValues));
        Assert.Collection(database.Logger.Events,
            entry => AssertEvaluation(entry, user.Id, EndpointCode, true),
            entry => AssertOutcome(entry, LogLevel.Information, user.Id, EndpointCode),
            entry => AssertEvaluation(entry, user.Id, "other", false),
            entry => AssertOutcome(entry, LogLevel.Warning, user.Id, "other"));
        foreach (string value in sensitiveValues)
        {
            Assert.DoesNotContain(database.Logger.Events.SelectMany(entry => entry.Fields),
                field => field.Value?.ToString()?.Contains(value, StringComparison.Ordinal) == true);
        }
    }

    private static void AssertEvaluation((LogLevel Level, IReadOnlyList<KeyValuePair<string, object?>> Fields) entry, string id, string endpoint, bool allowed)
    {
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(new[]
        {
            "UserId", "Endpoint", "HttpMethod", "Scope", "SelectedOrganisationId", "TargetOrganisationId",
            "PlatformRoleGrant", "PlatformUserGrant", "OrganisationRoleGrant", "OrganisationUserGrant", "Blacklisted", "Allowed", "{OriginalFormat}"
        }, entry.Fields.Select(field => field.Key));
        object?[] expected = [id, endpoint, HttpMethods.Post, AuthorizationScope.Platform, null, null, false, allowed, false, false, false, allowed];
        Assert.Equal(expected, entry.Fields.Take(expected.Length).Select(field => field.Value).ToArray());
    }

    private static void AssertOutcome((LogLevel Level, IReadOnlyList<KeyValuePair<string, object?>> Fields) entry, LogLevel level, string id, string permission)
    {
        Assert.Equal(level, entry.Level);
        Assert.Equal(new[] { "UserId", "RouteClaim", "{OriginalFormat}" }, entry.Fields.Select(x => x.Key));
        Assert.Equal(id, entry.Fields[0].Value);
        Assert.Equal(permission, entry.Fields[1].Value);
    }

    private sealed class AuthorizationDatabase : IAsyncDisposable
    {
        private readonly SqliteTestDatabase _database = new();
        private readonly ServiceProvider _provider;
        private readonly AsyncServiceScope _scope;

        public AuthorizationDatabase()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            _provider = new ServiceCollection().AddLogging().AddNexoraData().AddSharedServices(configuration).ConfigureAuthorization()
                .AddSingleton<ILogger<CustomAuthorizationHandler>>(Logger)
                .AddScoped<NexoraDbContext>(_ => _database.CreateContext()).BuildServiceProvider(validateScopes: true);
            _scope = _provider.CreateAsyncScope();
            Context = _scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        }

        public NexoraDbContext Context { get; }
        public RecordingLogger<CustomAuthorizationHandler> Logger { get; } = new();

        public async Task<ApplicationUser> AddUser()
        {
            long userTypeId = await Context.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync();
            ApplicationUser user = new() { UserName = "reader", UserTypeId = userTypeId };
            Context.Users.Add(user);
            return user;
        }

        public async Task<bool> Authorize(string? userId, string? endpointName, AuthorizationScope? scope, bool authenticated = true, bool hasEndpoint = true, string[]? organisationIds = null, string[]? sensitiveValues = null)
        {
            List<Claim> claims = [];
            if (userId is not null)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));
            }
            foreach (string organisationId in organisationIds ?? [])
            {
                claims.Add(new Claim("organisation_id", organisationId));
            }
            ClaimsPrincipal user = new(new ClaimsIdentity(claims, authenticated ? "test" : null));
            DefaultHttpContext httpContext = new() { User = user };
            if (sensitiveValues is not null)
            {
                httpContext.Request.Method = HttpMethods.Post;
                httpContext.Request.Headers.Authorization = $"Bearer {sensitiveValues[1]}";
                user.AddIdentity(new ClaimsIdentity([new Claim("private", sensitiveValues[0]), new Claim("secret", sensitiveValues[2])]));
            }
            if (hasEndpoint)
            {
                List<object> metadata = [];
                if (endpointName is not null)
                {
                    metadata.Add(new EndpointNameMetadata(endpointName));
                }
                if (scope is AuthorizationScope endpointScope)
                {
                    metadata.Add(new AuthorizationScopeAttribute(endpointScope));
                }
                httpContext.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(metadata), "test endpoint"));
            }
            IHttpContextAccessor accessor = _scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
            accessor.HttpContext = httpContext;
            try
            {
                return (await _scope.ServiceProvider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, httpContext, "Authorization")).Succeeded;
            }
            finally
            {
                accessor.HttpContext = null;
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _scope.DisposeAsync();
            await _provider.DisposeAsync();
            _database.Dispose();
        }
    }
}