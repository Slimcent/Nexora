using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Nexora.Api.Controllers;
using Nexora.Data.Context;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Enums;
using Xunit;
using AuthorizationScopeAttribute = global::Shared.Application.Infrastructures.Authorization.AuthorizationScopeAttribute;

namespace Nexora.IntegrationTests.Api.Controllers;

public sealed class UserControllerTests
{
    [Theory]
    [InlineData("get-users", "GET")]
    [InlineData("get-user", "GET")]
    [InlineData("get-user-statistics", "GET")]
    [InlineData("toggle-user-status", "PATCH")]
    [InlineData("toggle-users-status", "PATCH")]
    [InlineData("unlock-user", "PATCH")]
    [InlineData("unlock-users", "PATCH")]
    public async Task UserAdministrationRequiresItsPlatformPermissionAndProcessesAuthorizedRequests(string operation, string method)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        ApplicationUser actor = await ClaimsControllerTests.AddUser(setup, "platform-operator", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser customer = await ClaimsControllerTests.AddUser(setup, "organisation-operator");
        ApplicationUser target = await ClaimsControllerTests.AddUser(setup, "other-account");
        target.LockoutEnabled = true;
        target.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
        target.AccessFailedCount = 4;
        target.PasswordHash = "controlled-hash";
        ApplicationRole owner = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        Organisation organisation = new() { Name = "Customer organisation" };
        OrganisationMembership membership = new() { User = customer, Organisation = organisation, IsCurrent = true };
        setup.UserRoles.Add(new ApplicationUserRole { User = customer, Role = owner, OrganisationMembership = membership });
        setup.UserClaims.Add(new ApplicationUserClaim { User = customer, OrganisationMembership = membership, ClaimType = "permission", ClaimValue = operation });
        await setup.SaveChangesAsync();

        MethodInfo action = Assert.Single(typeof(UserController).GetMethods(), x => x.GetCustomAttribute<HttpMethodAttribute>()?.Name == operation);
        Assert.Equal(AuthorizationScope.Platform, action.GetCustomAttribute<AuthorizationScopeAttribute>()?.Scope);
        Assert.Equal("Authorization", action.GetCustomAttribute<AuthorizeAttribute>()?.Policy);

        await using WebApplication app = ClaimsControllerTests.CreateApp(fixture);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        string url = $"/api/user/{operation}" + (operation == "get-user" ? $"?userId={target.Id}" : "");
        bool bulk = operation is "toggle-users-status" or "unlock-users";
        object body = bulk ? new { userIds = new[] { target.Id } } : new { userId = target.Id };
        async Task<HttpResponseMessage> Send() => method == "GET" ? await client.GetAsync(url) : await client.PatchAsJsonAsync(url, body);

        using HttpResponseMessage anonymous = await Send();
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        await ClaimsControllerTests.Authenticate(app, client, customer, organisation.Id);
        using HttpResponseMessage organisationDenied = await Send();
        Assert.Equal(HttpStatusCode.Forbidden, organisationDenied.StatusCode);
        await ClaimsControllerTests.Authenticate(app, client, actor);
        using HttpResponseMessage missingGrant = await Send();
        Assert.Equal(HttpStatusCode.Forbidden, missingGrant.StatusCode);

        setup.UserClaims.Add(new ApplicationUserClaim { User = actor, ClaimType = "permission", ClaimValue = operation });
        UserClaimBlacklist blacklist = new() { UserId = actor.Id, Claim = operation };
        setup.UserClaimBlacklist.Add(blacklist);
        await setup.SaveChangesAsync();
        using HttpResponseMessage blacklisted = await Send();
        Assert.Equal(HttpStatusCode.Forbidden, blacklisted.StatusCode);
        setup.UserClaimBlacklist.Remove(blacklist);
        actor.Active = false;
        await setup.SaveChangesAsync();
        using HttpResponseMessage inactive = await Send();
        Assert.Equal(HttpStatusCode.Forbidden, inactive.StatusCode);
        actor.Active = true;
        await setup.SaveChangesAsync();

        using HttpResponseMessage response = await Send();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string payload = await response.Content.ReadAsStringAsync();
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement data = document.RootElement.GetProperty("data");
        Assert.DoesNotContain("controlled-hash", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", payload, StringComparison.OrdinalIgnoreCase);
        switch (operation)
        {
            case "get-user":
                Assert.Equal(target.Id, data.GetProperty("userId").GetString());
                Assert.Empty(data.GetProperty("roles").EnumerateArray());
                break;
            case "get-users":
                Assert.Contains(data.GetProperty("items").EnumerateArray(), x => x.GetProperty("userId").GetString() == target.Id);
                break;
            case "get-user-statistics":
                Assert.Equal(3, data.GetProperty("totalUsers").GetInt64());
                break;
            case "toggle-users-status":
            case "unlock-users":
                string collection = operation == "toggle-users-status" ? "toggled" : "unlocked";
                Assert.Equal(target.Id, Assert.Single(data.GetProperty(collection).EnumerateArray()).GetProperty("userId").GetString());
                Assert.Empty(data.GetProperty("skipped").EnumerateArray());
                break;
            default:
                Assert.Equal(target.Id, data.GetString());
                break;
        }
    }

    [Theory]
    [InlineData("get-users", "GET", "?startDate=2025-02-29", "")]
    [InlineData("get-user", "GET", "?userId=invalid", "")]
    [InlineData("get-user", "GET", "?userId=11111111-1111-1111-1111-111111111111&UserId=11111111-1111-1111-1111-111111111111", "")]
    [InlineData("toggle-user-status", "PATCH", "", "{\"userId\":\"invalid\"}")]
    [InlineData("toggle-users-status", "PATCH", "", "{\"userIds\":[]}")]
    [InlineData("unlock-user", "PATCH", "", "{\"userId\":null}")]
    [InlineData("unlock-users", "PATCH", "", "{\"userIds\":[null]}")]
    public async Task UserAdministrationRejectsMalformedRequests(string operation, string method, string query, string body)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        ApplicationUser actor = await ClaimsControllerTests.AddUser(setup, "validation-operator", SeedingConstants.UserTypes.StaffCode);
        setup.UserClaims.Add(new ApplicationUserClaim { User = actor, ClaimType = "permission", ClaimValue = operation });
        await setup.SaveChangesAsync();
        await using WebApplication app = ClaimsControllerTests.CreateApp(fixture);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await ClaimsControllerTests.Authenticate(app, client, actor);
        using HttpRequestMessage request = new(new HttpMethod(method), $"/api/user/{operation}{query}");
        if (method == "PATCH")
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        using HttpResponseMessage result = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }
}