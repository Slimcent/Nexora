using System.Data.Common;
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
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.SubscriptionManagement;
using Shared.Application.BackgroundTasks;
using Shared.Application.Interfaces;
using Xunit;
using SqlServerFact = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerFactAttribute;

namespace Nexora.IntegrationTests.Api.Controllers;

public sealed class OrganisationCreationTests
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
}
