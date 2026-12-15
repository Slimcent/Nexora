using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Data.Context;
using Nexora.IntegrationTests.Api.Controllers;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Enums;
using Nexora.Models.Interfaces;
using Shared.Application.Infrastructures.Authorization;
using Shared.Application.Interfaces;
using Xunit;

namespace Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;

public class AuthorizationScopeResolverTests
{
    [Theory]
    [InlineData("missing descriptor")]
    [InlineData("missing binding source")]
    [InlineData("route binding")]
    [InlineData("multiple parameters")]
    [InlineData("custom binding name")]
    [InlineData("query on POST")]
    [InlineData("body on GET")]
    [InlineData("unrelated lookalike")]
    [InlineData("ambiguous targets")]
    [InlineData("wrong replacement type")]
    [InlineData("missing replacement property")]
    public async Task UnsupportedOrIncompleteContractsFailClosed(string scenario)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = RoleClaimsApiTests.CreateApp(database);
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IAuthorizationScopeResolver resolver = scope.ServiceProvider.GetRequiredService<IAuthorizationScopeResolver>();
        await using NexoraDbContext reader = database.CreateContext();
        string roleId = await reader.Roles.Where(x => x.Code == SeedingConstants.Roles.SupportCode).Select(x => x.Id).SingleAsync();
        string userId = Guid.NewGuid().ToString();
        Type requestType = scenario switch
        {
            "unrelated lookalike" => typeof(UnrelatedRequest),
            "ambiguous targets" => typeof(AmbiguousRequest),
            "wrong replacement type" => typeof(WrongReplacementRequest),
            "missing replacement property" => typeof(RemoveUserFromRoleRequest),
            _ => typeof(UserRequest)
        };
        BindingSource? source = scenario switch
        {
            "route binding" => BindingSource.Path,
            "missing binding source" => null,
            "query on POST" => BindingSource.Query,
            _ => BindingSource.Body
        };
        DefaultHttpContext context = CreateRequest(requestType, source,
            scenario is "missing descriptor" or "body on GET" ? HttpMethods.Get : HttpMethods.Post,
            $$"""{"userId":"{{userId}}","roleId":"{{roleId}}"}""", scenario);

