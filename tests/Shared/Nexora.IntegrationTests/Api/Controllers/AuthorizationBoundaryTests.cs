using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Caching.Interfaces;
using Nexora.Data.Context;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.SubscriptionManagement;
using Shared.Application.Caching.Policies;
using Xunit;

namespace Nexora.IntegrationTests.Api.Controllers;

public class AuthorizationBoundaryTests
{
    private const string SelectedClaim = "read-test-reports";
    private const string CacheMarker = "authorization-test-role-cache";

    public static TheoryData<string, string> SharedOperations()
    {
        TheoryData<string, string> cases = new();
        string[] operations =
        [
            "add-user-to-role", "add-users-to-role", "remove-user-from-role", "remove-users-from-role",
            "get-role-claims", "update-role-claims", "get-user-claims", "get-all-user-claims",
            "replace-user-claims", "add-user-claims"
        ];
        foreach (string operation in operations)
        {
            cases.Add(operation, "same organisation");
            cases.Add(operation, "other organisation");
            cases.Add(operation, "platform");
            cases.Add(operation, "organisation grant on platform branch");
            cases.Add(operation, "platform grant on organisation branch");
        }

        cases.Add("remove-users-from-role", "dual membership with different selected organisation");
        cases.Add("get-user-claims", "target is only a member elsewhere");
        cases.Add("replace-user-claims", "target is only a member elsewhere");
        cases.Add("add-user-claims", "target is only a member elsewhere");
        cases.Add("add-users-to-role", "no endpoint grant");
        cases.Add("remove-users-from-role", "no endpoint grant");
        cases.Add("update-role-claims", "blacklisted");
        cases.Add("add-user-claims", "blacklisted");
        cases.Add("replace-user-claims", "blacklisted");
        cases.Add("get-user-claims", "malformed organisation query");
        cases.Add("get-all-user-claims", "empty organisation query");
        cases.Add("get-user-claims", "repeated query identifier");
        cases.Add("get-all-user-claims", "conflicting query identifier");
        cases.Add("get-user-claims", "mixed query prefixes");
        cases.Add("get-role-claims", "repeated role query identifier");
        cases.Add("get-role-claims", "missing role query identifier");
        cases.Add("get-all-user-claims", "missing query identifier");
        cases.Add("replace-user-claims", "malformed organisation body");
        cases.Add("add-user-claims", "duplicate JSON identifier");
        cases.Add("replace-user-claims", "duplicate JSON organisation");
        cases.Add("add-user-claims", "empty JSON identifier");
        cases.Add("add-user-to-role", "missing JSON role");
        cases.Add("add-users-to-role", "duplicate JSON role");
        cases.Add("update-role-claims", "inactive target role");
        cases.Add("add-user-to-role", "inactive role type");
        cases.Add("add-users-to-role", "unknown target role");
        cases.Add("remove-user-from-role", "unknown replacement role");
        cases.Add("remove-user-from-role", "mixed replacement roles");
        cases.Add("remove-users-from-role", "mixed replacement roles");
        cases.Add("remove-user-from-role", "same role retry");
        cases.Add("remove-users-from-role", "same role bulk");
        cases.Add("remove-user-from-role", "completed replacement retry");
        cases.Add("remove-user-from-role", "inactive previous role");
        cases.Add("remove-users-from-role", "inactive previous role");
        cases.Add("remove-user-from-role", "inactive replacement role");
        cases.Add("remove-users-from-role", "inactive replacement role");
        cases.Add("remove-user-from-role", "completed inactive replacement retry");
        cases.Add("get-user-claims", "global blacklist on platform");
        cases.Add("get-all-user-claims", "unrelated menu organisation blacklist");
        return cases;
    }

