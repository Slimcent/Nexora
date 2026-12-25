using Microsoft.Extensions.Configuration;
using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Api.Extensions;
using Nexora.Models.Dtos.Requests;
using Xunit;

namespace Nexora.IntegrationTests.Api.Filters;

public class ValidationFilterTests
{
    [Fact]
    public async Task ControllerRequestsRunRegisteredValidatorsOnceAndUseValidationProblemDetails()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        builder.Services.AddNexoraApi(builder.Configuration);
        builder.Services.AddControllers().AddApplicationPart(typeof(ValidationProbeController).Assembly);
        ProbeValidator validator = new();
        builder.Services.AddSingleton<IValidator<ValidationProbeRequest>>(validator);

        using CancellationTokenSource requestCancellation = new();
        await using WebApplication app = builder.Build();
        app.Use(async (HttpContext context, RequestDelegate next) =>
        {
            context.RequestAborted = requestCancellation.Token;
            context.TraceIdentifier = "validation-probe-trace";
            await next(context);
        });
        app.MapControllers();
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();

        string[] collection = Assert.IsType<string[]>(await client.GetFromJsonAsync<string[]>("/validation-probe/query-collection?values=first&values=second"));
        Assert.Equal(["first", "second"], collection);

        using HttpResponseMessage invalidRole = await client.PostAsJsonAsync("/validation-probe/role", new CreateRoleRequest());
        Assert.Equal(HttpStatusCode.BadRequest, invalidRole.StatusCode);
        Assert.Equal("application/problem+json", invalidRole.Content.Headers.ContentType?.MediaType);
        using JsonDocument roleProblem = JsonDocument.Parse(await invalidRole.Content.ReadAsStringAsync());
        Assert.True(roleProblem.RootElement.GetProperty("errors").TryGetProperty(nameof(CreateRoleRequest.Name), out _));

        using HttpResponseMessage validRole = await client.PostAsJsonAsync("/validation-probe/role",
            new CreateRoleRequest { Name = "Report reader", Code = "REPORT_READER", RoleTypeId = 42 });
        Assert.Equal(HttpStatusCode.NoContent, validRole.StatusCode);

        using HttpResponseMessage invalidRoles = await client.PostAsJsonAsync("/validation-probe/roles",
            new CreateRolesRequest { Roles = [new CreateRoleRequest()] });
        Assert.Equal(HttpStatusCode.BadRequest, invalidRoles.StatusCode);
        using JsonDocument rolesProblem = JsonDocument.Parse(await invalidRoles.Content.ReadAsStringAsync());
        Assert.True(rolesProblem.RootElement.GetProperty("errors").TryGetProperty("Roles[0].Name", out _));


        using HttpResponseMessage invalidUpdates = await client.PostAsJsonAsync("/validation-probe/role-updates",
            new UpdateRolesRequest { Roles = [new UpdateRoleRequest()] });
        Assert.Equal(HttpStatusCode.BadRequest, invalidUpdates.StatusCode);
        using JsonDocument updatesProblem = JsonDocument.Parse(await invalidUpdates.Content.ReadAsStringAsync());
        Assert.True(updatesProblem.RootElement.GetProperty("errors").TryGetProperty("Roles[0].RoleId", out _));


        using HttpResponseMessage invalidDeletes = await client.PostAsJsonAsync("/validation-probe/role-deletes",
            new DeleteRolesRequest { RoleIds = ["bad-id", null!] });
        Assert.Equal(HttpStatusCode.BadRequest, invalidDeletes.StatusCode);
        using JsonDocument deletesProblem = JsonDocument.Parse(await invalidDeletes.Content.ReadAsStringAsync());
        Assert.True(deletesProblem.RootElement.GetProperty("errors").TryGetProperty("RoleIds[0]", out _));
        Assert.True(deletesProblem.RootElement.GetProperty("errors").TryGetProperty("RoleIds[1]", out _));

        string repeatedId = Guid.NewGuid().ToString();
        using HttpResponseMessage validDeletes = await client.PostAsJsonAsync("/validation-probe/role-deletes",
            new DeleteRolesRequest { RoleIds = [repeatedId, repeatedId] });
        Assert.Equal(HttpStatusCode.NoContent, validDeletes.StatusCode);


        using HttpResponseMessage invalidToggles = await client.PostAsJsonAsync("/validation-probe/role-toggles",
            new ToggleRolesRequest { RoleIds = ["bad-id", ""] });
        Assert.Equal(HttpStatusCode.BadRequest, invalidToggles.StatusCode);
        using JsonDocument togglesProblem = JsonDocument.Parse(await invalidToggles.Content.ReadAsStringAsync());
        Assert.True(togglesProblem.RootElement.GetProperty("errors").TryGetProperty("RoleIds[0]", out _));
        Assert.True(togglesProblem.RootElement.GetProperty("errors").TryGetProperty("RoleIds[1]", out _));

        using HttpResponseMessage validToggles = await client.PostAsJsonAsync("/validation-probe/role-toggles",
            new ToggleRolesRequest { RoleIds = [repeatedId, repeatedId] });
        Assert.Equal(HttpStatusCode.NoContent, validToggles.StatusCode);

        await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
        {
            Assert.Single(scope.ServiceProvider.GetServices<IValidator<UpdateClaimsRequest>>());
        }

