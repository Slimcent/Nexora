using Microsoft.Extensions.Configuration;
using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using System.Net;
using System.Security.Claims;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.SubscriptionManagement;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Nexora.Models.Results;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Nexora.Models.Dtos.Requests;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Api.Controllers;
using Nexora.Api.Documentation.Attributes;
using Nexora.Api.Documentation.Definitions;
using Nexora.Api.Documentation.Models;
using Nexora.Api.Extensions;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.Data.SeedData;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Shared.Application.Interfaces;
using Xunit;

namespace Nexora.IntegrationTests.Api.Controllers;

public class ClaimsControllerTests
{
    private static readonly (string Verb, string Path, string Name)[] ExpectedOperations =
    [
        ("POST", "/api/organisation-invitation/create-invitation", "create-invitation"),
        ("POST", "/api/organisation-invitation/create-invitations", "create-invitations"),
        ("GET", "/api/organisation-invitation/get-invitation", "get-invitation"),
        ("GET", "/api/organisation-invitation/get-invitations", "get-invitations"),
        ("GET", "/api/organisation-invitation/get-my-invitations", "get-my-invitations"),
        ("GET", "/api/organisation-invitation/get-user-invitations", "get-user-invitations"),
        ("POST", "/api/organisation-invitation/validate-invitation", "validate-invitation"),
        ("POST", "/api/organisation-invitation/accept-invitation", "accept-invitation"),
        ("POST", "/api/organisation-invitation/decline-invitation", "decline-invitation"),
        ("PATCH", "/api/organisation-invitation/revoke-invitation", "revoke-invitation"),
        ("PATCH", "/api/organisation-invitation/resend-invitation", "resend-invitation"),
        ("GET", "/api/organisation-invitation/get-invitation-statistics", "get-invitation-statistics"),
        ("GET", "/api/organisation-invitation/get-organisation-invitations", "get-organisation-invitations"),
        ("GET", "/api/claims/get-role-claims", "get-role-claims"),
        ("PATCH", "/api/claims/update-role-claims", "update-role-claims"),
        ("GET", "/api/claims/get-user-claims", "get-user-claims"),
        ("GET", "/api/claims/get-all-user-claims", "get-all-user-claims"),
        ("PUT", "/api/claims/replace-user-claims", "replace-user-claims"),
        ("PATCH", "/api/claims/add-user-claims", "add-user-claims"),
        ("GET", "/api/claims/get-all-claims", "get-all-claims"),
        ("GET", "/api/claims/get-all-permissions", "get-all-permissions"),
        ("GET", "/api/claims/get-route-names", "get-route-names"),
        ("POST", "/api/claims/blacklist-organisation-claims", "blacklist-organisation-claims"),
        ("DELETE", "/api/claims/remove-organisation-claims-blacklist", "remove-organisation-claims-blacklist"),
        ("POST", "/api/menus/add-menu", "create-menu"),
        ("PUT", "/api/menus/update-menu", "update-menu"),
        ("PATCH", "/api/menus/activation-toggle-menu", "activation-toggle-menu"),
        ("GET", "/api/menus/get-menu", "get-menu"),
        ("GET", "/api/organisation/get-my-organisations", "get-my-organisations"),
        ("GET", "/api/organisation/get-organisations", "get-organisations"),
        ("GET", "/api/organisation/get-organisation-members", "get-organisation-members"),
        ("GET", "/api/organisation/get-organisation-member", "get-organisation-member"),
        ("PATCH", "/api/organisation/toggle-organisation-member-status", "toggle-organisation-member-status"),
        ("PATCH", "/api/organisation/leave-organisation", "leave-organisation"),
        ("POST", "/api/staff/create-staffs", "create-staffs"),
        ("GET", "/api/staff/get-staffs", "get-staffs"),
        ("GET", "/api/staff/get-staff-statistics", "get-staff-statistics"),
        ("GET", "/api/user/get-users", "get-users"),
        ("GET", "/api/user/get-user", "get-user"),
        ("GET", "/api/user/get-user-statistics", "get-user-statistics"),
        ("PATCH", "/api/user/toggle-user-status", "toggle-user-status"),
        ("PATCH", "/api/user/toggle-users-status", "toggle-users-status"),
        ("PATCH", "/api/user/unlock-user", "unlock-user"),
        ("PATCH", "/api/user/unlock-users", "unlock-users"),
        ("GET", "/api/organisation/get-organisation-statistics", "get-organisation-statistics"),
        ("GET", "/api/organisation/get-user-organisations", "get-user-organisations"),
        ("PATCH", "/api/organisation/select-organisation", "select-organisation"),
        ("DELETE", "/api/menus/delete-menu", "delete-menu"),
        ("POST", "/api/menus/add-menu-claim", "add-claims-to-menu"),
        ("DELETE", "/api/menus/delete-menu-claim", "delete-menu-claim"),
        ("PATCH", "/api/menus/activation-toggle-menu-claim", "activation-toggle-menu-claim"),
        ("GET", "/api/menus/get-paged-menu-claims", "get-paged-menu-claims"),
        ("GET", "/api/menus/get-menu-claims", "get-menu-claims"),
        ("GET", "/api/menus/get-all-menus", "get-all-menus"),
        ("GET", "/api/menus/get-menus-with-claims", "get-menus-with-claims"),
        ("POST", "/api/roles/create-role", "create-role"),
        ("POST", "/api/roles/create-roles", "create-roles"),
        ("PUT", "/api/roles/update-role", "update-role"),
        ("PUT", "/api/roles/update-roles", "update-roles"),
        ("DELETE", "/api/roles/delete-role", "delete-role"),
        ("DELETE", "/api/roles/delete-roles", "delete-roles"),
        ("PATCH", "/api/roles/toggle-role", "toggle-role"),
        ("PATCH", "/api/roles/toggle-roles", "toggle-roles"),
        ("POST", "/api/roles/add-user-to-role", "add-user-to-role"),
        ("POST", "/api/roles/add-users-to-role", "add-users-to-role"),
        ("PUT", "/api/roles/remove-user-from-role", "remove-user-from-role"),
        ("PUT", "/api/roles/remove-users-from-role", "remove-users-from-role"),
        ("GET", "/api/roles/get-role-by-user-id", "get-role-by-user-id"),
        ("GET", "/api/roles/get-user-roles", "get-user-roles"),
        ("GET", "/api/roles/all-roles", "all-roles"),
        ("GET", "/api/roles/get-roles-page", "get-roles-page"),
        ("POST", "/api/staff/create-staff", "create-staff"),
        ("PATCH", "/api/staff/update-staff", "update-staff"),
        ("PATCH", "/api/organisation/update-organisation", "update-organisation"),
        ("PATCH", "/api/staff/toggle-staff-status", "toggle-staff-status"),
        ("PATCH", "/api/organisation/toggle-organisation-status", "toggle-organisation-status"),
        ("GET", "/api/staff/get-staff", "get-staff"),
        ("GET", "/api/organisation/get-organisation", "get-organisation"),
        ("POST", "/api/organisation/create-organisation", "create-organisation"),
        ("POST", "/api/auth/login", "login"),
        ("POST", "/api/auth/refresh-token", "refresh-token"),
        ("POST", "/api/auth/logout", "logout"),
        ("POST", "/api/auth/logout-all", "logout-all"),
        ("POST", "/api/auth/verify-user", "verify-user"),
        ("POST", "/api/auth/request-password-reset", "request-password-reset"),
        ("POST", "/api/auth/reset-password", "reset-password"),
        ("POST", "/api/auth/change-password", "change-password"),
        ("PATCH", "/api/auth/update-recovery-email", "update-recovery-email"),
        ("POST", "/api/auth/request-change-email", "request-change-email"),
        ("PATCH", "/api/auth/change-email", "change-email"),
        ("GET", "/api/audit-trails/get-audit-trails", "get-audit-trails"),
    ];
    [Fact]
    public async Task NamedRoutesUseTheRegisteredOpenApiDefinitionsAndAdministrativePolicy()
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = CreateApp(database);
        await app.StartAsync();

        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage swaggerResponse = await client.GetAsync("/openapi/v1.json");
        swaggerResponse.EnsureSuccessStatusCode();
        using JsonDocument swagger = JsonDocument.Parse(await swaggerResponse.Content.ReadAsStringAsync());
        Dictionary<string, string> documentationKeys = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(x => x.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>() is not null)
            .ToDictionary(x => x.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName!,
                x => Assert.IsType<ApiDocumentationAttribute>(x.Metadata.GetMetadata<ApiDocumentationAttribute>()).Key);
        Assert.Equal(ExpectedOperations.Length, documentationKeys.Count);
        foreach (Endpoint endpoint in app.Services.GetRequiredService<EndpointDataSource>().Endpoints)
        {
            if (endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>() is { } action
                && endpoint.Metadata.GetMetadata<IEndpointNameMetadata>() is { EndpointName: string name })
            {
                HttpMethodAttribute route = Assert.Single(action.MethodInfo.GetCustomAttributes<HttpMethodAttribute>(), x => x.Name == name);
                Assert.Equal(ExpectedOperations.Single(x => x.Name == name).Path.Split('/')[^1], route.Template);
            }
        }
        Assert.Equal(documentationKeys.Values.Order(), ApiDocumentationRegistry.Operations.Keys.Order());