        Assert.Null(await resolver.ResolveAsync(context, CancellationToken.None));
    }

    [Theory]
    [InlineData(false, "valid", AuthorizationScope.Platform)]
    [InlineData(true, "valid", AuthorizationScope.Organisation)]
    [InlineData(false, "unexpected organisation", null)]
    [InlineData(true, "missing organisation", null)]
    [InlineData(true, "malformed organisation", null)]
    [InlineData(false, "missing role", null)]
    [InlineData(false, "inactive role", null)]
    [InlineData(true, "inactive type", null)]
    [InlineData(false, "mixed replacement", null)]
    public async Task RoleTargetsUsePersistedTypes(bool organisation, string scenario, AuthorizationScope? expected)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = RoleClaimsApiTests.CreateApp(database);
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IAuthorizationScopeResolver resolver = scope.ServiceProvider.GetRequiredService<IAuthorizationScopeResolver>();
        await using NexoraDbContext reader = database.CreateContext();
        string code = organisation ? SeedingConstants.Roles.MemberCode : SeedingConstants.Roles.SupportCode;
        ApplicationRole role = await reader.Roles.SingleAsync(x => x.Code == code);
        string? organisationId = organisation || scenario == "unexpected organisation" ? Guid.NewGuid().ToString() : null;
        if (scenario == "inactive role")
        {
            await reader.Roles.Where(x => x.Id == role.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, false));
        }
        else if (scenario == "inactive type")
        {
            await reader.RoleTypes.Where(x => x.Id == role.RoleTypeId).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, false));
        }

        string roleId = scenario == "missing role" ? Guid.NewGuid().ToString() : role.Id;
        organisationId = scenario switch
        {
            "missing organisation" => null,
            "malformed organisation" => "invalid",
            _ => organisationId
        };
        string scopeQuery = organisationId is null ? string.Empty : $"&organisationId={organisationId}";
        DefaultHttpContext request = CreateRequest(typeof(RoleIdRequest), BindingSource.Query, HttpMethods.Get);
        request.Request.QueryString = new QueryString($"?roleId={roleId}{scopeQuery}");
        if (scenario == "mixed replacement")
        {
            string newRoleId = await reader.Roles.Where(x => x.Code == SeedingConstants.Roles.MemberCode).Select(x => x.Id).SingleAsync();
            request = CreateRequest(typeof(RemoveUserFromRoleRequest), BindingSource.Body, HttpMethods.Put,
                $$"""{"roleId":"{{roleId}}","newRoleId":"{{newRoleId}}","userId":"{{Guid.NewGuid():D}}"}""");
        }

        AuthorizationOperationScope? resolved = await resolver.ResolveAsync(request, CancellationToken.None);
        Assert.Equal(expected, resolved?.Scope);
        if (expected.HasValue)
        {
            Assert.Equal(organisationId, resolved!.OrganisationId);
        }
    }

    [Theory]
    [InlineData(false, "complete", true)]
    [InlineData(true, "complete", true)]
    [InlineData(false, "other user", false)]
    [InlineData(true, "other user", false)]
    [InlineData(true, "other organisation", false)]
    [InlineData(false, "previous still held", false)]
    [InlineData(true, "previous still held", false)]
    public async Task InactiveReplacementRequiresCompletedStateForTheExactTarget(bool organisation, string scenario, bool allowed)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = RoleClaimsApiTests.CreateApp(database);
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IAuthorizationScopeResolver resolver = scope.ServiceProvider.GetRequiredService<IAuthorizationScopeResolver>();
        await using NexoraDbContext reader = database.CreateContext();
        ApplicationUser user = await RoleClaimsApiTests.AddUser(reader);
        string previousCode = organisation ? SeedingConstants.Roles.MemberCode : SeedingConstants.Roles.CustomerCode;
        string destinationCode = organisation ? SeedingConstants.Roles.AdminCode : SeedingConstants.Roles.SupportCode;
        ApplicationRole previous = await reader.Roles.SingleAsync(x => x.Code == previousCode);
        ApplicationRole destination = await reader.Roles.SingleAsync(x => x.Code == destinationCode);
        destination.Active = false;
        string organisationProperty = string.Empty;
        if (organisation)
        {
            Organisation target = new() { Name = "Membership organisation" };
            reader.OrganisationMemberships.Add(new OrganisationMembership
            {
                Organisation = target, UserId = user.Id, RoleId = scenario == "previous still held" ? previous.Id : destination.Id
            });
            string organisationId = scenario == "other organisation" ? Guid.NewGuid().ToString() : target.Id;
            organisationProperty = $",\"organisationId\":\"{organisationId}\"";
        }
        else
        {
            reader.UserRoles.Add(new ApplicationUserRole { RoleId = destination.Id, UserId = user.Id });
            if (scenario == "previous still held")
            {
                reader.UserRoles.Add(new ApplicationUserRole { RoleId = previous.Id, UserId = user.Id });
            }
        }

        await reader.SaveChangesAsync();
        string userId = scenario == "other user" ? Guid.NewGuid().ToString() : user.Id;
        DefaultHttpContext request = CreateRequest(typeof(RemoveUserFromRoleRequest), BindingSource.Body, HttpMethods.Put,
            $$"""{"roleId":"{{previous.Id}}","newRoleId":"{{destination.Id}}","userId":"{{userId}}"{{organisationProperty}}}""");

        AuthorizationOperationScope? resolved = await resolver.ResolveAsync(request, CancellationToken.None);
        Assert.Equal(allowed ? organisation ? AuthorizationScope.Organisation : AuthorizationScope.Platform : null, resolved?.Scope);
    }

    [Theory]
    [InlineData(true, "absent", AuthorizationScope.Platform)]
    [InlineData(false, "absent", AuthorizationScope.Platform)]
    [InlineData(true, "valid", AuthorizationScope.Organisation)]
    [InlineData(false, "valid", AuthorizationScope.Organisation)]
    [InlineData(true, "malformed", null)]
    [InlineData(false, "malformed", null)]
    [InlineData(true, "empty", null)]
    [InlineData(false, "empty", null)]
    public async Task UserOperationsSelectScopeFromTheRequestedOrganisation(bool query, string organisation, AuthorizationScope? expected)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = RoleClaimsApiTests.CreateApp(database);
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IAuthorizationScopeResolver resolver = scope.ServiceProvider.GetRequiredService<IAuthorizationScopeResolver>();
        string userId = Guid.NewGuid().ToString();
        string? organisationId = organisation switch
        {
            "valid" => Guid.NewGuid().ToString(),
            "malformed" => "invalid",
            "empty" => string.Empty,
            _ => null
        };
        DefaultHttpContext request;
        if (query)
        {
            request = CreateRequest(typeof(GetUserClaimsRequest), BindingSource.Query, HttpMethods.Get);
            string organisationQuery = organisationId is null ? string.Empty : $"&request.organisationId={organisationId}";
            request.Request.QueryString = new QueryString($"?request.userId={userId}{organisationQuery}");
        }
        else
        {
            string body = System.Text.Json.JsonSerializer.Serialize(new { UserId = userId, OrganisationId = organisationId });
            request = CreateRequest(typeof(UpdateClaimsRequest), BindingSource.Body, HttpMethods.Patch, body);
        }

        AuthorizationOperationScope? resolved = await resolver.ResolveAsync(request, CancellationToken.None);
        Assert.Equal(expected, resolved?.Scope);
        if (expected.HasValue)
        {
            Assert.Equal(organisationId, resolved!.OrganisationId);
        }
    }

    private static DefaultHttpContext CreateRequest(Type requestType, BindingSource? source, string method, string? body = null, string? scenario = null)
    {
        ControllerParameterDescriptor parameter = new()
        {
            Name = "request",
            ParameterType = requestType,
            BindingInfo = new BindingInfo { BindingSource = source, BinderModelName = scenario == "custom binding name" ? "target" : null }
        };
        ControllerActionDescriptor action = new() { Parameters = [parameter] };
        if (scenario == "multiple parameters")
        {
            action.Parameters.Add(new ControllerParameterDescriptor { Name = "other", ParameterType = typeof(string) });
        }

        List<object> metadata = [new EndpointNameMetadata("test-scope"), new AuthorizationScopeAttribute(AuthorizationScope.Both)];
        if (scenario != "missing descriptor")
        {
            metadata.Add(action);
        }

        DefaultHttpContext context = new();
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(metadata), "test-scope"));
        context.Request.Method = method;
        if (body is not null)
        {
            context.Request.ContentType = "application/json";
            context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        }

        return context;
    }

    private sealed class UnrelatedRequest
    {
        public string? UserId { get; set; }
        public string? OrganisationId { get; set; }
    }

    private sealed class AmbiguousRequest : ISharedAuthorizationRequest
    {
        public string? RoleId { get; set; }
        public string? UserId { get; set; }
        public List<string> UserIds { get; set; } = [];
        public string? OrganisationId { get; set; }
    }

    private sealed class WrongReplacementRequest : ISharedAuthorizationRequest
    {
        public string? RoleId { get; set; }
        public int NewRoleId { get; set; }
        public string? UserId { get; set; }
        public string? OrganisationId { get; set; }
    }
}