        using HttpResponseMessage invalidClaims = await client.PostAsJsonAsync("/validation-probe/user-claims", new UpdateClaimsRequest
        {
            UserId = repeatedId,
            Menus = [new MenuClaimRequest { MenuId = "bad-id", Claims = [new string('x', 129)] }]
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidClaims.StatusCode);
        using JsonDocument claimsProblem = JsonDocument.Parse(await invalidClaims.Content.ReadAsStringAsync());
        JsonElement claimErrors = claimsProblem.RootElement.GetProperty("errors");
        Assert.True(claimErrors.TryGetProperty("Menus[0].MenuId", out _));
        Assert.True(claimErrors.TryGetProperty("Menus[0].Claims[0]", out _));


        using HttpResponseMessage invalid = await client.PostAsJsonAsync("/validation-probe", new ValidationProbeRequest());
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(requestCancellation.Token, validator.ObservedToken);
        Assert.Equal(1, validator.Calls);

        Assert.Equal("application/problem+json", invalid.Content.Headers.ContentType?.MediaType);
        Assert.False(invalid.Headers.Contains("X-Probe-Executed"));
        using JsonDocument invalidProblem = JsonDocument.Parse(await invalid.Content.ReadAsStringAsync());
        JsonElement problem = invalidProblem.RootElement;
        Assert.Equal("Validation failed.", problem.GetProperty("title").GetString());
        Assert.Equal(400, problem.GetProperty("status").GetInt32());
        Assert.Equal("/validation-probe", problem.GetProperty("instance").GetString());
        Assert.Equal("validation-probe-trace", problem.GetProperty("traceId").GetString());
        Assert.Equal(new[] { "Provide a value.", "Use a recognised value." },
            problem.GetProperty("errors").GetProperty("Value").EnumerateArray().Select(x => x.GetString()));
        Assert.True(problem.GetProperty("errors").TryGetProperty("Description", out _));

        using StringContent malformedBody = new("{", Encoding.UTF8, "application/json");
        using HttpResponseMessage malformed = await client.PostAsync("/validation-probe", malformedBody);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Equal("application/problem+json", malformed.Content.Headers.ContentType?.MediaType);
        Assert.False(malformed.Headers.Contains("X-Probe-Executed"));
        Assert.Equal(1, validator.Calls);

        using HttpResponseMessage invalidMenuId = await client.PostAsJsonAsync("/validation-probe/menu?menuId=bad",
            new CreateUpdateMenuRequest { Name = " Valid " });
        Assert.Equal(HttpStatusCode.BadRequest, invalidMenuId.StatusCode);
        Assert.Contains("Provide a menu ID", await invalidMenuId.Content.ReadAsStringAsync());
        using HttpResponseMessage validMenu = await client.PostAsJsonAsync($"/validation-probe/menu?menuId={Guid.NewGuid():D}",
            new CreateUpdateMenuRequest { Name = " Valid " });
        Assert.Equal(HttpStatusCode.NoContent, validMenu.StatusCode);
        using HttpResponseMessage noValidator = await client.GetAsync("/validation-probe/unvalidated");
        Assert.Equal(HttpStatusCode.NoContent, noValidator.StatusCode);

        using HttpResponseMessage valid = await client.PostAsJsonAsync("/validation-probe", new ValidationProbeRequest { Value = "valid", Description = "valid" });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
        Assert.Equal(2, validator.Calls);
        Assert.True(valid.Headers.Contains("X-Probe-Executed"));
    }

    private sealed class ProbeValidator : AbstractValidator<ValidationProbeRequest>
    {
        public ProbeValidator()
        {
            RuleFor(x => x.Value).MustAsync(async (value, cancellationToken) =>
            {
                await Task.Yield();
                Calls++;
                ObservedToken = cancellationToken;
                return !string.IsNullOrWhiteSpace(value);
            }).WithMessage("Provide a value.");
            RuleFor(x => x.Value).NotEmpty().WithMessage("Provide a value.");
            RuleFor(x => x.Value).Equal("valid").WithMessage("Use a recognised value.");
            RuleFor(x => x.Description).NotEmpty();
        }

        public int Calls { get; private set; }
        public CancellationToken ObservedToken { get; private set; }
    }
}

public sealed class ValidationProbeRequest
{
    public string Value { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

[ApiController]
[Route("validation-probe")]
public sealed class ValidationProbeController : ControllerBase
{
    [HttpGet("query-collection")]
    public IActionResult QueryCollection([FromQuery] string[] values) => Ok(values);

    [HttpPost("user-claims")]
    public IActionResult UserClaims([FromBody] UpdateClaimsRequest request) => NoContent();

    [HttpPost]
    public IActionResult Probe([FromBody] ValidationProbeRequest request)
    {
        Response.Headers["X-Probe-Executed"] = "true";
        return NoContent();
    }

    [HttpPost("menu")]
    public IActionResult Menu([FromBody] CreateUpdateMenuRequest request, [FromQuery] MenuIdRequest menu, [FromQuery] string? label) => NoContent();

    [HttpGet("unvalidated")]
    public IActionResult Unvalidated([FromQuery] string? label) => NoContent();

    [HttpPost("role")]
    public IActionResult Role([FromBody] CreateRoleRequest request) => NoContent();

    [HttpPost("roles")]
    public IActionResult Roles([FromBody] CreateRolesRequest request) => NoContent();

    [HttpPost("role-updates")]
    public IActionResult RoleUpdates([FromBody] UpdateRolesRequest request) => NoContent();

    [HttpPost("role-deletes")]
    public IActionResult RoleDeletes([FromBody] DeleteRolesRequest request) => NoContent();

    [HttpPost("role-toggles")]
    public IActionResult RoleToggles([FromBody] ToggleRolesRequest request) => NoContent();
}