        List<(string Verb, string Path, string Name)> operations = [];
        List<string> operationIds = [];
        foreach (JsonProperty path in swagger.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (JsonProperty verb in path.Value.EnumerateObject())
            {
                JsonElement operation = verb.Value;
                string id = operation.GetProperty("operationId").GetString()!;
                operations.Add((verb.Name.ToUpperInvariant(), path.Name, id));
                operationIds.Add(id);
                ApiOperationDocumentation documentation = ApiDocumentationRegistry.Operations[documentationKeys[id]];
                Assert.Equal(documentation.Summary, operation.GetProperty("summary").GetString());
                Assert.Equal(documentation.Description, operation.GetProperty("description").GetString());

                JsonElement responses = operation.GetProperty("responses");
                Assert.Equal(documentation.Responses.Keys.Append("500").Order(), responses.EnumerateObject().Select(x => x.Name).Order());
                foreach ((string status, ApiResponseDocumentation response) in documentation.Responses)
                {
                    JsonElement documentedResponse = responses.GetProperty(status);
                    Assert.Equal(response.Description, documentedResponse.GetProperty("description").GetString());
                    string contentType = status.StartsWith('2') ? "application/json" : "application/problem+json";
                    Assert.True(documentedResponse.GetProperty("content").GetProperty(contentType).TryGetProperty("schema", out _));
                }

                bool writes = verb.Name is "post" or "put" or "patch" or "delete";
                IEnumerable<JsonElement> parameters = operation.TryGetProperty("parameters", out JsonElement parameterList)
                    ? parameterList.EnumerateArray() : Enumerable.Empty<JsonElement>();
                Assert.Equal(writes ? 4 : 0, parameters.Count(x => x.GetProperty("name").GetString()!.StartsWith("X-Device-", StringComparison.Ordinal)));

            }
        }