    [Theory]
    [MemberData(nameof(SharedOperations))]
    public async Task SharedOperationEnforcesCallerAndTargetScope(string operation, string scenario)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = RoleClaimsApiTests.CreateApp(database);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser caller = await RoleClaimsApiTests.AddUser(context, "caller");
        ApplicationUser subject = await RoleClaimsApiTests.AddUser(context, "subject");
        ApplicationUser secondSubject = await RoleClaimsApiTests.AddUser(context, "second-subject");
        Organisation first = new() { Name = "First organisation" };
        Organisation second = new() { Name = "Second organisation" };
        ApplicationRole organisationRole = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.MemberCode);
        ApplicationRole organisationReplacement = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.AdminCode);
        ApplicationRole platformRole = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.CustomerCode);
        ApplicationRole platformReplacement = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);

        bool platformBranch = scenario is "platform" or "organisation grant on platform branch"
            or "malformed organisation query" or "empty organisation query" or "malformed organisation body"
            or "global blacklist on platform" or "inactive role type" or "mixed replacement roles" or "same role retry" or "same role bulk"
            or "completed replacement retry" or "completed inactive replacement retry";
        bool platformGrant = (platformBranch && scenario != "organisation grant on platform branch") || scenario == "platform grant on organisation branch";
        bool anotherOrganisation = scenario is "other organisation" or "dual membership with different selected organisation";
        bool foreignSubject = scenario == "target is only a member elsewhere";
        Organisation target = anotherOrganisation ? second : first;
        ApplicationRole previous = platformBranch ? platformRole : organisationRole;
        ApplicationRole replacement = platformBranch ? platformReplacement : organisationReplacement;
        bool replacing = operation.StartsWith("remove-", StringComparison.Ordinal);

        if (scenario is "same role retry" or "same role bulk")
        {
            replacement = previous;
        }
        else if (scenario == "mixed replacement roles")
        {
            replacement = organisationReplacement;
        }
        else if (scenario == "inactive previous role")
        {
            previous.Active = false;
        }
        else if (scenario is "inactive target role" or "inactive replacement role" or "completed inactive replacement retry")
        {
            (replacing ? replacement : previous).Active = false;
        }
        else if (scenario == "inactive role type")
        {
            await context.RoleTypes.Where(x => x.Id == replacement.RoleTypeId).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, false));
        }

        OrganisationMembership callerMembership = new() { Organisation = first, UserId = caller.Id, RoleId = organisationRole.Active ? organisationRole.Id : organisationReplacement.Id };
        context.AddRange(first, second, callerMembership);
        if (scenario == "dual membership with different selected organisation")
        {
            context.OrganisationMemberships.Add(new OrganisationMembership { Organisation = second, UserId = caller.Id, RoleId = organisationRole.Id });
        }

        OrganisationMembership subjectMembership = new() { Organisation = foreignSubject ? second : target, UserId = subject.Id, RoleId = previous.Id };
        if (platformBranch && replacing)
        {
            string assignedRoleId = scenario is "completed replacement retry" or "completed inactive replacement retry" ? replacement.Id : previous.Id;
            context.UserRoles.AddRange(new ApplicationUserRole { UserId = subject.Id, RoleId = assignedRoleId },
                new ApplicationUserRole { UserId = secondSubject.Id, RoleId = previous.Id });
        }
        else if (!platformBranch && operation is not ("add-user-to-role" or "add-users-to-role"))
        {
            context.OrganisationMemberships.Add(subjectMembership);
            if (replacing)
            {
                context.OrganisationMemberships.Add(new OrganisationMembership { Organisation = target, UserId = secondSubject.Id, RoleId = previous.Id });
            }
        }

        if (platformGrant)
        {
            context.UserClaims.Add(new ApplicationUserClaim { UserId = caller.Id, ClaimType = "permission", ClaimValue = operation });
        }
        else if (scenario != "no endpoint grant")
        {
            Permission endpointPermission = new() { Name = operation, ClaimValue = operation, RoleTypeId = organisationRole.RoleTypeId };
            context.OrganisationUserClaims.Add(new OrganisationUserClaim { OrganisationMembership = callerMembership, Permission = endpointPermission });
        }

        Menu menu = new() { Name = "Reports" };
        Permission selected = new() { Name = "Read reports", ClaimValue = SelectedClaim, RoleTypeId = previous.RoleTypeId };
        context.AddRange(selected, new MenuClaim { Menu = menu, ClaimValue = SelectedClaim, RoleTypeId = previous.RoleTypeId });
        if (operation == "get-role-claims")
        {
            if (platformBranch)
            {
                context.RoleClaims.Add(new ApplicationRoleClaim { RoleId = previous.Id, ClaimType = "permission", ClaimValue = SelectedClaim, Active = true });
            }
            else
            {
                context.OrganisationRoleClaims.Add(new OrganisationRoleClaim { Organisation = target, RoleId = previous.Id, Permission = selected });
            }
        }
        if (operation is "get-user-claims" or "get-all-user-claims")
        {
            if (platformBranch)
            {
                context.UserClaims.Add(new ApplicationUserClaim { UserId = subject.Id, ClaimType = "permission", ClaimValue = SelectedClaim });
            }
            else
            {
                context.OrganisationUserClaims.Add(new OrganisationUserClaim { OrganisationMembership = subjectMembership, Permission = selected });
            }
        }
        if (scenario is "blacklisted" or "global blacklist on platform" or "unrelated menu organisation blacklist")
        {
            context.UserClaimBlacklist.Add(new UserClaimBlacklist { UserId = caller.Id, Organisation = scenario == "global blacklist on platform" ? null : first,
                Menu = scenario == "blacklisted" ? menu : new Menu { Name = "Unrelated navigation" }, Claim = operation });
        }

        await context.SaveChangesAsync();
        await RoleClaimsApiTests.Authenticate(app, client, caller, platformBranch && platformGrant ? null : first.Id);

        string? organisationId = platformBranch ? null : target.Id;
        (HttpMethod verb, string route, object? body) = SharedRequest(operation, previous, replacement, subject, secondSubject, organisationId, menu.Id);
        (route, body) = ApplyRequestCase(scenario, route, body, first.Id, second.Id, subject.Id, previous.Id);
        HttpStatusCode expected = scenario switch
        {
            "platform" or "same organisation" or "inactive previous role" or "same role retry" or "completed replacement retry" or "completed inactive replacement retry" => HttpStatusCode.OK,
            "same role bulk" => HttpStatusCode.BadRequest,
            "target is only a member elsewhere" => HttpStatusCode.NotFound,
            _ => HttpStatusCode.Forbidden
        };
        bool noWrite = scenario is "same role retry" or "completed replacement retry" or "completed inactive replacement retry";
        await AssertBoundary(app, database, client, verb, route, body, expected, noWrite);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task CompletedInactiveReplacementRetriesCannotWrite(bool organisationScope, bool restorePreviousRole)
    {
        const string operation = "remove-user-from-role";
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser caller = await RoleClaimsApiTests.AddUser(context, "caller");
        ApplicationUser subject = await RoleClaimsApiTests.AddUser(context, "subject");
        string previousCode = organisationScope ? SeedingConstants.Roles.MemberCode : SeedingConstants.Roles.CustomerCode;
        string replacementCode = organisationScope ? SeedingConstants.Roles.AdminCode : SeedingConstants.Roles.SupportCode;
        ApplicationRole previous = await context.Roles.SingleAsync(x => x.Code == previousCode);
        ApplicationRole replacement = await context.Roles.SingleAsync(x => x.Code == replacementCode);
        replacement.Active = false;
        string? organisationId = null;

        if (organisationScope)
        {
            Organisation organisation = new() { Name = "Retry organisation" };
            organisationId = organisation.Id;
            OrganisationMembership callerMembership = new() { Organisation = organisation, UserId = caller.Id, RoleId = previous.Id };
            Permission permission = new() { Name = operation, ClaimValue = operation, RoleTypeId = previous.RoleTypeId };
            context.AddRange(new OrganisationUserClaim { OrganisationMembership = callerMembership, Permission = permission },
                new OrganisationMembership { Organisation = organisation, UserId = subject.Id, RoleId = replacement.Id });
        }
        else
        {
            context.AddRange(new ApplicationUserClaim { UserId = caller.Id, ClaimType = "permission", ClaimValue = operation },
                new ApplicationUserRole { UserId = subject.Id, RoleId = replacement.Id });
        }

        await context.SaveChangesAsync();

        WriteState? stateBeforeService = null;
        await using WebApplication app = RoleClaimsApiTests.CreateApp(database, async () =>
        {
            // The test host awaits this gate after authorisation and before MVC invokes the service.
            await using NexoraDbContext concurrentContext = database.CreateContext();
            if (restorePreviousRole)
            {
                if (organisationScope)
                {
                    OrganisationMembership membership = await concurrentContext.OrganisationMemberships.SingleAsync(
                        x => x.UserId == subject.Id && x.OrganisationId == organisationId);
                    membership.RoleId = previous.Id;
                }
                else
                {
                    concurrentContext.UserRoles.Add(new ApplicationUserRole { UserId = subject.Id, RoleId = previous.Id });
                }

                await concurrentContext.SaveChangesAsync();
            }

            stateBeforeService = await ReadState(concurrentContext);
        });
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await RoleClaimsApiTests.Authenticate(app, client, caller, organisationId);
        ICacheService cache = app.Services.GetRequiredService<ICacheService>();
        await cache.Set(CacheMarker, "preserved", CachePolicies.Roles);

        using HttpResponseMessage response = await client.PutAsJsonAsync($"/api/roles/{operation}",
            new { UserId = subject.Id, RoleId = previous.Id, NewRoleId = replacement.Id, OrganisationId = organisationId });

        Assert.NotNull(stateBeforeService);
        Assert.Equal(restorePreviousRole ? HttpStatusCode.Conflict : HttpStatusCode.OK, response.StatusCode);
        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(stateBeforeService, await ReadState(reader));
        Assert.Equal("preserved", await cache.GetOrCreate(CacheMarker, _ => ValueTask.FromResult("invalidated"), CachePolicies.Roles));
    }

    [Theory]
    [InlineData("create-role")]
    [InlineData("create-roles")]
    [InlineData("update-role")]
    [InlineData("update-roles")]
    [InlineData("delete-role")]
    [InlineData("delete-roles")]
    [InlineData("toggle-role")]
    [InlineData("toggle-roles")]
    [InlineData("create-menu")]
    [InlineData("update-menu")]
    [InlineData("delete-menu")]
    [InlineData("activation-toggle-menu")]
    public async Task OrganisationGrantCannotMutateSharedAdministration(string operation)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = RoleClaimsApiTests.CreateApp(database);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser caller = await RoleClaimsApiTests.AddUser(context, "caller");
        ApplicationRole organisationRole = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.MemberCode);
        long platformType = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        Organisation organisation = new() { Name = "Organisation" };
        OrganisationMembership membership = new() { Organisation = organisation, UserId = caller.Id, RoleId = organisationRole.Id };
        Permission grant = new() { ClaimValue = operation, Name = operation, RoleTypeId = organisationRole.RoleTypeId };
        ApplicationRole role = new() { Name = "Existing custom role", Code = "CUSTOM_ROLE", RoleTypeId = platformType };
        Menu menu = new() { Name = "Original menu" };
        context.AddRange(new OrganisationUserClaim { OrganisationMembership = membership, Permission = grant }, role, menu);
        await context.SaveChangesAsync();
        await RoleClaimsApiTests.Authenticate(app, client, caller, organisation.Id);

        object create = new { Name = "New custom role", Code = "NEW_CUSTOM", RoleTypeId = platformType };
        object update = new { RoleId = role.Id, Name = "Updated custom role", Code = "UPDATED_CUSTOM", RoleTypeId = platformType };
        (HttpMethod verb, string route, object? body) = operation switch
        {
            "create-role" => (HttpMethod.Post, "/api/roles/create-role", create),
            "create-roles" => (HttpMethod.Post, "/api/roles/create-roles", new { Roles = new[] { create } }),
            "update-role" => (HttpMethod.Put, "/api/roles/update-role", update),
            "update-roles" => (HttpMethod.Put, "/api/roles/update-roles", new { Roles = new[] { update } }),
            "delete-role" => (HttpMethod.Delete, $"/api/roles/delete-role?roleId={role.Id}", null),
            "delete-roles" => (HttpMethod.Delete, "/api/roles/delete-roles", new { RoleIds = new[] { role.Id } }),
            "toggle-role" => (HttpMethod.Patch, "/api/roles/toggle-role", new { RoleId = role.Id }),
            "toggle-roles" => (HttpMethod.Patch, "/api/roles/toggle-roles", new { RoleIds = new[] { role.Id } }),
            "create-menu" => (HttpMethod.Post, "/api/menus/add-menu", new { Name = "New menu" }),
            "update-menu" => (HttpMethod.Put, $"/api/menus/update-menu?menuId={menu.Id}", new { Name = "Updated menu" }),
            "delete-menu" => (HttpMethod.Delete, $"/api/menus/delete-menu?menuId={menu.Id}", null),
            "activation-toggle-menu" => (HttpMethod.Patch, $"/api/menus/activation-toggle-menu?menuId={menu.Id}", null),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        await AssertBoundary(app, database, client, verb, route, body, HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("all-roles", "/api/roles/all-roles", "code", "SUPPORT", true)]
    [InlineData("all-roles", "/api/roles/all-roles", "code", "SUPPORT", false)]
    [InlineData("get-all-permissions", "/api/claims/get-all-permissions", "claimValue", "platform-catalogue-entry", true)]
    [InlineData("get-all-permissions", "/api/claims/get-all-permissions", "claimValue", "platform-catalogue-entry", false)]
    public async Task PlatformCatalogueRequiresPlatformGrantForOrganisationMember(string operation, string path, string field, string platformValue, bool roleGrant)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = RoleClaimsApiTests.CreateApp(database);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser caller = await RoleClaimsApiTests.AddUser(context, "caller");
        ApplicationRole role = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.MemberCode);
        long platformType = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        Organisation organisation = new() { Name = "Organisation" };
        OrganisationMembership membership = new() { Organisation = organisation, UserId = caller.Id, RoleId = role.Id };
        Permission grant = new() { ClaimValue = operation, Name = operation, RoleTypeId = role.RoleTypeId };
        context.AddRange(new OrganisationUserClaim { OrganisationMembership = membership, Permission = grant },
            new Permission { Name = "Platform catalogue entry", ClaimValue = "platform-catalogue-entry", RoleTypeId = platformType });
        await context.SaveChangesAsync();
        await RoleClaimsApiTests.Authenticate(app, client, caller, organisation.Id);
        using HttpResponseMessage denied = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        if (roleGrant)
        {
            ApplicationRole platformRole = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
            context.UserRoles.Add(new ApplicationUserRole { UserId = caller.Id, RoleId = platformRole.Id });
            context.RoleClaims.Add(new ApplicationRoleClaim { RoleId = platformRole.Id, ClaimType = "permission", ClaimValue = operation, Active = true });
        }
        else
        {
            context.UserClaims.Add(new ApplicationUserClaim { UserId = caller.Id, ClaimType = "permission", ClaimValue = operation });
        }

        await context.SaveChangesAsync();
        using HttpResponseMessage response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Contains(document.RootElement.GetProperty("data").EnumerateArray(), x => x.GetProperty(field).GetString() == platformValue);
    }

    private static (HttpMethod Verb, string Path, object? Body) SharedRequest(string operation, ApplicationRole previous, ApplicationRole replacement,
        ApplicationUser subject, ApplicationUser secondSubject, string? organisationId, string menuId)
    {
        string scope = organisationId is null ? string.Empty : $"&organisationId={organisationId}";
        object[] menus = [new { MenuId = menuId, Claims = new[] { SelectedClaim } }];
        string[] users = [subject.Id, secondSubject.Id];
        return operation switch
        {
            "add-user-to-role" => (HttpMethod.Post, "/api/roles/add-user-to-role", new { UserId = subject.Id, RoleId = replacement.Id, OrganisationId = organisationId }),
            "add-users-to-role" => (HttpMethod.Post, "/api/roles/add-users-to-role", new { UserIds = users, RoleId = replacement.Id, OrganisationId = organisationId }),
            "remove-user-from-role" => (HttpMethod.Put, "/api/roles/remove-user-from-role", new { UserId = subject.Id, RoleId = previous.Id, NewRoleId = replacement.Id, OrganisationId = organisationId }),
            "remove-users-from-role" => (HttpMethod.Put, "/api/roles/remove-users-from-role", new { UserIds = users, RoleId = previous.Id, NewRoleId = replacement.Id, OrganisationId = organisationId }),
            "get-role-claims" => (HttpMethod.Get, $"/api/claims/get-role-claims?roleId={previous.Id}{scope}", null),
            "update-role-claims" => (HttpMethod.Patch, "/api/claims/update-role-claims", new { RoleId = previous.Id, previous.RoleTypeId, OrganisationId = organisationId, Menus = menus }),
            "get-user-claims" => (HttpMethod.Get, $"/api/claims/get-user-claims?userId={subject.Id}&roleTypeId={previous.RoleTypeId}{scope}", null),
            "get-all-user-claims" => (HttpMethod.Get, $"/api/claims/get-all-user-claims?userId={subject.Id}{scope}", null),
            "replace-user-claims" => (HttpMethod.Put, "/api/claims/replace-user-claims", new { UserId = subject.Id, OrganisationId = organisationId, Menus = menus }),
            "add-user-claims" => (HttpMethod.Patch, "/api/claims/add-user-claims", new { UserId = subject.Id, OrganisationId = organisationId, Menus = menus }),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
    }

    private static (string Route, object? Body) ApplyRequestCase(string scenario, string route, object? body, string organisationId, string otherOrganisationId, string userId, string roleId)
    {
        switch (scenario)
        {
            case "malformed organisation query":
                return (route + "&organisationId=not-a-guid", body);
            case "empty organisation query":
                return (route + "&organisationId=", body);
            case "repeated query identifier":
                return (route + $"&UserId={userId}", body);
            case "conflicting query identifier":
                return (route + $"&userId={Guid.NewGuid():D}", body);
            case "mixed query prefixes":
                return (route.Replace("organisationId=", "request.OrganisationId=", StringComparison.Ordinal), body);
            case "repeated role query identifier":
                return (route + $"&RoleId={roleId}", body);
            case "missing role query identifier":
                return (route.Replace($"roleId={roleId}&", string.Empty, StringComparison.Ordinal), body);
            case "missing query identifier":
                return (route.Replace($"userId={userId}&", string.Empty, StringComparison.Ordinal), body);
            case "malformed organisation body":
                return (route, new { UserId = userId, OrganisationId = "not-a-guid", Menus = Array.Empty<object>() });
            case "duplicate JSON identifier":
                return (route, $$"""{"userId":"{{userId}}","UserId":"{{userId}}","organisationId":"{{organisationId}}","menus":[]}""");
            case "duplicate JSON organisation":
                return (route, $$"""{"userId":"{{userId}}","organisationId":"{{organisationId}}","OrganisationId":"{{otherOrganisationId}}","menus":[]}""");
            case "empty JSON identifier":
                return (route, new { UserId = "", OrganisationId = organisationId, Menus = Array.Empty<object>() });
            case "missing JSON role":
                return (route, new { UserId = userId, OrganisationId = organisationId });
            case "duplicate JSON role":
                return (route, $$"""{"roleId":"{{roleId}}","RoleId":"{{roleId}}","organisationId":"{{organisationId}}","userIds":["{{userId}}"]}""");
            case "unknown target role":
                return (route, new { RoleId = Guid.NewGuid(), OrganisationId = organisationId, UserIds = new[] { userId } });
            case "unknown replacement role":
                return (route, new { RoleId = roleId, NewRoleId = Guid.NewGuid(), OrganisationId = organisationId, UserId = userId });
            default:
                return (route, body);
        }
    }

    private static async Task AssertBoundary(WebApplication app, SqliteTestDatabase database, HttpClient client, HttpMethod verb, string path, object? body, HttpStatusCode expected, bool noWrite = false)
    {
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        await cache.Set(CacheMarker, "preserved", CachePolicies.Roles);
        await using NexoraDbContext context = database.CreateContext();
        WriteState before = await ReadState(context);

        using HttpRequestMessage request = new(verb, path);
        if (body is not null)
        {
            request.Content = body is string json ? new StringContent(json, System.Text.Encoding.UTF8, "application/json") : JsonContent.Create(body);
        }
        using HttpResponseMessage response = await client.SendAsync(request);
        WriteState after = await ReadState(context);
        string cached = await cache.GetOrCreate(CacheMarker, _ => ValueTask.FromResult("invalidated"), CachePolicies.Roles);
        if ((int)expected < 400)
        {
            Assert.Equal(expected, response.StatusCode);
            if (verb == HttpMethod.Get)
            {
                Assert.Equal(before, after);
                Assert.Contains(SelectedClaim, await response.Content.ReadAsStringAsync());
            }
            else if (noWrite)
            {
                Assert.Equal(before, after);
                Assert.Equal("preserved", cached);
            }
            else
            {
                Assert.NotEqual(before, after);
            }
            return;
        }

        string[] changed = before.ChangedFields(after).ToArray();
        Assert.True(response.StatusCode == expected && changed.Length == 0 && cached == "preserved",
            $"Expected {(int)expected}; actual {(int)response.StatusCode}; changed data: {string.Join(", ", changed)}; role cache: {cached}.");
    }

    private static async Task<WriteState> ReadState(NexoraDbContext context) => new(
        await ReadRows(context.Roles.Select(x => x.Id + ":" + x.Name + ":" + x.Code + ":" + x.Active)),
        await ReadRows(context.UserRoles.Select(x => x.UserId + ":" + x.RoleId + ":" + x.Active)),
        await ReadRows(context.OrganisationMemberships.Select(x => x.Id + ":" + x.UserId + ":" + x.OrganisationId + ":" + x.RoleId + ":" + x.Active)),
        await ReadRows(context.RoleClaims.Select(x => x.RoleId + ":" + x.ClaimValue + ":" + x.Active)),
        await ReadRows(context.UserClaims.Select(x => x.UserId + ":" + x.ClaimValue + ":" + x.Active)),
        await ReadRows(context.OrganisationRoleClaims.Select(x => x.Id + ":" + x.Active)),
        await ReadRows(context.OrganisationUserClaims.Select(x => x.Id + ":" + x.Active)),
        await ReadRows(context.UserClaimBlacklist.Select(x => x.Id + ":" + x.Active)),
        await ReadRows(context.Menus.Select(x => x.Id + ":" + x.Name + ":" + x.Active)),
        await context.AuditTrails.CountAsync());

    private static async Task<string> ReadRows(IQueryable<string> query) =>
        string.Join("|", (await query.ToListAsync()).Order(StringComparer.Ordinal));

    private sealed record WriteState(string Roles, string UserRoles, string Memberships, string RoleClaims, string UserClaims,
        string OrganisationRoleClaims, string OrganisationUserClaims, string Blacklist, string Menus, int Audits)
    {
        public IEnumerable<string> ChangedFields(WriteState after)
        {
            if (Roles != after.Roles) yield return nameof(Roles);
            if (UserRoles != after.UserRoles) yield return nameof(UserRoles);
            if (Memberships != after.Memberships) yield return nameof(Memberships);
            if (RoleClaims != after.RoleClaims) yield return nameof(RoleClaims);
            if (UserClaims != after.UserClaims) yield return nameof(UserClaims);
            if (OrganisationRoleClaims != after.OrganisationRoleClaims) yield return nameof(OrganisationRoleClaims);
            if (OrganisationUserClaims != after.OrganisationUserClaims) yield return nameof(OrganisationUserClaims);
            if (Blacklist != after.Blacklist) yield return nameof(Blacklist);
            if (Menus != after.Menus) yield return nameof(Menus);
            if (Audits != after.Audits) yield return nameof(Audits);
        }
    }
}