using System.Net;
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
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Shared.Application.Interfaces;
using Xunit;

namespace Nexora.IntegrationTests.Api.Controllers;

public class RoleClaimsApiTests
{
    [Fact]
    public async Task NamedRoutesUseTheRegisteredOpenApiDefinitionsAndAllowAnonymousRequests()
    {
        using SqliteTestDatabase database = new();
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddNexoraData();
        builder.Services.AddNexoraApi(builder.Configuration);
        builder.Services.AddControllers().AddApplicationPart(typeof(RolesController).Assembly);
        builder.Services.AddScoped<NexoraDbContext>(_ => database.CreateContext());

        await using WebApplication app = builder.Build();
        app.MapControllers();
        app.UseSwagger(options => options.RouteTemplate = "openapi/{documentName}.json");
        await app.StartAsync();

        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage swaggerResponse = await client.GetAsync("/openapi/v1.json");
        swaggerResponse.EnsureSuccessStatusCode();
        using JsonDocument swagger = JsonDocument.Parse(await swaggerResponse.Content.ReadAsStringAsync());
        Dictionary<string, string> documentationKeys = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(x => x.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>() is not null)
            .ToDictionary(x => x.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName!,
                x => Assert.IsType<ApiDocumentationAttribute>(x.Metadata.GetMetadata<ApiDocumentationAttribute>()).Key);
        Assert.Equal(38, documentationKeys.Count);
        foreach (Endpoint endpoint in app.Services.GetRequiredService<EndpointDataSource>().Endpoints)
        {
            if (endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>() is { } action
                && endpoint.Metadata.GetMetadata<IEndpointNameMetadata>() is { EndpointName: string name })
            {
                HttpMethodAttribute route = Assert.Single(action.MethodInfo.GetCustomAttributes<HttpMethodAttribute>(), x => x.Name == name);
                Assert.Equal(name, route.Template);
            }
        }
        Assert.Equal(documentationKeys.Values.Order(), ApiDocumentationRegistry.Operations.Keys.Order());

        List<string> operationIds = [];
        foreach (JsonProperty path in swagger.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (JsonProperty verb in path.Value.EnumerateObject())
            {
                JsonElement operation = verb.Value;
                string id = operation.GetProperty("operationId").GetString()!;
                Assert.Equal(id, path.Name[(path.Name.LastIndexOf('/') + 1)..]);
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

        Assert.Equal(38, operationIds.Count);
        Assert.Equal(38, operationIds.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        string[] registeredNames = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Select(x => x.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName).OfType<string>().ToArray();
        Assert.Equal(registeredNames.Length, registeredNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        string[] unclassifiedRoutes =
        [
            // User role and claim operations support both Platform and Organisation data.
            "add-user-to-role", "add-users-to-role", "remove-user-from-role", "remove-users-from-role",
            "get-role-by-user-id", "get-user-roles", "get-user-claims", "get-all-user-claims",
            "replace-user-claims", "add-user-claims",
            // Navigation lookup has no established administrative role scope.
            "get-menu-items"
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

        Assert.All(app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(x => names.Contains(x.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName)), endpoint =>
                Assert.Empty(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()));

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

        Assert.Equal(25, checkedActions);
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

    private static IEnumerable<string> GetPermissionCodes()
    {
        Type[] roleTypes = [typeof(PermissionConstants.Platform), typeof(PermissionConstants.Organisation)];
        return roleTypes.SelectMany(x => x.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(x => x.IsLiteral && x.FieldType == typeof(string))
            .Select(x => (string)x.GetRawConstantValue()!);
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