        Assert.Equal(ExpectedOperations.OrderBy(x => x.Path, StringComparer.Ordinal), operations.OrderBy(x => x.Path, StringComparer.Ordinal));
        Assert.Equal(ExpectedOperations.Length, operationIds.Count);
        Assert.Equal(ExpectedOperations.Length, operationIds.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        string[] registeredNames = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Select(x => x.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName).OfType<string>().ToArray();
        Assert.Equal(registeredNames.Length, registeredNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        string[] unclassifiedRoutes =
        [
            // User role and claim operations support both Platform and Organisation data.
            "add-user-to-role", "add-users-to-role", "remove-user-from-role", "remove-users-from-role",
            "get-role-by-user-id", "get-user-roles", "get-user-claims", "get-all-user-claims",
            "replace-user-claims", "add-user-claims", "blacklist-organisation-claims", "remove-organisation-claims-blacklist",
            "get-my-organisations", "get-user-organisations", "select-organisation",
            "create-organisation", "login", "refresh-token", "logout", "logout-all",
            "verify-user", "request-password-reset", "reset-password", "change-password", "update-recovery-email",
            "request-change-email", "change-email",
            "get-my-invitations", "validate-invitation", "accept-invitation", "decline-invitation"
        ];
        string[] permissionCodes = GetPermissionCodes().ToArray();
        Assert.Equal(documentationKeys.Keys.Order(StringComparer.Ordinal),
            permissionCodes.Concat(unclassifiedRoutes).Order(StringComparer.Ordinal));

        string[] names = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Select(x => x.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName).OfType<string>()
            .Where(x => operationIds.Contains(x)).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        Assert.Equal(operationIds.Order(StringComparer.OrdinalIgnoreCase), names);
        await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
        {
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IMenuService>());
        }

        int protectedCount = 0;
        foreach ((string verb, string path, string name) in ExpectedOperations)
        {
            Endpoint endpoint = Assert.Single(app.Services.GetRequiredService<EndpointDataSource>().Endpoints,
                x => x.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == name);
            IReadOnlyList<IAuthorizeData> authorization = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
            if (name is OrganisationController.CreateOrganisationEndpoint or "login" or "refresh-token" or "verify-user" or "request-password-reset" or "reset-password"
                or "validate-invitation" or "accept-invitation" or "decline-invitation")
            {
                Assert.NotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
                Assert.Empty(authorization);
                continue;
            }

            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
            bool selfService = name is "logout" or "logout-all" or "change-password" or "update-recovery-email" or "request-change-email" or "change-email"
                or "get-my-organisations" or "select-organisation" or "get-my-invitations";
            Assert.Equal(selfService ? null : "Authorization", Assert.Single(authorization).Policy);
            protectedCount++;
            using HttpRequestMessage anonymous = new(new HttpMethod(verb), path);
            using HttpResponseMessage rejected = await client.SendAsync(anonymous);
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        }
        Assert.Equal(82, protectedCount);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid-test-token");
        using HttpResponseMessage invalidToken = await client.GetAsync("/api/claims/get-route-names");
        Assert.Equal(HttpStatusCode.Unauthorized, invalidToken.StatusCode);

        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser reader = await AddUser(context, userTypeCode: SeedingConstants.UserTypes.StaffCode);
        await Authenticate(app, client, reader);
        using HttpResponseMessage noGrant = await client.GetAsync("/api/claims/get-route-names");
        Assert.Equal(HttpStatusCode.Forbidden, noGrant.StatusCode);

        context.UserClaims.AddRange(operations.Select(x => new ApplicationUserClaim
        {
            UserId = reader.Id, ClaimType = "permission", ClaimValue = x.Name
        }));
        await context.SaveChangesAsync();

        using HttpResponseMessage discovered = await client.GetAsync("/api/claims/get-route-names");
        discovered.EnsureSuccessStatusCode();
        using JsonDocument discoveredJson = JsonDocument.Parse(await discovered.Content.ReadAsStringAsync());
        Assert.Equal(operationIds.Order(StringComparer.OrdinalIgnoreCase), discoveredJson.RootElement.GetProperty("data").EnumerateArray().Select(x => x.GetProperty("name").GetString()));

        using HttpResponseMessage roles = await client.GetAsync("/api/roles/get-roles-page?pageSize=1&orderBy=code&descending=true");
        roles.EnsureSuccessStatusCode();
        using JsonDocument rolesJson = JsonDocument.Parse(await roles.Content.ReadAsStringAsync());
        Assert.Single(rolesJson.RootElement.GetProperty("data").GetProperty("items").EnumerateArray());
        Assert.True(rolesJson.RootElement.GetProperty("data").GetProperty("hasNextPage").GetBoolean());

        using HttpResponseMessage permissions = await client.GetAsync("/api/claims/get-all-permissions");
        Assert.Equal(HttpStatusCode.OK, permissions.StatusCode);
        using HttpResponseMessage menus = await client.GetAsync("/api/claims/get-all-claims");
        Assert.Equal(HttpStatusCode.OK, menus.StatusCode);
        using HttpResponseMessage invalidMenu = await client.PostAsJsonAsync("/api/menus/add-menu", new { Name = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, invalidMenu.StatusCode);
        Assert.Contains("Provide a menu name.", await invalidMenu.Content.ReadAsStringAsync());
        using HttpResponseMessage invalidClaims = await client.PostAsJsonAsync("/api/menus/add-menu-claim", new
        {
            MenuId = Guid.NewGuid().ToString(), RoleTypeId = 1, Claims = new[] { " sample ", "SAMPLE" }
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidClaims.StatusCode);
        Assert.Contains("Claim values must be unique.", await invalidClaims.Content.ReadAsStringAsync());
        using HttpResponseMessage invalidPaging = await client.GetAsync("/api/menus/get-all-menus?pageSize=0");
        Assert.Equal(HttpStatusCode.BadRequest, invalidPaging.StatusCode);
        using HttpResponseMessage invalidMenuId = await client.GetAsync("/api/menus/get-menu?menuId=bad");
        Assert.Equal(HttpStatusCode.BadRequest, invalidMenuId.StatusCode);
        using HttpResponseMessage createdMenu = await client.PostAsJsonAsync("/api/menus/add-menu", new { Name = " Operations " });
        Assert.Equal(HttpStatusCode.Created, createdMenu.StatusCode);
        using JsonDocument createdMenuJson = JsonDocument.Parse(await createdMenu.Content.ReadAsStringAsync());
        Assert.Equal("Operations", createdMenuJson.RootElement.GetProperty("data").GetProperty("name").GetString());

        using HttpResponseMessage reserved = await client.PostAsJsonAsync("/api/roles/create-role", new CreateRoleRequest
        {
            Name = SeedingConstants.Roles.SuperAdminName, Code = SeedingConstants.Roles.SuperAdminCode, RoleTypeId = 1
        });
        Assert.Equal(HttpStatusCode.Forbidden, reserved.StatusCode);
    }
    [Fact]
    public async Task EachControllerActionDelegatesTheDeclaredRequestToTheMatchingServiceMethod()
    {
        IRoleClaimService service = DispatchProxy.Create<IRoleClaimService, ServiceProbe>();
        ServiceProbe probe = (ServiceProbe)(object)service;
        ControllerBase[] controllers = [new RolesController(service), new ClaimsController(service)];
        int checkedActions = 0;
        foreach (ControllerBase controller in controllers)
        {
            controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
            foreach (MethodInfo method in controller.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                HttpMethodAttribute route = method.GetCustomAttributes<HttpMethodAttribute>().Single();
                Assert.NotNull(route.Name);
                Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", route.Name);
                Assert.Equal(route.Name, route.Template);
                ParameterInfo? parameter = method.GetParameters().SingleOrDefault();
                object? request = null;
                if (parameter is not null)
                {
                    bool fromQuery = route.HttpMethods.Contains("GET") || route.Name == "delete-role";
                    Assert.True(fromQuery ? parameter.IsDefined(typeof(FromQueryAttribute)) : parameter.IsDefined(typeof(FromBodyAttribute)));
                    request = Activator.CreateInstance(parameter.ParameterType);
                }

                Task<IActionResult> action = (Task<IActionResult>)method.Invoke(controller, parameter is null ? [] : [request])!;
                Assert.IsType<OkObjectResult>(await action);
                string expected = method.Name switch
                {
                    "GetAllClaimsForUser" => "GetAllClaims",
                    "ReplaceUserClaims" or "AddUserClaims" => "UpdateUserClaims",
                    _ => method.Name
                };
                Assert.Equal(expected, probe.Method?.Name);
                Assert.Equal(parameter?.ParameterType, probe.Method!.GetParameters().SingleOrDefault()?.ParameterType);
                Assert.Same(request, probe.Request);
                checkedActions++;
            }
        }

        Assert.Equal(27, checkedActions);
    }

    [Fact]
    public void PermissionCodesAreUniqueAcrossRoleTypes()
    {
        string[] codes = GetPermissionCodes().ToArray();
        Assert.Equal(codes.Length, codes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void PermissionCodesUseLowercaseKebabCase()
    {
        Assert.All(GetPermissionCodes(), code => Assert.Matches("^[a-z0-9]+(?:-[a-z0-9]+)*$", code));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task MenuWritesRequireSeededPermissionAndRespectMenuScopedBlacklist(bool claimWrite, bool roleGrant)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = CreateApp(database);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser user = await AddUser(context, userTypeCode: SeedingConstants.UserTypes.StaffCode);
        ApplicationRole role = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
        Menu menu = new() { Name = "Existing menu" };
        context.Menus.Add(menu);
        string previousName = claimWrite ? "add-menu-claim" : "add-menu";
        string currentName = claimWrite ? "add-claims-to-menu" : "create-menu";
        context.UserClaims.Add(new ApplicationUserClaim { UserId = user.Id, ClaimType = "permission", ClaimValue = previousName });
        await context.SaveChangesAsync();
        await Authenticate(app, client, user);

        string path = $"/api/menus/{previousName}";
        object request = claimWrite
            ? new { MenuId = menu.Id, role.RoleTypeId, Claims = new[] { "sample" } }
            : new { Name = "New menu" };
        using HttpResponseMessage legacyClaim = await client.PostAsJsonAsync(path, request);
        Assert.Equal(HttpStatusCode.Forbidden, legacyClaim.StatusCode);

        if (roleGrant)
        {
            context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, RoleId = role.Id, Active = true });
            context.RoleClaims.Add(new ApplicationRoleClaim { RoleId = role.Id, ClaimType = "permission", ClaimValue = currentName, Active = true });
        }
        else
        {
            context.UserClaims.Add(new ApplicationUserClaim { UserId = user.Id, ClaimType = "permission", ClaimValue = currentName });
        }
        await context.SaveChangesAsync();
        using HttpResponseMessage permitted = await client.PostAsJsonAsync(path, request);
        Assert.Equal(claimWrite ? HttpStatusCode.OK : HttpStatusCode.Created, permitted.StatusCode);

        context.UserClaimBlacklist.Add(new UserClaimBlacklist { UserId = user.Id, MenuId = menu.Id, Claim = currentName });
        await context.SaveChangesAsync();
        using HttpResponseMessage excluded = await client.PostAsJsonAsync(path, request);
        Assert.Equal(HttpStatusCode.Forbidden, excluded.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrganisationRoleAndDirectClaimsEachAuthoriseTheRealEndpoint(bool roleGrant)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = CreateApp(database);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser user = await AddUser(context);
        long roleTypeId = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.OrganisationCode).Select(x => x.Id).SingleAsync();
        ApplicationRole role = new() { Name = "Claims reader", NormalizedName = "CLAIMS READER", Code = "CLAIMS_READER", RoleTypeId = roleTypeId };
        Organisation organisation = new() { Name = "Reports" };
        OrganisationMembership membership = new() { UserId = user.Id, Organisation = organisation, IsCurrent = true };
        const string claim = "get-user-claims";
        context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, Role = role, OrganisationMembership = membership });
        if (roleGrant)
        {
            context.RoleClaims.Add(new ApplicationRoleClaim { Role = role, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = claim, Active = true });
        }
        else
        {
            context.UserClaims.Add(new ApplicationUserClaim { UserId = user.Id, OrganisationMembership = membership, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = claim });
        }
        await context.SaveChangesAsync();
        await Authenticate(app, client, user, organisation.Id);
        string path = $"/api/claims/get-user-claims?userId={user.Id}&roleTypeId={role.RoleTypeId}&organisationId={organisation.Id}";
        using HttpResponseMessage permitted = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, permitted.StatusCode);

