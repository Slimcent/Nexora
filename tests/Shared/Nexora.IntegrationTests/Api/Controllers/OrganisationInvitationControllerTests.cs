using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Nexora.Data.Context;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;
using Shared.Application.BackgroundTasks;
using Shared.Application.Interfaces;
using Xunit;

namespace Nexora.IntegrationTests.Api.Controllers;

public sealed class OrganisationInvitationControllerTests
{
    [Theory]
    [InlineData("validate-invitation")]
    [InlineData("accept-invitation")]
    [InlineData("decline-invitation")]
    public async Task AnonymousTokenRequestsRejectMissingInvitationsWithoutEchoingTheToken(string endpoint)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = ClaimsControllerTests.CreateApp(database);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        InvitationTokenRequest request = new() { InvitationId = Guid.NewGuid().ToString("D"), Token = "test-invitation-secret" };

        using HttpResponseMessage response = await client.PostAsJsonAsync($"/api/organisation-invitation/{endpoint}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        Assert.Contains("The invitation link is invalid.", body);
        Assert.DoesNotContain(request.Token, body);
    }

    [Fact]
    public async Task AuthenticatedRecipientCannotSupplyAnotherUserId()
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = ClaimsControllerTests.CreateApp(database);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser caller = await ClaimsControllerTests.AddUser(context);
        await ClaimsControllerTests.Authenticate(app, client, caller);

