using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Nexora.Data.SeedData;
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
using SqlServerTheory = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerTheoryAttribute;
using SqlServerFact = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerFactAttribute;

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

    [SqlServerTheory]
    [InlineData(AppConstants.InvitationEndpoints.CreateInvitation, HttpStatusCode.Created)]
    [InlineData(AppConstants.InvitationEndpoints.CreateInvitations, HttpStatusCode.Created)]
    [InlineData(AppConstants.InvitationEndpoints.GetInvitations, HttpStatusCode.OK)]
    [InlineData(AppConstants.InvitationEndpoints.ValidateInvitation, HttpStatusCode.OK)]
    [InlineData(AppConstants.InvitationEndpoints.AcceptInvitation, HttpStatusCode.OK)]
    [InlineData(AppConstants.InvitationEndpoints.DeclineInvitation, HttpStatusCode.OK)]
    [InlineData(AppConstants.InvitationEndpoints.RevokeInvitation, HttpStatusCode.OK)]
    [InlineData(AppConstants.InvitationEndpoints.ResendInvitation, HttpStatusCode.OK)]
    [InlineData(AppConstants.InvitationEndpoints.GetInvitationStatistics, HttpStatusCode.OK)]
    [InlineData(AppConstants.InvitationEndpoints.GetOrganisationInvitations, HttpStatusCode.OK)]
    public async Task InvitationEndpointReturnsTheExpectedResultAndPersistsOnlyItsIntendedChanges(string endpoint, HttpStatusCode expected)
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraInvitationHttp_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext database = new(options);
        try
        {
            await database.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(database);
            Organisation organisation = new() { Name = "HTTP invitation organisation" };
            ApplicationRole member = await database.Roles.SingleAsync(x => x.Code == AppConstants.Roles.MemberCode);
            InvitationStatus pending = await database.InvitationStatuses.SingleAsync(x => x.Code == AppConstants.InvitationStatuses.PendingCode);
            const string token = "http-invitation-test-token";
            byte[] originalHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
            DateTimeOffset originalExpiry = DateTimeOffset.UtcNow.AddHours(1);
            OrganisationInvitation invitation = new()
            {
                Organisation = organisation, Role = member, InvitationStatus = pending, Email = "INVITED@EXAMPLE.INVALID",
                TokenHash = originalHash, ExpiresAt = originalExpiry
            };
            database.OrganisationInvitations.Add(invitation);
            await database.SaveChangesAsync();

            OrganisationControllerTests.RecordingQueue queue = new();
            await using WebApplication app = OrganisationControllerTests.CreateApp(queue, builder =>
                builder.Configuration["ConnectionStrings:Nexora"] = connection.ConnectionString);
            await app.StartAsync();
            using HttpClient client = app.GetTestClient();
            bool publicEndpoint = endpoint is AppConstants.InvitationEndpoints.ValidateInvitation
                or AppConstants.InvitationEndpoints.AcceptInvitation or AppConstants.InvitationEndpoints.DeclineInvitation;
            HttpMethod method = endpoint switch
            {
                AppConstants.InvitationEndpoints.GetInvitations or AppConstants.InvitationEndpoints.GetInvitationStatistics
                    or AppConstants.InvitationEndpoints.GetOrganisationInvitations => HttpMethod.Get,
                AppConstants.InvitationEndpoints.RevokeInvitation or AppConstants.InvitationEndpoints.ResendInvitation => HttpMethod.Patch,
                _ => HttpMethod.Post
            };
            object request = endpoint switch
            {
                AppConstants.InvitationEndpoints.CreateInvitation => new CreateInvitationRequest
                {
                    OrganisationId = organisation.Id, RoleId = member.Id, Email = "single@example.invalid"
                },
                AppConstants.InvitationEndpoints.CreateInvitations => new CreateInvitationsRequest
                {
                    OrganisationId = organisation.Id, Invitations =
                    [
                        new InvitationRequest { RoleId = member.Id, Email = "first@example.invalid" },
                        new InvitationRequest { RoleId = member.Id, Email = "second@example.invalid" }
                    ]
                },
                AppConstants.InvitationEndpoints.AcceptInvitation => new AcceptInvitationRequest
                {
                    InvitationId = invitation.Id, Token = token, FirstName = "Invited", LastName = "Customer",
                    Password = "Http-invitation!234", ConfirmPassword = "Http-invitation!234"
                },
                AppConstants.InvitationEndpoints.RevokeInvitation or AppConstants.InvitationEndpoints.ResendInvitation =>
                    new InvitationIdRequest { InvitationId = invitation.Id },
                _ => new InvitationTokenRequest { InvitationId = invitation.Id, Token = token }
            };
            string path = $"/api/organisation-invitation/{endpoint}";
            string query = method == HttpMethod.Get ? $"?organisationId={organisation.Id}" : string.Empty;
            if (!publicEndpoint)
            {
                ApplicationUser caller = await ClaimsControllerTests.AddUser(database, "invitation-http-staff", AppConstants.UserTypes.StaffCode);
                await ClaimsControllerTests.Authenticate(app, client, caller);
                using HttpRequestMessage deniedRequest = new(method, path + query);
                if (method != HttpMethod.Get)
                {
                    deniedRequest.Content = JsonContent.Create(request);
                }

                using HttpResponseMessage denied = await client.SendAsync(deniedRequest);
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
                database.UserClaims.Add(new ApplicationUserClaim
                {
                    UserId = caller.Id, ClaimType = AppConstants.Administration.ClaimType, ClaimValue = endpoint, Active = true
                });
                await database.SaveChangesAsync();
            }

            using HttpRequestMessage invalidRequest = new(method, method == HttpMethod.Get ? path + "?organisationId=invalid" : path);
            if (method != HttpMethod.Get)
            {
                invalidRequest.Content = JsonContent.Create(new InvitationIdRequest());
            }

            using HttpResponseMessage invalid = await client.SendAsync(invalidRequest);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

            using HttpRequestMessage validRequest = new(method, path + query);
            if (method != HttpMethod.Get)
            {
                validRequest.Content = JsonContent.Create(request);
            }

            using HttpResponseMessage response = await client.SendAsync(validRequest);
            Assert.Equal(expected, response.StatusCode);
            string body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain(token, body, StringComparison.Ordinal);
            Assert.DoesNotContain("tokenHash", body, StringComparison.OrdinalIgnoreCase);
            using JsonDocument json = JsonDocument.Parse(body);
            JsonElement data = json.RootElement.GetProperty("data");
            OrganisationInvitation stored = await database.OrganisationInvitations.AsNoTracking().Include(x => x.InvitationStatus).SingleAsync(x => x.Id == invitation.Id);
            string expectedStatus = endpoint switch
            {
                AppConstants.InvitationEndpoints.AcceptInvitation => AppConstants.InvitationStatuses.AcceptedCode,
                AppConstants.InvitationEndpoints.DeclineInvitation => AppConstants.InvitationStatuses.DeclinedCode,
                AppConstants.InvitationEndpoints.RevokeInvitation => AppConstants.InvitationStatuses.RevokedCode,
                _ => AppConstants.InvitationStatuses.PendingCode
            };
            Assert.Equal(expectedStatus, stored.InvitationStatus.Code);

            int added = endpoint == AppConstants.InvitationEndpoints.CreateInvitations ? 2 : endpoint == AppConstants.InvitationEndpoints.CreateInvitation ? 1 : 0;
            Assert.Equal(1 + added, await database.OrganisationInvitations.CountAsync());
            Assert.Equal(endpoint == AppConstants.InvitationEndpoints.ResendInvitation ? 1 : added, queue.Enqueued);

            switch (endpoint)
            {
                case AppConstants.InvitationEndpoints.CreateInvitation:
                    Assert.True(await database.OrganisationInvitations.AnyAsync(x => x.Id == data.GetString() && x.Email == "SINGLE@EXAMPLE.INVALID" && x.RoleId == member.Id));
                    break;
                case AppConstants.InvitationEndpoints.CreateInvitations:
                    Assert.Equal(2, data.GetInt32());
                    Assert.Equal(2, await database.OrganisationInvitations.CountAsync(x => x.RoleId == member.Id && x.Id != invitation.Id));
                    break;
                case AppConstants.InvitationEndpoints.GetInvitations:
                    Assert.Equal(invitation.Id, Assert.Single(data.GetProperty("items").EnumerateArray()).GetProperty("invitationId").GetString());
                    break;
                case AppConstants.InvitationEndpoints.ValidateInvitation:
                    Assert.Equal(invitation.Id, data.GetProperty("invitationId").GetString());
                    Assert.False(data.GetProperty("userExists").GetBoolean());
                    Assert.Null(stored.AcceptedAt);
                    break;
                case AppConstants.InvitationEndpoints.AcceptInvitation:
                    Assert.Equal(organisation.Id, data.GetString());
                    Assert.NotNull(stored.AcceptedAt);
                    OrganisationMembership membership = await database.OrganisationMemberships.SingleAsync(x => x.OrganisationId == organisation.Id && x.Active);
                    Assert.True(await database.Customers.AnyAsync(x => x.UserId == membership.UserId));
                    Assert.True(await database.UserRoles.AnyAsync(x => x.OrganisationMembershipId == membership.Id && x.RoleId == member.Id));
                    break;
                case AppConstants.InvitationEndpoints.ResendInvitation:
                    Assert.Equal(invitation.Id, data.GetString());
                    Assert.True(stored.ExpiresAt > originalExpiry);
                    Assert.False(stored.TokenHash.SequenceEqual(originalHash));
                    break;
                case AppConstants.InvitationEndpoints.GetInvitationStatistics:
                    Assert.Equal(1L, data.GetProperty("pendingInvitations").GetInt64());
                    Assert.Equal(1L, data.GetProperty("totalInvitations").GetInt64());
                    break;
                case AppConstants.InvitationEndpoints.GetOrganisationInvitations:
                    JsonElement item = Assert.Single(data.GetProperty("items").EnumerateArray());
                    Assert.Equal(organisation.Id, item.GetProperty("organisationId").GetString());
                    Assert.Equal(invitation.Id, Assert.Single(item.GetProperty("invitations").EnumerateArray()).GetProperty("invitationId").GetString());
                    break;
                default:
                    Assert.False(string.IsNullOrWhiteSpace(data.GetString()));
                    break;
            }
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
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