        context.UserClaimBlacklist.Add(new UserClaimBlacklist
        {
            UserId = user.Id, OrganisationId = organisation.Id, Menu = new Menu { Name = "Unrelated navigation" }, Claim = claim
        });
        await context.SaveChangesAsync();
        using HttpResponseMessage excluded = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, excluded.StatusCode);
    }

    [Theory]
    [InlineData(nameof(MenuController.AddMenu), "add-menu", "create-menu")]
    [InlineData(nameof(MenuController.AddMenuClaim), "add-menu-claim", "add-claims-to-menu")]
    public async Task MenuClaimsMatchEndpointMetadataAndPersistedSeeds(string action, string route, string claim)
    {
        string permission = action == nameof(MenuController.AddMenu)
            ? "create-menu" : "add-claims-to-menu";
        Assert.Equal(claim, permission);

        MethodInfo method = typeof(MenuController).GetMethod(action)!;
        HttpPostAttribute endpoint = Assert.Single(method.GetCustomAttributes<HttpPostAttribute>());
        Assert.Equal(route, endpoint.Template);
        Assert.Equal(permission, endpoint.Name);
        Assert.Equal("Authorization", Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);

        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await SeedApplicationData.EnsurePopulated(context);

        Assert.Contains(claim, SeedingConstants.Administration.PermissionCodes);
        Assert.True(await context.RoleClaims.AnyAsync(x => x.Active && x.ClaimValue == claim
            && x.ClaimType == SeedingConstants.Administration.ClaimType && x.Role!.Code == SeedingConstants.Roles.SuperAdminCode));
        Assert.True(await context.MenuClaims.AnyAsync(x => x.Active && x.ClaimValue == claim
            && x.Menu.Name == SeedingConstants.Administration.MenuName && x.RoleType.Code == SeedingConstants.RoleTypes.PlatformCode));
        Assert.False(await context.MenuClaims.AnyAsync(x => x.ClaimValue == route));
    }

    internal static WebApplication CreateApp(SqliteTestDatabase database, Func<Task>? afterAuthorization = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddNexoraData();
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        builder.Services.AddNexoraApi(builder.Configuration);
        builder.Services.AddControllers().AddApplicationPart(typeof(RolesController).Assembly);
        builder.Services.AddScoped<NexoraDbContext>(_ => database.CreateContext());

        WebApplication app = builder.Build();
        app.UseSwagger(options => options.RouteTemplate = "openapi/{documentName}.json");
        app.UseAuthentication();
        app.UseAuthorization();
        if (afterAuthorization is not null)
        {
            app.Use(async (context, next) =>
            {
                await afterAuthorization();
                await next(context);
            });
        }
        app.MapControllers();
        return app;
    }

    internal static async Task<ApplicationUser> AddUser(NexoraDbContext context, string username = "reader", string userTypeCode = SeedingConstants.UserTypes.CustomerCode)
    {
        long userTypeId = await context.UserTypes.Where(x => x.Code == userTypeCode).Select(x => x.Id).SingleAsync();
        ApplicationUser user = new() { UserName = username, Email = $"{username}@example.invalid", UserTypeId = userTypeId, SecurityStamp = Guid.NewGuid().ToString() };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user;
    }

    internal static async Task Authenticate(WebApplication app, HttpClient client, ApplicationUser user, string? organisationId = null)
    {
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IJwtAuthenticator authenticator = scope.ServiceProvider.GetRequiredService<IJwtAuthenticator>();
        List<Claim>? claims = organisationId is null ? null : [new Claim("organisation_id", organisationId)];
        string token = Assert.IsType<string>((await authenticator.GenerateJwtToken(user, "test", additionalClaims: claims)).Token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static IEnumerable<string> GetPermissionCodes()
    {
        return ["create-invitation", "create-invitations", "get-invitation", "get-invitations", "get-user-invitations", "revoke-invitation", "resend-invitation", "get-invitation-statistics", "get-organisation-invitations", "activation-toggle-menu", "activation-toggle-menu-claim", "add-claims-to-menu", "all-roles", "create-menu", "create-role", "create-roles", "create-staff", "delete-menu", "delete-menu-claim", "delete-role", "delete-roles", "get-all-claims", "get-all-menus", "get-all-permissions", "get-audit-trails", "get-menu", "get-menu-claims", "get-menus-with-claims", "get-organisation", "get-paged-menu-claims", "get-role-claims", "get-roles-page", "get-route-names", "get-staff", "toggle-organisation-status", "toggle-role", "toggle-roles", "toggle-staff-status", "update-menu", "update-organisation", "update-role", "update-role-claims", "update-roles", "update-staff", "get-organisations", "get-organisation-members", "get-organisation-member", "toggle-organisation-member-status", "leave-organisation", "get-organisation-statistics", "create-staffs", "get-staffs", "get-staff-statistics", "get-users", "get-user", "get-user-statistics", "toggle-user-status", "toggle-users-status", "unlock-user", "unlock-users"];
    }

    public class ServiceProbe : DispatchProxy
    {
        public MethodInfo? Method { get; private set; }
        public object? Request { get; private set; }

        protected override object Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Method = targetMethod!;
            Request = args?.SingleOrDefault();
            Type resultType = Method.ReturnType.GenericTypeArguments[0];
            Type payloadType = resultType.GenericTypeArguments[0];
            object? payload = payloadType.IsValueType ? Activator.CreateInstance(payloadType) : null;
            object result = resultType.GetMethod(nameof(Result<bool>.Success))!.Invoke(null, [payload])!;
            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(resultType).Invoke(null, [result])!;
        }
    }

}