        using HttpResponseMessage response = await client.GetAsync($"/api/organisation-invitation/get-my-invitations?userId={Guid.NewGuid():D}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("User ID must be omitted", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("get-user-invitations")]
    [InlineData("get-organisation-invitations")]
    public async Task PlatformCatalogueDeniesCustomerWithoutPlatformGrant(string endpoint)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = ClaimsControllerTests.CreateApp(database);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser caller = await ClaimsControllerTests.AddUser(context);
        await ClaimsControllerTests.Authenticate(app, client, caller);

        using HttpResponseMessage response = await client.GetAsync($"/api/organisation-invitation/{endpoint}?userId={caller.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("2026-01-31", "04-02-2026", "Start date must be in dd-MM-yyyy format.")]
    [InlineData("02-02-2026", "31-01-2026", "Start date cannot be greater than end date.")]
    public async Task InvitationQueryRejectsInvalidDateRange(string startDate, string endDate, string message)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = ClaimsControllerTests.CreateApp(database);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser caller = await ClaimsControllerTests.AddUser(context);
        await ClaimsControllerTests.Authenticate(app, client, caller);

        using HttpResponseMessage response = await client.GetAsync($"/api/organisation-invitation/get-my-invitations?startDate={startDate}&endDate={endDate}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(message, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.Forbidden)]
    public async Task InvitationIdUsesThePersistedOrganisationScope(bool sameOrganisation, HttpStatusCode expected)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = ClaimsControllerTests.CreateApp(database);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser caller = await ClaimsControllerTests.AddUser(context);
        ApplicationRole role = await context.Roles.SingleAsync(x => x.Code == AppConstants.Roles.AdminCode);
        InvitationStatus pending = await context.InvitationStatuses.SingleAsync(x => x.Code == AppConstants.InvitationStatuses.PendingCode);
        Organisation selected = new() { Name = "Selected organisation" };
        Organisation inviting = sameOrganisation ? selected : new Organisation { Name = "Another organisation" };
        OrganisationMembership membership = new() { UserId = caller.Id, Organisation = selected, IsCurrent = true };
        context.UserRoles.Add(new ApplicationUserRole { UserId = caller.Id, Role = role, OrganisationMembership = membership });
        context.RoleClaims.Add(new ApplicationRoleClaim { Role = role, ClaimType = AppConstants.Administration.ClaimType, ClaimValue = AppConstants.InvitationEndpoints.GetInvitation, Active = true });
        OrganisationInvitation invitation = new() { Organisation = inviting, InvitationStatus = pending, Role = role, Email = "RECIPIENT@EXAMPLE.INVALID", ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1), TokenHash = new byte[32] };
        context.OrganisationInvitations.Add(invitation);
        await context.SaveChangesAsync();
        await ClaimsControllerTests.Authenticate(app, client, caller, selected.Id);

        using HttpResponseMessage response = await client.GetAsync($"/api/organisation-invitation/get-invitation?invitationId={invitation.Id}&organisationId={selected.Id}");

        Assert.Equal(expected, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("tokenHash", body, StringComparison.OrdinalIgnoreCase);
        if (sameOrganisation)
        {
            Assert.Contains("Expired", body);
        }
        else
        {
            Assert.DoesNotContain(invitation.Email, body);
        }
    }

    [Theory]
    [InlineData("active", HttpStatusCode.OK)]
    [InlineData("inactive account", HttpStatusCode.Forbidden)]
    [InlineData("inactive type", HttpStatusCode.Forbidden)]
    [InlineData("unconfirmed", HttpStatusCode.Forbidden)]
    [InlineData("staff recipient", HttpStatusCode.BadRequest)]
    [InlineData("platform historical", HttpStatusCode.OK)]
    public async Task RecipientCatalogueEnforcesCallerAndTargetEligibility(string scenario, HttpStatusCode expected)
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = ClaimsControllerTests.CreateApp(database);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationUser recipient = await ClaimsControllerTests.AddUser(context, userTypeCode: scenario == "staff recipient" ? AppConstants.UserTypes.StaffCode : AppConstants.UserTypes.CustomerCode);
        recipient.Active = scenario != "inactive account" && scenario != "platform historical";
        recipient.EmailConfirmed = scenario != "unconfirmed";
        recipient.NormalizedEmail = "READER@EXAMPLE.INVALID";
        if (scenario == "inactive type")
        {
            UserType userType = await context.UserTypes.SingleAsync(x => x.Id == recipient.UserTypeId);
            userType.Active = false;
        }

        ApplicationRole role = await context.Roles.SingleAsync(x => x.Code == AppConstants.Roles.MemberCode);
        InvitationStatus pending = await context.InvitationStatuses.SingleAsync(x => x.Code == AppConstants.InvitationStatuses.PendingCode);
        Organisation organisation = new() { Name = "Recipient catalogue" };
        OrganisationInvitation invitation = new() { Organisation = organisation, Role = role, InvitationStatus = pending, Email = recipient.NormalizedEmail, TokenHash = new byte[32], ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1) };
        context.OrganisationInvitations.Add(invitation);

        ApplicationUser caller = recipient;
        string endpoint = "get-my-invitations";
        string query = $"organisationId={organisation.Id}&searchTerm=catalogue&pageSize=1";
        if (scenario == "platform historical")
        {
            caller = await ClaimsControllerTests.AddUser(context, "catalogue-staff", AppConstants.UserTypes.StaffCode);
            context.UserClaims.Add(new ApplicationUserClaim { UserId = caller.Id, ClaimType = AppConstants.Administration.ClaimType, ClaimValue = AppConstants.InvitationEndpoints.GetUserInvitations, Active = true });
            endpoint = "get-user-invitations";
            query += $"&userId={recipient.Id}";
        }

        await context.SaveChangesAsync();
        await ClaimsControllerTests.Authenticate(app, client, caller);
        using HttpResponseMessage response = await client.GetAsync($"/api/organisation-invitation/{endpoint}?{query}");

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            using System.Text.Json.JsonDocument json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            System.Text.Json.JsonElement data = json.RootElement.GetProperty("data");
            System.Text.Json.JsonElement item = Assert.Single(data.GetProperty("items").EnumerateArray());
            Assert.Equal(invitation.Id, item.GetProperty("invitationId").GetString());
            Assert.Equal("Expired", item.GetProperty("invitationStatus").GetString());
            Assert.Equal(1, data.GetProperty("metaData").GetProperty("totalCount").GetInt64());
        }
    }

    [Fact]
    public async Task InvitationServiceAndBackgroundTaskResolveThroughDependencyInjection()
    {
        using SqliteTestDatabase database = new();
        await using WebApplication app = ClaimsControllerTests.CreateApp(database);
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IOrganisationInvitationService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<SendOrganisationInvitationEmailTask>());
    }
}