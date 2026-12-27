using System.Security.Claims;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Nexora.Data.Interfaces;
using Nexora.Models.Configurations;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Enums;
using Shared.Application.Services;
using SqlServerTheory = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerTheoryAttribute;
using System.Data.Common;
using FluentValidation;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Api.Controllers;
using Nexora.Api.Extensions;
using Nexora.BackgroundTasks.Interfaces;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.Data.SeedData;
using Nexora.IntegrationTests.Data.Context;
using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.SubscriptionManagement;
using Shared.Application.BackgroundTasks;
using Shared.Application.Interfaces;
using Xunit;
using SqlServerFact = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerFactAttribute;

namespace Nexora.IntegrationTests.Api.Controllers;

public sealed class OrganisationControllerTests
{
    private const string RegistrationUrl = "/api/organisation/create-organisation";

    [SqlServerFact]
    public async Task AnonymousRegistrationCommitsIdentityOwnerSubscriptionAndQrUsageBeforeQueueingEmail()
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraOrganisationTests_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext database = new(options);
        try
        {
            await database.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(database);
            int genderId = checked((int)await database.Genders.OrderBy(x => x.Id).Select(x => x.Id).FirstAsync());
            CreateOrganisationRequest request = Registration(genderId);
            RegistrationQueue queue = new(() => new NexoraDbContext(options));
            await using WebApplication app = CreateApp(queue, connectionString: connection.ConnectionString);
            await app.StartAsync();

            using HttpClient client = app.GetTestClient();
            DateTimeOffset submittedAt = DateTimeOffset.UtcNow;
            using HttpResponseMessage response = await client.PostAsJsonAsync(RegistrationUrl, request);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            string organisationId = Assert.IsType<string>(body.RootElement.GetProperty("data").GetString());

            await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
            UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            ApplicationUser user = Assert.IsType<ApplicationUser>(await users.FindByEmailAsync(request.Email));
            Assert.True(await users.CheckPasswordAsync(user, request.Password));
            Assert.Equal(request.Email, user.UserName);
            Assert.Equal(genderId, user.GenderId);
            Assert.Equal(SeedingConstants.UserTypes.CustomerCode, await database.UserTypes.Where(x => x.Id == user.UserTypeId).Select(x => x.Code).SingleAsync());
            Assert.Single(await database.Customers.Where(x => x.UserId == user.Id).ToListAsync());

            OrganisationMembership owner = await database.OrganisationMemberships.AsNoTracking()
                .Include(x => x.Organisation).SingleAsync(x => x.UserId == user.Id);
            Assert.Equal(organisationId, owner.OrganisationId);
            Assert.Equal(request.Name, owner.Organisation.Name);
            Assert.True(owner.Active);
            Assert.True(owner.IsCurrent);
            ApplicationUserRole ownerRole = await database.UserRoles.AsNoTracking().Include(x => x.Role).ThenInclude(x => x.RoleType)
                .SingleAsync(x => x.UserId == user.Id);
            Assert.Equal(owner.Id, ownerRole.OrganisationMembershipId);
            Assert.Equal(AppConstants.Roles.OwnerCode, ownerRole.Role.Code);
            Assert.Equal(AppConstants.RoleTypes.OrganisationCode, ownerRole.Role.RoleType.Code);
            Assert.Equal(user.Id, Assert.Single(queue.Requests).UserId);
            Assert.True(queue.ObservedCommittedRegistration);

            Subscription subscription = await database.Subscriptions.AsNoTracking().Include(x => x.Plan).ThenInclude(x => x.Entitlement)
                .Include(x => x.Status).SingleAsync();
            Assert.Equal(organisationId, subscription.OrganisationId);
            Assert.Equal(SeedingConstants.Plans.FreeCode, subscription.Plan.Code);
            Assert.True(subscription.Plan.Active);
            Assert.Equal(SeedingConstants.SubscriptionStatuses.ActiveCode, subscription.Status.Code);
            Assert.True(subscription.Status.Active);
            Assert.True(subscription.IsCurrent);
            Assert.True(subscription.Active);
            Assert.Null(subscription.EndsAt);
            Assert.InRange(subscription.StartsAt, submittedAt, DateTimeOffset.UtcNow);

            PlanEntitlement entitlement = Assert.IsType<PlanEntitlement>(subscription.Plan.Entitlement);
            Assert.Equal(subscription.PlanId, entitlement.PlanId);
            Assert.True(entitlement.Active);
            Assert.Equal(5L, entitlement.MaxStaticQrCodes);
            Assert.Equal(2L, entitlement.MaxDynamicQrCodes);
            Assert.False(entitlement.AdvancedAnalyticsEnabled);

            OrganisationQrUsage usage = await database.OrganisationQrUsages.AsNoTracking().SingleAsync();
            Assert.Equal(organisationId, usage.OrganisationId);
            Assert.Equal(0L, usage.StaticCount);
            Assert.Equal(0L, usage.DynamicCount);
            Assert.True(usage.Active);
            Assert.False(await database.SubscriptionHistories.AnyAsync());

            Organisation reloaded = await database.Organisations.AsNoTracking().Include(x => x.Memberships)
                .Include(x => x.Subscriptions).Include(x => x.QrUsage).SingleAsync();
            Assert.Equal(organisationId, reloaded.Id);
            OrganisationMembership organisationMembership = Assert.Single(reloaded.Memberships);
            Assert.Equal(owner.Id, organisationMembership.Id);
            Assert.Equal(user.Id, organisationMembership.UserId);
            Assert.Equal(organisationId, organisationMembership.OrganisationId);

            ApplicationUser reloadedUser = await database.Users.AsNoTracking().Include(x => x.OrganisationMemberships).SingleAsync();
            Assert.Equal(user.Id, reloadedUser.Id);
            OrganisationMembership userMembership = Assert.Single(reloadedUser.OrganisationMemberships);
            Assert.Equal(owner.Id, userMembership.Id);
            Assert.Equal(user.Id, userMembership.UserId);
            Assert.Equal(organisationId, userMembership.OrganisationId);
            Assert.Equal(1, await database.OrganisationMemberships.CountAsync(x => x.OrganisationId == organisationId && x.UserId == user.Id));

            Assert.Equal(subscription.Id, Assert.Single(reloaded.Subscriptions).Id);
            Assert.Equal(usage.Id, Assert.IsType<OrganisationQrUsage>(reloaded.QrUsage).Id);

            using HttpResponseMessage duplicate = await client.PostAsJsonAsync(RegistrationUrl, request);
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            Assert.Equal(1, await database.Organisations.CountAsync());
            Assert.Equal(1, await database.OrganisationMemberships.CountAsync());
            Assert.Equal(1, await database.Subscriptions.CountAsync());
            Assert.Equal(1, await database.OrganisationQrUsages.CountAsync());
            Assert.Single(queue.Requests);
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }

    [Theory]
    [InlineData("missing owner", HttpStatusCode.NotFound)]
    [InlineData("inactive owner", HttpStatusCode.BadRequest)]
    [InlineData("inactive role type", HttpStatusCode.BadRequest)]
    [InlineData("platform role type", HttpStatusCode.BadRequest)]
    [InlineData("invalid name", HttpStatusCode.BadRequest)]
    [InlineData("invalid password", HttpStatusCode.BadRequest)]
    [InlineData("client platform role", HttpStatusCode.BadRequest)]
    [InlineData("client staff type", HttpStatusCode.BadRequest)]
    public async Task InvalidRegistrationLeavesNoAccountOrRoleAssignment(string scenario, HttpStatusCode expected)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext database = fixture.CreateContext();
        CreateOrganisationRequest request = Registration(await AddGender(database));
        ApplicationRole owner = await database.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        switch (scenario)
        {
            case "missing owner":
                await database.Roles.Where(x => x.Id == owner.Id).ExecuteDeleteAsync();
                break;
            case "inactive owner":
                await database.Roles.Where(x => x.Id == owner.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, false));
                break;
            case "inactive role type":
                await database.RoleTypes.Where(x => x.Id == owner.RoleTypeId).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, false));
                break;
            case "platform role type":
                long platform = await database.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
                await database.Roles.Where(x => x.Id == owner.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RoleTypeId, platform));
                break;
            case "invalid name":
                request.Name = " ";
                break;
            case "invalid password":
                request.Password = "weak";
                break;
        }

        Dictionary<string, object?> payload = new()
        {
            ["name"] = request.Name, ["firstName"] = request.FirstName, ["lastName"] = request.LastName, ["email"] = request.Email,
            ["password"] = request.Password, ["phoneNumber"] = request.PhoneNumber, ["genderId"] = request.GenderId
        };
        if (scenario == "client platform role")
        {
            payload["roleId"] = await database.Roles.Where(x => x.Code == SeedingConstants.Roles.SuperAdminCode).Select(x => x.Id).SingleAsync();
        }

        if (scenario == "client staff type")
        {
            payload["userTypeId"] = await database.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.StaffCode).Select(x => x.Id).SingleAsync();
        }

        RegistrationQueue queue = new();
        await using WebApplication app = CreateApp(queue, () => fixture.CreateContext());
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage response = await client.PostAsJsonAsync(RegistrationUrl, payload);
        Assert.Equal(expected, response.StatusCode);
        await AssertEmpty(database, queue);
    }

    [Theory]
    [InlineData("missing plan")]
    [InlineData("inactive plan")]
    [InlineData("missing entitlement")]
    [InlineData("inactive entitlement")]
    [InlineData("missing status")]
    [InlineData("inactive status")]
    public async Task InvalidSubscriptionReferenceDataRejectsRegistration(string scenario)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext database = fixture.CreateContext();
        CreateOrganisationRequest request = Registration(await AddGender(database));
        IQueryable<PlanEntitlement> entitlements = database.PlanEntitlements.Where(x => x.Plan.Code == SeedingConstants.Plans.FreeCode);
        IQueryable<Plan> plans = database.Plans.Where(x => x.Code == SeedingConstants.Plans.FreeCode);
        IQueryable<SubscriptionStatus> statuses = database.SubscriptionStatuses.Where(x => x.Code == SeedingConstants.SubscriptionStatuses.ActiveCode);
        switch (scenario)
        {
            case "missing plan":
                Assert.Equal(1, await entitlements.ExecuteDeleteAsync());
                Assert.Equal(1, await plans.ExecuteDeleteAsync());
                break;
            case "inactive plan":
                Assert.Equal(1, await plans.ExecuteUpdateAsync(x => x.SetProperty(p => p.Active, false)));
                break;
            case "missing entitlement":
                Assert.Equal(1, await entitlements.ExecuteDeleteAsync());
                break;
            case "inactive entitlement":
                Assert.Equal(1, await entitlements.ExecuteUpdateAsync(x => x.SetProperty(p => p.Active, false)));
                break;
            case "missing status":
                Assert.Equal(1, await statuses.ExecuteDeleteAsync());
                break;
            case "inactive status":
                Assert.Equal(1, await statuses.ExecuteUpdateAsync(x => x.SetProperty(p => p.Active, false)));
                break;
        }

        RegistrationQueue queue = new();
        await using WebApplication app = CreateApp(queue, () => fixture.CreateContext());
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage response = await client.PostAsJsonAsync(RegistrationUrl, request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertEmpty(database, queue);
    }

    [Theory]
    [InlineData(null, 2L, false)]
    [InlineData(5L, 0L, false)]
    [InlineData(5L, 2L, true)]
    public async Task RegistrationUsesConfiguredFreePlanEntitlements(long? staticLimit, long dynamicLimit, bool advancedAnalytics)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext database = fixture.CreateContext();
        CreateOrganisationRequest request = Registration(await AddGender(database));
        Assert.Equal(1, await database.PlanEntitlements.Where(x => x.Plan.Code == SeedingConstants.Plans.FreeCode)
            .ExecuteUpdateAsync(x => x.SetProperty(p => p.MaxStaticQrCodes, staticLimit)
                .SetProperty(p => p.MaxDynamicQrCodes, dynamicLimit).SetProperty(p => p.AdvancedAnalyticsEnabled, advancedAnalytics)));

        RegistrationQueue queue = new();
        await using WebApplication app = CreateApp(queue, () => fixture.CreateContext());
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        using HttpResponseMessage response = await client.PostAsJsonAsync(RegistrationUrl, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Subscription subscription = await database.Subscriptions.AsNoTracking().Include(x => x.Plan).ThenInclude(x => x.Entitlement).SingleAsync();
        Assert.Equal(SeedingConstants.Plans.FreeCode, subscription.Plan.Code);
        PlanEntitlement entitlement = Assert.IsType<PlanEntitlement>(subscription.Plan.Entitlement);
        Assert.Equal((staticLimit, (long?)dynamicLimit, advancedAnalytics),
            (entitlement.MaxStaticQrCodes, entitlement.MaxDynamicQrCodes, entitlement.AdvancedAnalyticsEnabled));
    }

    [Theory]
    [InlineData("AspNetUsers")]
    [InlineData("Customers")]
    [InlineData("Organisations")]
    [InlineData("OrganisationMemberships")]
    [InlineData("Subscriptions")]
    [InlineData("OrganisationQrUsages")]
    public async Task RegistrationInsertFailureRollsBackTheEntireRegistration(string table)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext database = fixture.CreateContext();
        CreateOrganisationRequest request = Registration(await AddGender(database));
        RegistrationQueue queue = new();
        RejectRegistrationInsert interceptor = new(table);
        await using WebApplication app = CreateApp(queue, () => fixture.CreateContext(interceptors: [interceptor]));
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();

        DbUpdateException error = await Assert.ThrowsAsync<DbUpdateException>(() => service.CreateOrganisation(request));
        Assert.Equal($"Controlled insert failure for {table}.", error.InnerException?.Message);
        await AssertEmpty(database, queue);
    }

    [Fact]
    public async Task CommitFailureRollsBackUserOrganisationMembershipAndEmail()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext database = fixture.CreateContext();
        CreateOrganisationRequest request = Registration(await AddGender(database));
        RegistrationQueue queue = new();
        await using WebApplication app = CreateApp(queue, () => fixture.CreateContext(interceptors: [new RejectRegistrationCommit()]));
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateOrganisation(request));
        Assert.Equal("Controlled registration commit failure.", error.Message);
        await AssertEmpty(database, queue);
    }

    [SqlServerFact]
    public async Task OrganisationManagementUsesSeededScopesAndPersistsMembershipChanges()
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraOrganisationManagement_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext database = new(options);
        try
        {
            await database.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(database);
            await SeedApplicationData.EnsurePopulated(database);
            Assert.Single(await database.SeedHistory.Where(x => x.Code == SeedingConstants.Operations.OrganisationMembershipPermissionsV1.Code).ToListAsync());
            Assert.Equal(2, await database.MenuClaims.CountAsync(x => x.ClaimValue == "get-organisation-members"));

            ApplicationUser staff = await ClaimsControllerTests.AddUser(database, "organisation-staff", SeedingConstants.UserTypes.StaffCode);
            ApplicationUser owner = await ClaimsControllerTests.AddUser(database, "organisation-owner");
            ApplicationUser member = await ClaimsControllerTests.AddUser(database, "organisation-member");
            ApplicationRole platformRole = await database.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SuperAdminCode);
            ApplicationRole ownerRole = await database.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
            ApplicationRole memberRole = await database.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.MemberCode);
            Organisation organisation = new() { Name = "Managed organisation" };
            Organisation other = new() { Name = "Other organisation", Active = false };
            OrganisationMembership ownerMembership = new() { User = owner, Organisation = organisation, IsCurrent = true };
            OrganisationMembership memberMembership = new() { User = member, Organisation = organisation, IsCurrent = true };
            OrganisationMembership otherMembership = new() { User = member, Organisation = other, Active = false };
            database.UserRoles.AddRange(
                new ApplicationUserRole { User = staff, Role = platformRole },
                new ApplicationUserRole { User = owner, Role = ownerRole, OrganisationMembership = ownerMembership },
                new ApplicationUserRole { User = member, Role = memberRole, OrganisationMembership = memberMembership },
                new ApplicationUserRole { User = member, Role = memberRole, OrganisationMembership = otherMembership });
            Plan plan = await database.Plans.SingleAsync(x => x.Code == SeedingConstants.Plans.FreeCode);
            long status = await database.SubscriptionStatuses.Where(x => x.Code == SeedingConstants.SubscriptionStatuses.ActiveCode).Select(x => x.Id).SingleAsync();
            organisation.Subscriptions.Add(new Subscription { Plan = plan, SubscriptionStatusId = status, StartsAt = DateTimeOffset.UtcNow, IsCurrent = true });
            await database.SaveChangesAsync();

            await using WebApplication app = CreateApp(new RegistrationQueue(), connectionString: connection.ConnectionString);
            await app.StartAsync();
            using HttpClient client = app.GetTestClient();
            const string prefix = "/api/organisation/";
            using HttpResponseMessage anonymous = await client.GetAsync(prefix + "get-organisations");
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

            await ClaimsControllerTests.Authenticate(app, client, staff);
            using HttpResponseMessage listing = await client.GetAsync(prefix + $"get-organisations?active=true&searchTerm=Managed&planId={plan.Id}&subscriptionStatusId={status}&pageSize=1");
            Assert.Equal(HttpStatusCode.OK, listing.StatusCode);
            PagedResponse<OrganisationResponse> organisations = Assert.IsType<PagedResponse<OrganisationResponse>>((await listing.Content.ReadFromJsonAsync<SuccessResponse<PagedResponse<OrganisationResponse>>>())?.Data);
            OrganisationResponse found = Assert.Single(Assert.IsAssignableFrom<IEnumerable<OrganisationResponse>>(organisations.Items));
            Assert.Equal(organisation.Id, found.OrganisationId);
            Assert.Equal(2, found.TotalMembers);
            Assert.Equal(2, found.ActiveMembers);
            Assert.Equal(1, (organisations.MetaData ?? throw new InvalidOperationException("Pagination metadata was missing.")).TotalCount);
            Assert.All(found.Members, x => Assert.Equal(organisation.Id, x.OrganisationId));

            using HttpResponseMessage invalid = await client.GetAsync(prefix + "get-organisations?startDate=2026-03-02&endDate=2026-03-01");
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            using HttpResponseMessage statistics = await client.GetAsync(prefix + "get-organisation-statistics");
            Assert.Equal(HttpStatusCode.OK, statistics.StatusCode);
            OrganisationStatisticsResponse totals = Assert.IsType<OrganisationStatisticsResponse>((await statistics.Content.ReadFromJsonAsync<SuccessResponse<OrganisationStatisticsResponse>>())?.Data);
            Assert.Equal(2, totals.TotalOrganisations);
            Assert.Equal(1, totals.ActiveOrganisations);
            Assert.Equal(1, totals.InactiveOrganisations);
            Assert.Equal(3, totals.TotalMembers);
            Assert.Equal(2, totals.ActiveMembers);
            Assert.Equal(1, totals.InactiveMembers);
            Assert.Equal(1, totals.TotalOwners);
            Assert.Equal(0, totals.TotalAdmins);
            Assert.Equal(2, totals.TotalRegularMembers);

            await ClaimsControllerTests.Authenticate(app, client, owner, organisation.Id);
            using HttpResponseMessage denied = await client.GetAsync(prefix + "get-organisation-statistics");
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            using HttpResponseMessage crossOrganisation = await client.GetAsync(prefix + $"get-organisation-members?organisationId={other.Id}");
            Assert.Equal(HttpStatusCode.Forbidden, crossOrganisation.StatusCode);
            using HttpResponseMessage members = await client.GetAsync(prefix + $"get-organisation-members?organisationId={organisation.Id}&roleId={memberRole.Id}");
            Assert.Equal(HttpStatusCode.OK, members.StatusCode);
            PagedResponse<OrganisationMemberResponse> page = Assert.IsType<PagedResponse<OrganisationMemberResponse>>((await members.Content.ReadFromJsonAsync<SuccessResponse<PagedResponse<OrganisationMemberResponse>>>())?.Data);
            Assert.Equal(memberMembership.Id, Assert.Single(Assert.IsAssignableFrom<IEnumerable<OrganisationMemberResponse>>(page.Items)).MembershipId);
            using HttpResponseMessage missingMember = await client.GetAsync(prefix + $"get-organisation-member?organisationId={organisation.Id}&membershipId={otherMembership.Id}");
            Assert.Equal(HttpStatusCode.NotFound, missingMember.StatusCode);

            GetOrganisationMemberRequest target = new() { OrganisationId = organisation.Id, MembershipId = memberMembership.Id };
            using HttpResponseMessage toggled = await client.PatchAsJsonAsync(prefix + "toggle-organisation-member-status", target);
            Assert.Equal(HttpStatusCode.OK, toggled.StatusCode);
            OrganisationMembership inactive = await database.OrganisationMemberships.AsNoTracking().SingleAsync(x => x.Id == memberMembership.Id);
            Assert.False(inactive.Active);
            Assert.False(inactive.IsCurrent);
            using HttpResponseMessage detail = await client.GetAsync(prefix + $"get-organisation-member?organisationId={organisation.Id}&membershipId={memberMembership.Id}");
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
            OrganisationMemberResponse details = Assert.IsType<OrganisationMemberResponse>((await detail.Content.ReadFromJsonAsync<SuccessResponse<OrganisationMemberResponse>>())?.Data);
            Assert.False(details.MembershipActive);
            using HttpResponseMessage activated = await client.PatchAsJsonAsync(prefix + "toggle-organisation-member-status", target);
            Assert.Equal(HttpStatusCode.OK, activated.StatusCode);

            GetOrganisationRequest leave = new() { OrganisationId = organisation.Id };
            using HttpResponseMessage lastOwner = await client.PatchAsJsonAsync(prefix + "leave-organisation", leave);
            Assert.Equal(HttpStatusCode.Conflict, lastOwner.StatusCode);

            await database.OrganisationMemberships.Where(x => x.Id == memberMembership.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.IsCurrent, true));
            await ClaimsControllerTests.Authenticate(app, client, member, organisation.Id);
            using HttpResponseMessage memberDenied = await client.GetAsync(prefix + $"get-organisation-members?organisationId={organisation.Id}");
            Assert.Equal(HttpStatusCode.Forbidden, memberDenied.StatusCode);
            using HttpResponseMessage left = await client.PatchAsJsonAsync(prefix + "leave-organisation", leave);
            Assert.Equal(HttpStatusCode.OK, left.StatusCode);
            OrganisationMembership departed = await database.OrganisationMemberships.AsNoTracking().SingleAsync(x => x.Id == memberMembership.Id);
            Assert.False(departed.Active);
            Assert.False(departed.IsCurrent);
            Assert.True(await database.OrganisationMemberships.AnyAsync(x => x.Id == ownerMembership.Id && x.Active && x.IsCurrent));
            Assert.True(await database.OrganisationMemberships.AnyAsync(x => x.Id == otherMembership.Id && !x.Active));
            Assert.True(await database.Users.AnyAsync(x => x.Id == member.Id));
            Assert.True(await database.UserRoles.AnyAsync(x => x.OrganisationMembershipId == memberMembership.Id && x.RoleId == memberRole.Id));
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }


    [Fact]
    public async Task OrganisationOperationsAppearInOpenApiWithMatchingNames()
    {
        await using WebApplication app = CreateApp(new RegistrationQueue());
        app.Services.GetRequiredService<AutoMapper.IMapper>().ConfigurationProvider.AssertConfigurationIsValid();
        ISwaggerProvider swagger = app.Services.GetRequiredService<ISwaggerProvider>();
        OpenApiDocument document = swagger.GetSwagger("v1");
        foreach (string endpoint in new[] { "get-organisations", "get-organisation-members", "get-organisation-member",
                     "toggle-organisation-member-status", "leave-organisation", "get-organisation-statistics" })
        {
            OpenApiOperation operation = Assert.Single(document.Paths[$"/api/organisation/{endpoint}"].Operations!).Value;
            Assert.Equal(endpoint, operation.OperationId);
            Assert.False(string.IsNullOrWhiteSpace(operation.Description));
            Assert.Contains("200", operation.Responses!.Keys);
            Assert.Contains("403", operation.Responses.Keys);
        }
    }

    [Fact]
    public async Task OrganisationValidatorsRejectMalformedFilters()
    {
        await using WebApplication app = CreateApp(new RegistrationQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IValidator<GetOrganisationsRequest> organisations = scope.ServiceProvider.GetRequiredService<IValidator<GetOrganisationsRequest>>();
        IValidator<GetOrganisationMembersRequest> members = scope.ServiceProvider.GetRequiredService<IValidator<GetOrganisationMembersRequest>>();
        IValidator<GetOrganisationMemberRequest> member = scope.ServiceProvider.GetRequiredService<IValidator<GetOrganisationMemberRequest>>();
        string id = Guid.NewGuid().ToString("D");

        Assert.True(organisations.Validate(new GetOrganisationsRequest { PlanId = id, StartDate = "2024-02-29", EndDate = "2024-02-29" }).IsValid);
        Assert.False(organisations.Validate(new GetOrganisationsRequest { StartDate = "2026-02-29" }).IsValid);
        Assert.False(organisations.Validate(new GetOrganisationsRequest { PlanId = "invalid", SubscriptionStatusId = 0 }).IsValid);
        Assert.False(organisations.Validate(new GetOrganisationsRequest { PageNumber = int.MaxValue, PageSize = 100 }).IsValid);
        Assert.False(members.Validate(new GetOrganisationMembersRequest { OrganisationId = id, PageSize = 0 }).IsValid);
        Assert.False(members.Validate(new GetOrganisationMembersRequest { OrganisationId = id, RoleId = "invalid", SearchTerm = "a\tb" }).IsValid);
        Assert.False(member.Validate(new GetOrganisationMemberRequest { OrganisationId = id, MembershipId = "invalid" }).IsValid);
    }


    private static WebApplication CreateApp(RegistrationQueue queue, Func<NexoraDbContext>? contextFactory = null, string? connectionString = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        if (connectionString is not null)
        {
            builder.Configuration["ConnectionStrings:Nexora"] = connectionString;
        }

        builder.Services.AddNexoraData().AddNexoraApi(builder.Configuration);
        builder.Services.AddControllers().AddApplicationPart(typeof(OrganisationController).Assembly);
        builder.Services.AddSingleton<IBackgroundTaskQueue>(queue);
        if (contextFactory is not null)
        {
            builder.Services.AddScoped<NexoraDbContext>(_ => contextFactory());
        }

        WebApplication app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        return app;
    }

    private static async Task<int> AddGender(NexoraDbContext context)
    {
        Gender gender = new() { Code = "TEST", Name = "Test" };
        context.Genders.Add(gender);
        await context.SaveChangesAsync();
        return checked((int)gender.Id);
    }

    private static CreateOrganisationRequest Registration(int genderId) => new()
    {
        Name = "Example Organisation",
        FirstName = "Test",
        LastName = "Owner",
        Email = "test-owner@example.test",
        PhoneNumber = "123456789",
        Password = "Test-Password-8!",
        GenderId = genderId
    };

    private static async Task AssertEmpty(NexoraDbContext database, RegistrationQueue queue)
    {
        Assert.False(await database.Users.AnyAsync());
        Assert.False(await database.Customers.AnyAsync());
        Assert.False(await database.Organisations.AnyAsync());
        Assert.False(await database.OrganisationMemberships.AnyAsync());
        Assert.False(await database.UserRoles.AnyAsync());
        Assert.False(await database.Subscriptions.AnyAsync());
        Assert.False(await database.OrganisationQrUsages.AnyAsync());
        Assert.False(await database.SubscriptionHistories.AnyAsync());
        Assert.Empty(queue.Requests);
    }

    private sealed class RejectRegistrationInsert(string table) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains($"INSERT INTO \"{table}\"", StringComparison.Ordinal))
            {
                Assert.NotNull(command.Transaction);
                throw new InvalidOperationException($"Controlled insert failure for {table}.");
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class RejectRegistrationCommit : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
            => ValueTask.FromException<InterceptionResult>(new InvalidOperationException("Controlled registration commit failure."));
    }

    private sealed class RegistrationQueue(Func<NexoraDbContext>? open = null) : IBackgroundTaskQueue
    {
        public List<CreateUserEmailRequest> Requests { get; } = [];
        public bool ObservedCommittedRegistration { get; private set; }

        public string Enqueue<TTask, TRequest>(TRequest request) where TTask : class, IBackgroundTask<TRequest>
        {
            Assert.Equal(typeof(SendCreateUserEmailTask), typeof(TTask));
            CreateUserEmailRequest message = Assert.IsType<CreateUserEmailRequest>(request);
            Requests.Add(message);
            if (open is not null)
            {
                using NexoraDbContext context = open();
                ObservedCommittedRegistration = context.OrganisationMemberships.Any(x => x.UserId == message.UserId && x.IsCurrent
                    && x.Organisation.Subscriptions.Any(s => s.IsCurrent) && x.Organisation.QrUsage != null);
            }

            return "test";
        }

        public IReadOnlyCollection<string> EnqueueRange<TTask, TRequest>(IEnumerable<TRequest> requests) where TTask : class, IBackgroundTask<TRequest> =>
            requests.Select(Enqueue<TTask, TRequest>).ToList();
    }

    internal const string StaffUrl = "/api/staff/update-staff";
    private const string OrganisationUrl = "/api/organisation/update-organisation";

    internal static Task<long> StaffTypeId(NexoraDbContext context) => context.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.StaffCode).Select(x => x.Id).SingleAsync();

    internal static Task<Result<string>> ToggleStatus(IServiceProvider services, bool staffToggle, string id) => staffToggle
        ? services.GetRequiredService<StaffService>().ToggleStaffStatus(new ToggleStaffStatusRequest { StaffId = id })
        : services.GetRequiredService<IOrganisationService>().ToggleOrganisationStatus(new ToggleOrganisationStatusRequest { OrganisationId = id });

    internal static void GrantPlatformPermission(NexoraDbContext context, ApplicationUser user, string permission) =>
        context.UserClaims.Add(new ApplicationUserClaim { UserId = user.Id, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = permission });

    internal static void SetOrganisationContext(IServiceProvider services, string userId, string? organisationId, bool authenticated = true)
    {
        Claim[] claims = organisationId is null ? [new Claim(ClaimTypes.NameIdentifier, userId)]
            : [new Claim(ClaimTypes.NameIdentifier, userId), new Claim("organisation_id", organisationId)];
        services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "test" : null))
        };
    }

    private sealed class OrganisationUpdateProbe : IOrganisationService
    {
        public Task<Result<PagedResponse<OrganisationResponse>>> GetOrganisations(GetOrganisationsRequest request) => throw new NotSupportedException();
        public Task<Result<PagedResponse<OrganisationMemberResponse>>> GetOrganisationMembers(GetOrganisationMembersRequest request) => throw new NotSupportedException();
        public Task<Result<OrganisationMemberResponse>> GetOrganisationMember(GetOrganisationMemberRequest request) => throw new NotSupportedException();
        public Task<Result<string>> ToggleOrganisationMemberStatus(GetOrganisationMemberRequest request) => throw new NotSupportedException();
        public Task<Result<string>> LeaveOrganisation(GetOrganisationRequest request) => throw new NotSupportedException();
        public Task<Result<OrganisationStatisticsResponse>> GetOrganisationStatistics() => throw new NotSupportedException();

        public UpdateOrganisationRequest? Received { get; private set; }
        public int CreateCalls { get; private set; }
        public int ToggleCalls { get; private set; }
        public int ReadCalls { get; private set; }

        public Task<Result<string>> CreateOrganisation(CreateOrganisationRequest request)
        {
            CreateCalls++;
            return Task.FromResult(Result<string>.Created(Guid.NewGuid().ToString()));
        }

        public Task<Result<string>> UpdateOrganisation(UpdateOrganisationRequest request)
        {
            Received = request;
            return Task.FromResult(Result<string>.Success(request.OrganisationId));
        }

        public Task<Result<string>> ToggleOrganisationStatus(ToggleOrganisationStatusRequest request)
        {
            ToggleCalls++;
            return Task.FromResult(Result<string>.Success(request.OrganisationId));
        }
        public Task<Result<OrganisationDetailsResponse>> GetOrganisation(GetOrganisationRequest request)
        {
            ReadCalls++;
            return Task.FromResult(Result<OrganisationDetailsResponse>.Success(new OrganisationDetailsResponse { OrganisationId = request.OrganisationId }));
        }

        public Task<Result<List<UserOrganisationResponse>>> GetUserOrganisations(string? userId = null) =>
            throw new NotSupportedException();

        public Task<Result<LoggedInUserResponse>> SelectOrganisation(GetOrganisationRequest request) =>
            throw new NotSupportedException();
    }

    internal sealed class ToggleReadGate(string table, bool transactionalOnly = false, string? alternativeTable = null) : DbCommandInterceptor
    {
        private int _reads;
        public TaskCompletionSource BothRead { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if ((!transactionalOnly || command.Transaction is not null)
                && command.CommandText.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && (command.CommandText.Contains($"FROM [{table}]", StringComparison.Ordinal)
                    || (alternativeTable is not null && command.CommandText.Contains($"FROM [{alternativeTable}]", StringComparison.Ordinal))))
            {
                int reads = Interlocked.Increment(ref _reads);
                if (reads == 2)
                {
                    BothRead.TrySetResult();
                }

                if (reads <= 2)
                {
                    await Release.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
                }
            }

            return result;
        }
    }

    internal static WebApplication CreateApp(SqliteTestDatabase fixture, RecordingQueue queue, params IInterceptor[] interceptors) =>
        CreateApp(queue, builder => builder.Services.AddScoped(provider => fixture.CreateContext(provider.GetRequiredService<ICurrentUser>(), interceptors: interceptors)));

    internal static WebApplication CreateApp(RecordingQueue queue, Action<WebApplicationBuilder> configure)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        builder.Services.AddNexoraData().AddNexoraApi(builder.Configuration);
        builder.Services.AddControllers().AddApplicationPart(typeof(StaffController).Assembly);
        configure(builder);
        builder.Services.AddSingleton<IBackgroundTaskQueue>(queue);
        WebApplication app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        return app;
    }

    internal static async Task<(ApplicationUser, Staff, Gender)> SeedStaff(NexoraDbContext database, bool withAddress, bool grantDirectly = true)
    {
        ApplicationUser caller = await ClaimsControllerTests.AddUser(database, "profile-manager", SeedingConstants.UserTypes.StaffCode);
        ApplicationRole role = await database.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
        long staffTypeId = await database.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.StaffCode).Select(x => x.Id).SingleAsync();
        Gender original = new() { Code = "ORIGINAL", Name = "Original" };
        Gender replacement = new() { Code = "REPLACEMENT", Name = "Replacement" };
        database.Genders.AddRange(original, replacement);
        ApplicationUser user = new()
        {
            UserName = "staff", Email = "staff@example.invalid", FirstName = "Original", LastName = "Name", UserTypeId = staffTypeId,
            Gender = original, PasswordHash = "test-hash", SecurityStamp = "test-security-stamp"
        };
        if (withAddress)
        {
            user.Address = new Address { Street = "Original Street", City = "Original City", HouseNumber = "10", AddressLine2 = "Suite 2" };
        }

        user.UserRoles.Add(new ApplicationUserRole { RoleId = role.Id });
        Staff staff = new() { User = user, JobTitle = "Original job" };
        database.Staff.Add(staff);
        if (grantDirectly)
        {
            database.UserClaims.Add(new ApplicationUserClaim
            {
                UserId = caller.Id, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "update-staff"
            });
        }
        else
        {
            string superAdminId = await database.Roles.Where(x => x.Code == SeedingConstants.Roles.SuperAdminCode).Select(x => x.Id).SingleAsync();
            database.UserRoles.Add(new ApplicationUserRole { UserId = caller.Id, RoleId = superAdminId });
        }

        await database.SaveChangesAsync();
        return (caller, staff, replacement);
    }

    internal static async Task<(ApplicationUser, Organisation, Organisation)> SeedOrganisations(NexoraDbContext database, bool useSeededPermission = false)
    {
        ApplicationUser caller = await ClaimsControllerTests.AddUser(database, "organisation-owner");
        ApplicationUser member = await ClaimsControllerTests.AddUser(database, "organisation-member");
        ApplicationRole owner = await database.Roles.Include(x => x.RoleType).SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        ApplicationRole memberRole = await database.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.MemberCode);
        Organisation organisation = new() { Name = "Original", Description = "Original description" };
        Organisation other = new() { Name = "Other" };
        OrganisationMembership ownerMembership = new() { User = caller, Organisation = organisation, IsCurrent = true };
        OrganisationMembership memberMembership = new() { User = member, Organisation = organisation };
        OrganisationMembership otherMembership = new() { User = caller, Organisation = other };
        database.UserRoles.AddRange(
            new ApplicationUserRole { User = caller, Role = owner, OrganisationMembership = ownerMembership },
            new ApplicationUserRole { User = member, Role = memberRole, OrganisationMembership = memberMembership },
            new ApplicationUserRole { User = caller, Role = owner, OrganisationMembership = otherMembership });
        if (useSeededPermission)
        {
            Assert.True(await database.RoleClaims.AnyAsync(x => x.RoleId == owner.Id && x.ClaimValue == "update-organisation" && x.Active));
        }
        else
        {
            database.UserClaims.AddRange(
                new ApplicationUserClaim { User = caller, OrganisationMembership = ownerMembership, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "update-organisation" },
                new ApplicationUserClaim { User = caller, OrganisationMembership = otherMembership, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "update-organisation" });
        }
        string planId = await database.Plans.Where(x => x.Code == SeedingConstants.Plans.FreeCode).Select(x => x.Id).SingleAsync();
        long statusId = await database.SubscriptionStatuses.Where(x => x.Code == SeedingConstants.SubscriptionStatuses.ActiveCode).Select(x => x.Id).SingleAsync();
        organisation.Subscriptions.Add(new Subscription { PlanId = planId, SubscriptionStatusId = statusId, StartsAt = DateTimeOffset.UtcNow, IsCurrent = true });
        organisation.QrUsage = new OrganisationQrUsage { StaticCount = 2, DynamicCount = 1 };
        database.Organisations.AddRange(organisation, other);
        await database.SaveChangesAsync();
        return (caller, organisation, other);
    }

    internal sealed class RejectCommit : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
            => ValueTask.FromException<InterceptionResult>(new InvalidOperationException("Controlled information update commit failure."));
    }

    internal sealed class RecordingQueue : IBackgroundTaskQueue
    {
        public int Enqueued { get; private set; }

        public string Enqueue<TTask, TRequest>(TRequest request) where TTask : class, IBackgroundTask<TRequest> => (++Enqueued).ToString();

        public IReadOnlyCollection<string> EnqueueRange<TTask, TRequest>(IEnumerable<TRequest> requests) where TTask : class, IBackgroundTask<TRequest> =>
            requests.Select(Enqueue<TTask, TRequest>).ToList();
    }

    [Theory]
    [InlineData("preserve description", HttpStatusCode.OK)]
    [InlineData("change description", HttpStatusCode.OK)]
    [InlineData("clear description", HttpStatusCode.OK)]
    [InlineData("invalid name", HttpStatusCode.BadRequest)]
    [InlineData("cross organisation", HttpStatusCode.Forbidden)]
    [InlineData("missing permission", HttpStatusCode.Forbidden)]
    [InlineData("anonymous", HttpStatusCode.Unauthorized)]
    public async Task OrganisationUpdateEnforcesSelectedScopeAndPreservesRelatedRecords(string scenario, HttpStatusCode expected)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser caller, Organisation organisation, Organisation other) = await SeedOrganisations(setup);
        if (scenario == "missing permission")
        {
            await setup.UserClaims.Where(x => x.OrganisationMembership!.OrganisationId == organisation.Id && x.ClaimValue == "update-organisation").ExecuteDeleteAsync();
        }

        string[] membershipIds = organisation.Memberships.Select(x => x.Id).Order().ToArray();
        Subscription subscription = Assert.Single(organisation.Subscriptions);
        string usageId = organisation.QrUsage!.Id;
        DateTime createdAt = organisation.CreatedAt;
        DateTime updatedAt = organisation.UpdatedAt;
        RecordingQueue queue = new();
        await using WebApplication app = CreateApp(fixture, queue);
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        if (scenario != "anonymous")
        {
            await ClaimsControllerTests.Authenticate(app, client, caller, organisation.Id);
        }

        Dictionary<string, object?> request = new()
        {
            ["organisationId"] = scenario == "cross organisation" ? other.Id : organisation.Id,
            ["name"] = scenario == "invalid name" ? " " : " Updated "
        };
        if (scenario is "change description" or "clear description")
        {
            request["description"] = scenario == "clear description" ? null : " New description ";
        }

        using HttpResponseMessage response = await client.PatchAsJsonAsync(OrganisationUrl, request);
        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            Assert.Equal(organisation.Id, (await response.Content.ReadFromJsonAsync<SuccessResponse<string>>())?.Data);
        }

        await using NexoraDbContext reader = fixture.CreateContext();
        Organisation stored = await reader.Organisations.Include(x => x.Memberships)
            .Include(x => x.Subscriptions).ThenInclude(x => x.Plan).Include(x => x.QrUsage).SingleAsync(x => x.Id == organisation.Id);
        Assert.Equal(expected == HttpStatusCode.OK ? "Updated" : "Original", stored.Name);
        Assert.Equal(scenario == "change description" ? "New description" : scenario == "clear description" ? null : "Original description", stored.Description);
        Assert.Equal(createdAt, stored.CreatedAt);
        Assert.Equal(organisation.Active, stored.Active);
        if (expected == HttpStatusCode.OK)
        {
            Assert.True(stored.UpdatedAt >= updatedAt);
            Assert.Equal(caller.Id, stored.UpdatedBy);
        }
        else
        {
            Assert.Equal(updatedAt, stored.UpdatedAt);
        }

        Assert.Equal(membershipIds, stored.Memberships.Select(x => x.Id).Order());
        OrganisationMembership ownerMembership = Assert.Single(stored.Memberships, x => x.UserId == caller.Id && x.IsCurrent && x.Active);
        Assert.True(await reader.UserRoles.AnyAsync(x => x.OrganisationMembershipId == ownerMembership.Id && x.Role.Code == SeedingConstants.Roles.OwnerCode));
        Subscription current = Assert.Single(stored.Subscriptions);
        Assert.Equal(subscription.Id, current.Id);
        Assert.Equal(subscription.SubscriptionStatusId, current.SubscriptionStatusId);
        Assert.Equal(SeedingConstants.Plans.FreeCode, current.Plan.Code);
        Assert.True(current.IsCurrent);
        Assert.Equal(usageId, stored.QrUsage?.Id);
        Assert.Equal(2L, stored.QrUsage?.StaticCount);
        Assert.Equal(1L, stored.QrUsage?.DynamicCount);
        Assert.Equal("Other", await reader.Organisations.Where(x => x.Id == other.Id).Select(x => x.Name).SingleAsync());
        Assert.Equal(2, await reader.Organisations.CountAsync());
        Assert.Equal(0, queue.Enqueued);
    }

    [Fact]
    public async Task OrganisationUpdateControllerDelegatesWithoutReadingClaims()
    {
        UpdateOrganisationRequest request = new() { OrganisationId = Guid.NewGuid().ToString(), Name = "Updated" };
        OrganisationUpdateProbe service = new();
        OrganisationController controller = new(service) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

        Assert.IsType<OkObjectResult>(await controller.UpdateOrganisation(request));
        Assert.Same(request, service.Received);
    }

    [Fact]
    public async Task PlatformCanReactivateOrganisationWhileInactiveMembershipScopeIsDenied()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser owner, Organisation organisation, Organisation other) = await SeedOrganisations(setup);
        ApplicationUser platform = await ClaimsControllerTests.AddUser(setup, "status-admin");
        platform.UserTypeId = await StaffTypeId(setup);
        GrantPlatformPermission(setup, platform, "toggle-organisation-status");
        Subscription subscription = Assert.Single(organisation.Subscriptions);
        SubscriptionHistory history = new()
        {
            NewPlanId = subscription.PlanId, NewStatusId = subscription.SubscriptionStatusId, EffectiveAt = DateTimeOffset.UtcNow
        };
        subscription.Histories.Add(history);
        QrCodeType type = await setup.QrCodeTypes.SingleAsync(x => x.Code == SeedingConstants.QrCodeTypes.DynamicCode);
        QrCode qr = new() { Name = "Existing", WebsiteUrl = "https://example.test", Type = type, PublicCode = "existing" };
        organisation.QrCodes.Add(qr);
        ApplicationRole invitationRole = await setup.Roles.SingleAsync(x => x.Code == AppConstants.Roles.MemberCode);
        InvitationStatus invitationStatus = await setup.InvitationStatuses.SingleAsync(x => x.Code == AppConstants.InvitationStatuses.PendingCode);
        OrganisationInvitation invitation = new()
        {
            Email = "invitee@example.test", Role = invitationRole, InvitationStatus = invitationStatus,
            TokenHash = new byte[32], ExpiresAt = DateTimeOffset.UtcNow.AddDays(1)
        };
        organisation.Invitations.Add(invitation);
        await setup.SaveChangesAsync();
        (string Id, string UserId, bool Active, bool IsCurrent)[] memberships = organisation.Memberships.OrderBy(x => x.Id).Select(x => (x.Id, x.UserId, x.Active, x.IsCurrent)).ToArray();
        string[] roleAssignmentIds = await setup.UserRoles.Where(x => x.OrganisationMembership!.OrganisationId == organisation.Id).OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
        int directClaimId = await setup.UserClaims.Where(x => x.OrganisationMembership!.OrganisationId == organisation.Id && x.ClaimValue == "update-organisation").Select(x => x.Id).SingleAsync();
        PlanEntitlement entitlement = await setup.PlanEntitlements.SingleAsync(x => x.PlanId == subscription.PlanId);

        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        ToggleOrganisationStatusRequest request = new() { OrganisationId = organisation.Id };
        await ClaimsControllerTests.Authenticate(app, client, owner, organisation.Id);
        using HttpResponseMessage denied = await client.PatchAsJsonAsync("/api/organisation/toggle-organisation-status", request);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        foreach (bool active in new[] { false, true })
        {
            await ClaimsControllerTests.Authenticate(app, client, platform);
            using HttpResponseMessage response = await client.PatchAsJsonAsync("/api/organisation/toggle-organisation-status", request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(organisation.Id, (await response.Content.ReadFromJsonAsync<SuccessResponse<string>>())?.Data);
            await using NexoraDbContext reader = fixture.CreateContext();
            Organisation stored = await reader.Organisations.Include(x => x.Memberships).Include(x => x.QrUsage)
                .Include(x => x.Subscriptions).ThenInclude(x => x.Histories).Include(x => x.QrCodes).Include(x => x.Invitations)
                .AsSplitQuery().SingleAsync(x => x.Id == organisation.Id);
            Assert.Equal(active, stored.Active);
            Assert.Equal(organisation.Name, stored.Name);
            Assert.Equal(organisation.Description, stored.Description);
            Assert.Equal(memberships, stored.Memberships.OrderBy(x => x.Id).Select(x => (x.Id, x.UserId, x.Active, x.IsCurrent)).ToArray());
            Assert.Equal(roleAssignmentIds, await reader.UserRoles.Where(x => x.OrganisationMembership!.OrganisationId == organisation.Id).OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync());
            OrganisationMembership ownerMembership = Assert.Single(stored.Memberships, x => x.UserId == owner.Id && x.IsCurrent && x.Active);
            Assert.True(await reader.UserRoles.AnyAsync(x => x.OrganisationMembershipId == ownerMembership.Id && x.Role.Code == SeedingConstants.Roles.OwnerCode));
            Subscription current = Assert.Single(stored.Subscriptions);
            Assert.Equal(subscription.Id, current.Id);
            Assert.Equal(subscription.PlanId, current.PlanId);
            Assert.Equal(subscription.SubscriptionStatusId, current.SubscriptionStatusId);
            Assert.Equal(subscription.IsCurrent, current.IsCurrent);
            Assert.Equal(subscription.Active, current.Active);
            Assert.Equal(history.Id, Assert.Single(current.Histories).Id);
            PlanEntitlement storedEntitlement = await reader.PlanEntitlements.SingleAsync(x => x.Id == entitlement.Id);
            Assert.Equal(entitlement.MaxStaticQrCodes, storedEntitlement.MaxStaticQrCodes);
            Assert.Equal(entitlement.MaxDynamicQrCodes, storedEntitlement.MaxDynamicQrCodes);
            Assert.Equal(entitlement.AdvancedAnalyticsEnabled, storedEntitlement.AdvancedAnalyticsEnabled);
            Assert.Equal(organisation.QrUsage!.Id, stored.QrUsage?.Id);
            Assert.Equal(organisation.QrUsage.StaticCount, stored.QrUsage?.StaticCount);
            Assert.Equal(organisation.QrUsage.DynamicCount, stored.QrUsage?.DynamicCount);
            QrCode storedQr = Assert.Single(stored.QrCodes);
            Assert.Equal(qr.Id, storedQr.Id);
            Assert.Equal(qr.WebsiteUrl, storedQr.WebsiteUrl);
            Assert.Equal(qr.Active, storedQr.Active);
            Assert.Equal(invitation.Id, Assert.Single(stored.Invitations).Id);
            Assert.Equal(directClaimId, await reader.UserClaims.Where(x => x.OrganisationMembership!.OrganisationId == organisation.Id && x.ClaimValue == "update-organisation").Select(x => x.Id).SingleAsync());
            Assert.True(await reader.Organisations.Where(x => x.Id == other.Id).Select(x => x.Active).SingleAsync());
            if (!active)
            {
                await ClaimsControllerTests.Authenticate(app, client, owner, organisation.Id);
                using HttpResponseMessage deniedUpdate = await client.PatchAsJsonAsync(OrganisationUrl, new { organisationId = organisation.Id, name = "Forbidden" });
                Assert.Equal(HttpStatusCode.Forbidden, deniedUpdate.StatusCode);
            }
        }
    }

    [SqlServerFact]
    public async Task GetOrganisationReturnsScopedDetailsForStaffAndCustomers()
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraOrganisationDetails_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext setup = new(options);
        try
        {
            await setup.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(setup);
            await SeedApplicationData.EnsurePopulated(setup);
            long roleTypeId = await setup.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.OrganisationCode).Select(x => x.Id).SingleAsync();
            Assert.True(await setup.MenuClaims.AnyAsync(x => x.ClaimValue == "get-organisation" && x.RoleTypeId == roleTypeId && x.Active));
            Assert.Single(await setup.SeedHistory.Where(x => x.Code == SeedingConstants.Operations.OrganisationReadPermissionV1.Code).ToListAsync());
            (ApplicationUser owner, Organisation organisation, Organisation other) = await SeedOrganisations(setup, useSeededPermission: true);
            ApplicationUser administrator = await ClaimsControllerTests.AddUser(setup, "details-admin");
            ApplicationRole adminRole = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.AdminCode);
            OrganisationMembership administratorMembership = new() { User = administrator, Organisation = organisation, Active = false };
            setup.UserRoles.Add(new ApplicationUserRole { User = administrator, Role = adminRole, OrganisationMembership = administratorMembership });
            ApplicationUser platform = await ClaimsControllerTests.AddUser(setup, "details-platform");
            platform.UserTypeId = await StaffTypeId(setup);
            await setup.SaveChangesAsync();
            DateTime updatedAt = organisation.UpdatedAt;

            await using WebApplication app = CreateApp(new RecordingQueue(), builder => builder.Configuration["ConnectionStrings:Nexora"] = connection.ConnectionString);
            await app.StartAsync();
            using HttpClient client = app.GetTestClient();
            string url = $"/api/organisation/get-organisation?organisationId={organisation.Id}";
            await ClaimsControllerTests.Authenticate(app, client, platform);
            using HttpResponseMessage forbidden = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            string superAdmin = await setup.Roles.Where(x => x.Code == SeedingConstants.Roles.SuperAdminCode).Select(x => x.Id).SingleAsync();
            setup.UserRoles.Add(new ApplicationUserRole { UserId = platform.Id, RoleId = superAdmin });
            await setup.SaveChangesAsync();

            using HttpResponseMessage platformRead = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, platformRead.StatusCode);
            using HttpResponseMessage missing = await client.GetAsync($"/api/organisation/get-organisation?organisationId={Guid.NewGuid():D}");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            using HttpResponseMessage invalid = await client.GetAsync("/api/organisation/get-organisation?organisationId=invalid");
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

            await ClaimsControllerTests.Authenticate(app, client, owner, organisation.Id);
            using HttpResponseMessage crossTenant = await client.GetAsync($"/api/organisation/get-organisation?organisationId={other.Id}");
            Assert.Equal(HttpStatusCode.Forbidden, crossTenant.StatusCode);
            using HttpResponseMessage ambiguous = await client.GetAsync(url + $"&request.organisationId={other.Id}");
            Assert.Equal(HttpStatusCode.Forbidden, ambiguous.StatusCode);
            using HttpResponseMessage customer = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, customer.StatusCode);
            string body = await customer.Content.ReadAsStringAsync();
            foreach (string secret in new[] { "passwordHash", "securityStamp", "refreshTokens" })
            {
                Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
            }

            OrganisationDetailsResponse details = Assert.IsType<OrganisationDetailsResponse>((await customer.Content.ReadFromJsonAsync<SuccessResponse<OrganisationDetailsResponse>>())?.Data);
            Assert.Equal(organisation.Id, details.OrganisationId);
            Assert.Equal(organisation.Name, details.Name);
            Assert.Equal(3, details.Members.Select(x => x.MembershipId).Distinct().Count());
            Assert.Equal(new[] { "ADMIN", "MEMBER", "OWNER" }, details.Members.Select(x => x.RoleCode).Order());
            Assert.Equal(new[] { "admin", "member", "owner" }, details.Members.Select(x => x.RoleName).Order());
            Assert.DoesNotContain(details.Members, x => x.MembershipId == Assert.Single(other.Memberships).Id);
            Assert.False(details.Members.Single(x => x.RoleCode == "ADMIN").MembershipActive);
            Assert.Equal(new OrganisationMembershipStatistics(3, 2, 1, 1, 1, 1), details.MembershipStatistics);
            OrganisationSubscriptionResponse subscription = Assert.IsType<OrganisationSubscriptionResponse>(details.CurrentSubscription);
            Assert.Equal("FREE", subscription.PlanCode);
            Assert.Equal("Active", subscription.SubscriptionStatus);
            Assert.True(subscription.IsCurrent);
            Assert.Equal(5L, subscription.Entitlement?.MaxStaticQrCodes);
            Assert.Equal(2L, subscription.Entitlement?.MaxDynamicQrCodes);
            Assert.False(subscription.Entitlement?.AdvancedAnalyticsEnabled);
            OrganisationQrUsageResponse usage = Assert.IsType<OrganisationQrUsageResponse>(details.QrUsage);
            Assert.Equal(2L, usage.StaticQrCount);
            Assert.Equal(1L, usage.DynamicQrCount);
            Assert.Equal(3M, usage.TotalQrCount);
            Assert.Equal(3L, usage.RemainingStaticQrCodes);
            Assert.Equal(1L, usage.RemainingDynamicQrCodes);

            await using NexoraDbContext reader = new(options);
            Assert.Equal(updatedAt, await reader.Organisations.Where(x => x.Id == organisation.Id).Select(x => x.UpdatedAt).SingleAsync());
            Assert.Equal(3, await reader.OrganisationMemberships.CountAsync(x => x.OrganisationId == organisation.Id));
            Assert.Equal(1, await reader.Subscriptions.CountAsync(x => x.OrganisationId == organisation.Id));
            Assert.Equal(1, await reader.OrganisationQrUsages.CountAsync(x => x.OrganisationId == organisation.Id));
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task OrganisationControllersValidateRequestsBeforeCallingTheirService()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser owner, Organisation organisation, _) = await SeedOrganisations(setup);
        ApplicationUser platform = await ClaimsControllerTests.AddUser(setup, "validation-platform");
        platform.UserTypeId = await StaffTypeId(setup);
        GrantPlatformPermission(setup, platform, "get-organisation");
        GrantPlatformPermission(setup, platform, "toggle-organisation-status");
        await setup.SaveChangesAsync();

        OrganisationUpdateProbe probe = new();
        await using WebApplication app = CreateApp(new RecordingQueue(), builder =>
        {
            builder.Services.AddScoped(provider => fixture.CreateContext(provider.GetRequiredService<ICurrentUser>()));
            builder.Services.AddSingleton<IOrganisationService>(probe);
        });
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        const string createUrl = "/api/organisation/create-organisation";
        using HttpResponseMessage invalidCreate = await client.PostAsJsonAsync(createUrl,
            new { name = "", firstName = "", lastName = "", email = "", password = "", phoneNumber = "", genderId = 0 });
        Assert.Equal(HttpStatusCode.BadRequest, invalidCreate.StatusCode);
        Assert.Equal(0, probe.CreateCalls);
        using HttpResponseMessage validCreate = await client.PostAsJsonAsync(createUrl,
            new { name = "Example Org", firstName = "Alex", lastName = "Example", email = "alex@example.test", password = "TestOnly!123", phoneNumber = "123456789", genderId = 1 });
        Assert.Equal(HttpStatusCode.Created, validCreate.StatusCode);
        Assert.Equal(1, probe.CreateCalls);

        await ClaimsControllerTests.Authenticate(app, client, owner, organisation.Id);
        using HttpResponseMessage invalidUpdate = await client.PatchAsJsonAsync(OrganisationUrl,
            new { organisationId = "invalid", name = new string('n', 201), description = new string('d', 1001) });
        Assert.Equal(HttpStatusCode.BadRequest, invalidUpdate.StatusCode);
        Assert.Equal("application/problem+json", invalidUpdate.Content.Headers.ContentType?.MediaType);
        ValidationProblemDetails problem = Assert.IsType<ValidationProblemDetails>(await invalidUpdate.Content.ReadFromJsonAsync<ValidationProblemDetails>());
        Assert.Equal("Validation failed.", problem.Title);
        Assert.Equal(new[] { "Description", "Name", "OrganisationId" }, problem.Errors.Keys.Order());
        Assert.Null(probe.Received);

        using HttpResponseMessage invalidName = await client.PatchAsJsonAsync(OrganisationUrl,
            new { organisationId = organisation.Id, name = " " });
        Assert.Equal(HttpStatusCode.BadRequest, invalidName.StatusCode);
        Assert.Null(probe.Received);
        using HttpResponseMessage validUpdate = await client.PatchAsJsonAsync(OrganisationUrl,
            new { organisationId = organisation.Id, name = "Updated", description = (string?)null });
        Assert.Equal(HttpStatusCode.OK, validUpdate.StatusCode);
        Assert.Null(Assert.IsType<UpdateOrganisationRequest>(probe.Received).Description);

        await ClaimsControllerTests.Authenticate(app, client, platform);
        const string readUrl = "/api/organisation/get-organisation";
        using HttpResponseMessage invalidRead = await client.GetAsync($"{readUrl}?organisationId=invalid");
        Assert.Equal(HttpStatusCode.BadRequest, invalidRead.StatusCode);
        Assert.Equal(0, probe.ReadCalls);
        using HttpResponseMessage validRead = await client.GetAsync($"{readUrl}?organisationId={organisation.Id}");
        Assert.Equal(HttpStatusCode.OK, validRead.StatusCode);
        Assert.Equal(1, probe.ReadCalls);

        using HttpResponseMessage invalidToggle = await client.PatchAsJsonAsync("/api/organisation/toggle-organisation-status", new { organisationId = "invalid" });
        Assert.Equal(HttpStatusCode.BadRequest, invalidToggle.StatusCode);
        Assert.Equal(0, probe.ToggleCalls);
    }

    [SqlServerFact]
    public async Task LocalDbPersistsStaffAndSelectedOrganisationUpdatesWithSeededPermissions()
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraInformationTests_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext setup = new(options);
        try
        {
            await setup.Database.MigrateAsync();
            SeedOperation[] previous = SeedApplicationData.Operations.Where(x => x.Key != SeedingConstants.Operations.StatusTogglePermissionsV1).ToArray();
            await SeedApplicationData.EnsurePopulated(setup, Seed.Foundation, previous, CancellationToken.None);
            Dictionary<long, DateTime> priorHistory = await setup.SeedHistory.ToDictionaryAsync(x => x.Id, x => x.CompletedAt);
            await SeedApplicationData.EnsurePopulated(setup);
            await SeedApplicationData.EnsurePopulated(setup);
            Dictionary<long, DateTime> currentHistory = await setup.SeedHistory.ToDictionaryAsync(x => x.Id, x => x.CompletedAt);
            Assert.Equal(priorHistory.Count + 1, currentHistory.Count);
            foreach ((long id, DateTime completedAt) in priorHistory)
            {
                Assert.Equal(completedAt, currentHistory[id]);
            }

            string[] toggleCodes = ["toggle-staff-status", "toggle-organisation-status"];
            foreach (string code in toggleCodes)
            {
                MenuClaim permission = await setup.MenuClaims.Include(x => x.RoleType).SingleAsync(x => x.ClaimValue == code);
                Assert.Equal(SeedingConstants.RoleTypes.PlatformCode, permission.RoleType.Code);
                ApplicationRoleClaim grant = await setup.RoleClaims.Include(x => x.Role).SingleAsync(x => x.ClaimValue == code);
                Assert.Equal(SeedingConstants.Roles.SuperAdminCode, grant.Role!.Code);
                Assert.Equal(SeedingConstants.Administration.ClaimType, grant.ClaimType);
                Assert.True(grant.Active);
            }

            Assert.Equal(1, await setup.SeedHistory.CountAsync(x => x.Code == "STATUS_TOGGLE_PERMISSIONS" && x.Version == 1));
            (ApplicationUser staffCaller, Staff staff, Gender gender) = await SeedStaff(setup, withAddress: false, grantDirectly: false);
            (ApplicationUser owner, Organisation organisation, _) = await SeedOrganisations(setup, useSeededPermission: true);

            RecordingQueue queue = new();
            await using WebApplication app = CreateApp(queue, builder => builder.Configuration["ConnectionStrings:Nexora"] = connection.ConnectionString);
            await app.StartAsync();
            using HttpClient client = app.GetTestClient();
            await ClaimsControllerTests.Authenticate(app, client, staffCaller);
            using HttpResponseMessage staffResponse = await client.PatchAsJsonAsync(StaffUrl, new
            {
                staffId = staff.Id, firstName = "Updated", genderId = gender.Id, jobTitle = "Lead", address = new { houseNumber = "12A" }
            });
            Assert.Equal(HttpStatusCode.OK, staffResponse.StatusCode);
            await ClaimsControllerTests.Authenticate(app, client, owner, organisation.Id);
            using HttpResponseMessage organisationResponse = await client.PatchAsJsonAsync(OrganisationUrl, new
            {
                organisationId = organisation.Id, name = "Updated Organisation", description = "New description"
            });
            Assert.Equal(HttpStatusCode.OK, organisationResponse.StatusCode);

            await ClaimsControllerTests.Authenticate(app, client, staffCaller);
            using HttpResponseMessage staffDetailsResponse = await client.GetAsync($"/api/staff/get-staff?userId={staff.UserId}");
            Assert.Equal(HttpStatusCode.OK, staffDetailsResponse.StatusCode);
            StaffDetailsResponse staffDetails = Assert.IsType<StaffDetailsResponse>((await staffDetailsResponse.Content.ReadFromJsonAsync<SuccessResponse<StaffDetailsResponse>>())?.Data);
            Assert.Equal(staff.Id, staffDetails.StaffId);
            Assert.Equal("12A", staffDetails.Address?.HouseNumber);
            await using NexoraDbContext reader = new(options);
            Staff stored = await reader.Staff.Include(x => x.User).ThenInclude(x => x.Address).SingleAsync();
            Assert.Equal(staff.Id, stored.Id);
            Assert.Equal(staff.UserId, stored.UserId);
            Assert.Equal("Updated", stored.User.FirstName);
            Assert.Equal("Lead", stored.JobTitle);
            Assert.Equal("12A", stored.User.Address?.HouseNumber);
            Assert.Equal(1, await reader.Addresses.CountAsync());
            Organisation updated = await reader.Organisations.SingleAsync(x => x.Id == organisation.Id);
            Assert.Equal("Updated Organisation", updated.Name);
            Assert.Equal("New description", updated.Description);
            Assert.Equal(owner.Id, updated.UpdatedBy);
            Assert.Equal(0, queue.Enqueued);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CommitFailureRollsBackInformationUpdates(bool updateStaff)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (_, Staff staff, _) = await SeedStaff(setup, withAddress: true);
        (ApplicationUser caller, Organisation organisation, _) = await SeedOrganisations(setup);
        RecordingQueue queue = new();
        await using WebApplication app = CreateApp(fixture, queue, new RejectCommit());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, caller.Id, organisation.Id);
        Func<Task> update = updateStaff
            ? () => scope.ServiceProvider.GetRequiredService<StaffService>().UpdateStaff(new UpdateStaffRequest
              { StaffId = staff.Id, FirstName = "Changed", JobTitle = "Changed", Address = new UpdateAddressRequest { HouseNumber = "26" } })
            : () => scope.ServiceProvider.GetRequiredService<IOrganisationService>().UpdateOrganisation(new UpdateOrganisationRequest
              { OrganisationId = organisation.Id, Name = "Changed", Description = "Changed" });
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(update);
        Assert.Equal("Controlled information update commit failure.", error.Message);

        await using NexoraDbContext reader = fixture.CreateContext();
        Staff stored = await reader.Staff.Include(x => x.User).ThenInclude(x => x.Address).SingleAsync();
        Assert.Equal(staff.JobTitle, stored.JobTitle);
        Assert.Equal(staff.User.FirstName, stored.User.FirstName);
        Assert.Equal("10", stored.User.Address?.HouseNumber);
        Organisation storedOrganisation = await reader.Organisations.SingleAsync(x => x.Id == organisation.Id);
        Assert.Equal(organisation.Name, storedOrganisation.Name);
        Assert.Equal(organisation.Description, storedOrganisation.Description);
        Assert.Equal(0, queue.Enqueued);
    }

    [Theory]
    [InlineData(true, "invalid", HttpStatusCode.BadRequest)]
    [InlineData(false, "invalid", HttpStatusCode.BadRequest)]
    [InlineData(true, "missing", HttpStatusCode.NotFound)]
    [InlineData(false, "missing", HttpStatusCode.NotFound)]
    [InlineData(true, "no permission", HttpStatusCode.Forbidden)]
    [InlineData(false, "no permission", HttpStatusCode.Forbidden)]
    [InlineData(true, "anonymous", HttpStatusCode.Unauthorized)]
    [InlineData(false, "anonymous", HttpStatusCode.Unauthorized)]
    public async Task StatusTogglesRejectInvalidOrUnauthorisedRequests(bool staffToggle, string scenario, HttpStatusCode expected)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser caller, Staff staff, _) = await SeedStaff(setup, withAddress: false);
        (_, Organisation organisation, _) = await SeedOrganisations(setup);
        if (scenario is "invalid" or "missing")
        {
            caller.UserTypeId = await StaffTypeId(setup);
            GrantPlatformPermission(setup, caller, staffToggle ? "toggle-staff-status" : "toggle-organisation-status");
            await setup.SaveChangesAsync();
        }

        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        if (scenario != "anonymous")
        {
            await ClaimsControllerTests.Authenticate(app, client, caller);
        }

        string id = scenario == "invalid" ? "invalid" : scenario == "missing" ? Guid.NewGuid().ToString() : staffToggle ? staff.Id : organisation.Id;
        using HttpResponseMessage response = staffToggle
            ? await client.PatchAsJsonAsync("/api/staff/toggle-staff-status", new ToggleStaffStatusRequest { StaffId = id })
            : await client.PatchAsJsonAsync("/api/organisation/toggle-organisation-status", new ToggleOrganisationStatusRequest { OrganisationId = id });

        Assert.Equal(expected, response.StatusCode);
        await using NexoraDbContext reader = fixture.CreateContext();
        Assert.True(await reader.Staff.Where(x => x.Id == staff.Id).Select(x => x.Active).SingleAsync());
        Assert.True(await reader.Organisations.Where(x => x.Id == organisation.Id).Select(x => x.Active).SingleAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedCommitRollsBackStatusToggle(bool staffToggle)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (_, Staff staff, _) = await SeedStaff(setup, withAddress: false);
        (ApplicationUser owner, Organisation organisation, _) = await SeedOrganisations(setup);
        await using WebApplication app = CreateApp(fixture, new RecordingQueue(), new RejectCommit());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, owner.Id, organisation.Id);
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ToggleStatus(scope.ServiceProvider, staffToggle, staffToggle ? staff.Id : organisation.Id));
        Assert.Equal("Controlled information update commit failure.", error.Message);

        await using NexoraDbContext reader = fixture.CreateContext();
        Assert.True(await reader.Staff.Where(x => x.Id == staff.Id).Select(x => x.Active).SingleAsync());
        Assert.True(await reader.Organisations.Where(x => x.Id == organisation.Id).Select(x => x.Active).SingleAsync());
    }

    [SqlServerTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConcurrentStatusTogglesDoNotSilentlyLoseAnInversion(bool staffToggle)
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraToggleTests_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext setup = new(options);
        try
        {
            await setup.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(setup);
            string id;
            ApplicationUser? platform = null;
            if (staffToggle)
            {
                (_, Staff staff, _) = await SeedStaff(setup, withAddress: false);
                id = staff.Id;
            }
            else
            {
                Organisation organisation = new() { Name = "Toggle target" };
                platform = await ClaimsControllerTests.AddUser(setup, "toggle-platform");
                platform.UserTypeId = await StaffTypeId(setup);
                setup.Organisations.Add(organisation);
                await setup.SaveChangesAsync();
                id = organisation.Id;
            }

            ToggleReadGate gate = new(staffToggle ? "Staff" : "Organisations");
            DbContextOptions<NexoraDbContext> gatedOptions = new DbContextOptionsBuilder<NexoraDbContext>(options).AddInterceptors(gate).Options;
            await using WebApplication app = CreateApp(new RecordingQueue(), builder => builder.Services.AddScoped(_ => new NexoraDbContext(gatedOptions)));
            await using AsyncServiceScope first = app.Services.CreateAsyncScope();
            await using AsyncServiceScope second = app.Services.CreateAsyncScope();
            if (platform is not null)
            {
                SetOrganisationContext(first.ServiceProvider, platform.Id, null);
            }

            Task<Result<string>> firstToggle = ToggleStatus(first.ServiceProvider, staffToggle, id);
            Task<Result<string>> secondToggle = ToggleStatus(second.ServiceProvider, staffToggle, id);
            Task<Result<string>[]> toggles = Task.WhenAll(firstToggle, secondToggle);
            Result<string>[] results;
            try
            {
                await gate.BothRead.Task.WaitAsync(TimeSpan.FromSeconds(30));
            }
            finally
            {
                gate.Release.TrySetResult();
                results = await toggles.WaitAsync(TimeSpan.FromSeconds(30));
            }

            Assert.All(results, result => Assert.True(result.IsSuccess || result.Status == ResultStatus.Conflict));
            int committed = results.Count(x => x.IsSuccess);
            Assert.InRange(committed, 1, 2);
            await using NexoraDbContext reader = new(options);
            bool active = staffToggle
                ? await reader.Staff.Where(x => x.Id == id).Select(x => x.Active).SingleAsync()
                : await reader.Organisations.Where(x => x.Id == id).Select(x => x.Active).SingleAsync();
            Assert.Equal(committed == 2, active);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task InformationRequestValidatorsAreRegisteredAndRespectRequiredAndOptionalFields()
    {
        using SqliteTestDatabase fixture = new();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IServiceProvider services = scope.ServiceProvider;
        IEnumerable<Type> requests = typeof(OrganisationController).Assembly.GetTypes().Where(x => typeof(BaseController).IsAssignableFrom(x))
            .SelectMany(x => x.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .SelectMany(x => x.GetParameters())
            .Where(x => x.IsDefined(typeof(FromBodyAttribute)) || x.IsDefined(typeof(FromQueryAttribute)))
            .Select(x => x.ParameterType).Distinct();
        Assert.NotEmpty(requests);
        foreach (Type requestType in requests)
        {
            Assert.NotNull(services.GetService(typeof(IValidator<>).MakeGenericType(requestType)));
        }
        string id = Guid.NewGuid().ToString();
        IValidator<UpdateOrganisationRequest> validator = services.GetRequiredService<IValidator<UpdateOrganisationRequest>>();
        Assert.False((await validator.ValidateAsync(new UpdateOrganisationRequest { OrganisationId = id, Name = " " })).IsValid);
        Assert.False((await validator.ValidateAsync(new UpdateOrganisationRequest { OrganisationId = id, Name = new string('n', 201) })).IsValid);
        Assert.False((await validator.ValidateAsync(new UpdateOrganisationRequest { OrganisationId = id, Name = "Valid", Description = new string('d', 1001) })).IsValid);
        Assert.True((await validator.ValidateAsync(new UpdateOrganisationRequest { OrganisationId = id, Name = "Valid", Description = null })).IsValid);
    }

    [Theory]
    [InlineData("get-organisations", "Platform")]
    [InlineData("get-organisation-members", "Both")]
    [InlineData("get-organisation-member", "Both")]
    [InlineData("toggle-organisation-member-status", "Both")]
    [InlineData("leave-organisation", "Organisation")]
    [InlineData("get-organisation-statistics", "Platform")]
    public void OrganisationEndpointDeclaresExpectedScope(string name, string expectedScope)
    {
        MethodInfo action = Assert.Single(typeof(OrganisationController).GetMethods(),
            method => method.GetCustomAttribute<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>()?.Name == name);
        Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute route = Assert.IsAssignableFrom<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>(action.GetCustomAttribute<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>());
        Assert.Equal(name, route.Template);
        Microsoft.AspNetCore.Authorization.AuthorizeAttribute authorization = Assert.IsType<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>(action.GetCustomAttribute<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>());
        Assert.Equal("Authorization", authorization.Policy);
        global::Shared.Application.Infrastructures.Authorization.AuthorizationScopeAttribute scope = Assert.IsType<global::Shared.Application.Infrastructures.Authorization.AuthorizationScopeAttribute>(action.GetCustomAttribute<global::Shared.Application.Infrastructures.Authorization.AuthorizationScopeAttribute>());
        Assert.Equal(expectedScope, scope.Scope.ToString());
    }

    [Theory]
    [InlineData("get-organisations", "?startDate=17-07-2025")]
    [InlineData("get-organisations", "?pageNumber=2147483647&pageSize=100")]
    [InlineData("get-organisation-members", "?organisationId=invalid")]
    [InlineData("get-organisation-member", "?membershipId=invalid")]
    [InlineData("toggle-organisation-member-status", "")]
    [InlineData("leave-organisation", "")]
    public async Task OrganisationEndpointsRejectInvalidBoundRequests(string operation, string query)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        ApplicationUser staff = await ClaimsControllerTests.AddUser(setup, "validation-staff", SeedingConstants.UserTypes.StaffCode);
        GrantPlatformPermission(setup, staff, operation);
        await setup.SaveChangesAsync();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await ClaimsControllerTests.Authenticate(app, client, staff);
        string url = $"/api/organisation/{operation}{query}";

        using HttpResponseMessage response = operation.StartsWith("get-", StringComparison.Ordinal)
            ? await client.GetAsync(url)
            : await client.PatchAsJsonAsync(url, new { organisationId = "invalid", membershipId = "invalid" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.TryGetProperty("errors", out _));
    }

    [Theory]
    [InlineData("get-organisations")]
    [InlineData("get-organisation-statistics")]
    public async Task PlatformOrganisationEndpointsDenyOrganisationOnlyPermission(string operation)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser owner, Organisation organisation, _) = await SeedOrganisations(setup);
        OrganisationMembership membership = await setup.OrganisationMemberships.SingleAsync(x => x.UserId == owner.Id && x.OrganisationId == organisation.Id);
        setup.UserClaims.Add(new ApplicationUserClaim { User = owner, OrganisationMembership = membership, ClaimType = "permission", ClaimValue = operation });
        await setup.SaveChangesAsync();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await ClaimsControllerTests.Authenticate(app, client, owner, organisation.Id);
        using HttpResponseMessage response = await client.GetAsync($"/api/organisation/{operation}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task LeaveOrganisationRequiresSelectedMembershipAndPreservesOtherMemberships()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser owner, Organisation organisation, Organisation other) = await SeedOrganisations(setup);
        OrganisationMembership member = await setup.OrganisationMemberships.Include(x => x.User).SingleAsync(x => x.OrganisationId == organisation.Id && x.UserId != owner.Id);
        ApplicationUser caller = member.User;
        OrganisationMembership otherMembership = new() { Organisation = other, User = caller, IsCurrent = true };
        ApplicationRole role = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.MemberCode);
        setup.UserRoles.Add(new ApplicationUserRole { User = caller, Role = role, OrganisationMembership = otherMembership });
        setup.RoleClaims.Add(new ApplicationRoleClaim { Role = role, ClaimType = "permission", ClaimValue = "leave-organisation", Active = true });
        await setup.SaveChangesAsync();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        const string url = "/api/organisation/leave-organisation";
        GetOrganisationRequest request = new() { OrganisationId = organisation.Id };

        await ClaimsControllerTests.Authenticate(app, client, caller);
        using HttpResponseMessage noSelection = await client.PatchAsJsonAsync(url, request);
        Assert.Equal(HttpStatusCode.Forbidden, noSelection.StatusCode);
        await ClaimsControllerTests.Authenticate(app, client, caller, other.Id);
        using HttpResponseMessage differentSelection = await client.PatchAsJsonAsync(url, request);
        Assert.Equal(HttpStatusCode.Forbidden, differentSelection.StatusCode);

        otherMembership.IsCurrent = false;
        await setup.SaveChangesAsync();
        member.IsCurrent = true;
        await setup.SaveChangesAsync();
        await ClaimsControllerTests.Authenticate(app, client, caller, organisation.Id);
        using HttpResponseMessage success = await client.PatchAsJsonAsync(url, new { organisationId = organisation.Id, userId = owner.Id });
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        Assert.True(await setup.OrganisationMemberships.AnyAsync(x => x.Id == member.Id && !x.Active && !x.IsCurrent));
        Assert.True(await setup.OrganisationMemberships.AnyAsync(x => x.Id == otherMembership.Id && x.Active));
        Assert.True(await setup.OrganisationMemberships.AnyAsync(x => x.UserId == owner.Id && x.OrganisationId == organisation.Id && x.Active));
    }
}
