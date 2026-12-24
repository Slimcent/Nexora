using Nexora.IntegrationTests.Api.Controllers;
using static Nexora.IntegrationTests.Api.Controllers.OrganisationControllerTests;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Reflection;
using FluentValidation;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexora.Api.Controllers;
using Nexora.BackgroundTasks.Interfaces;
using Nexora.Data.Interfaces;
using Nexora.Data.SeedData;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Enums;
using Shared.Application.Services;
using SqlServerTheory = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerTheoryAttribute;
using SqlServerFact = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerFactAttribute;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Api.Extensions;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.IntegrationTests.Data.Context;
using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Shared.Application.Interfaces;
using Xunit;

namespace Nexora.IntegrationTests.Shared.Application.Services;

public sealed class OrganisationServiceTests
{
    [Fact]
    public async Task GetOrganisationsAndStatisticsReturnEmptyResults()
    {
        using SqliteTestDatabase database = new();
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(JwtTestConfiguration.Values());
        builder.Services.AddNexoraData().AddNexoraApi(builder.Configuration);
        builder.Services.AddScoped<NexoraDbContext>(_ => database.CreateContext());
        await using WebApplication app = builder.Build();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();

        Result<PagedResponse<OrganisationResponse>> list = await service.GetOrganisations(new GetOrganisationsRequest());
        Assert.True(list.IsSuccess);
        PagedResponse<OrganisationResponse> page = Assert.IsType<PagedResponse<OrganisationResponse>>(list.Value);
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<OrganisationResponse>>(page.Items));
        Assert.Equal(0, (page.MetaData ?? throw new InvalidOperationException("Pagination metadata was missing.")).TotalCount);

        Result<OrganisationStatisticsResponse> result = await service.GetOrganisationStatistics();
        Assert.True(result.IsSuccess);
        OrganisationStatisticsResponse totals = Assert.IsType<OrganisationStatisticsResponse>(result.Value);
        Assert.Equal(0, totals.TotalOrganisations);
        Assert.Equal(0, totals.TotalMembers);
        Assert.Equal(0, totals.OrganisationsRegisteredToday);
        Assert.Equal(0, totals.OrganisationsRegisteredThisMonth);
        Assert.Equal(0, totals.OrganisationsRegisteredThisYear);
    }

    [Fact]
    public async Task MissingOrganisationReturnsNotFoundFromService()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        ApplicationUser caller = await ClaimsControllerTests.AddUser(setup, "missing-target-caller", SeedingConstants.UserTypes.StaffCode);
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();

        string organisationId = Guid.NewGuid().ToString();
        SetOrganisationContext(scope.ServiceProvider, caller.Id, organisationId);
        Result<string> result = await service.UpdateOrganisation(new UpdateOrganisationRequest { OrganisationId = organisationId, Name = "Updated" });
        Assert.Equal(ResultStatus.NotFound, result.Status);
    }

    [Theory]
    [InlineData("match", ResultStatus.Success)]
    [InlineData("other", ResultStatus.Forbidden)]
    [InlineData("missing", ResultStatus.Forbidden)]
    [InlineData("malformed", ResultStatus.Forbidden)]
    [InlineData("anonymous", ResultStatus.Forbidden)]
    [InlineData("invalid request ID", ResultStatus.ValidationError)]
    public async Task OrganisationServiceValidatesTrustedContextBeforeUpdating(string scenario, ResultStatus expected)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser caller, Organisation organisation, Organisation other) = await SeedOrganisations(setup);
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        string? selected = scenario switch
        {
            "missing" => null,
            "malformed" => "invalid",
            "other" => other.Id,
            _ => organisation.Id
        };
        SetOrganisationContext(scope.ServiceProvider, caller.Id, selected, authenticated: scenario != "anonymous");
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();

        Result<string> result = await service.UpdateOrganisation(new UpdateOrganisationRequest
        {
            OrganisationId = scenario == "invalid request ID" ? "invalid" : organisation.Id,
            Name = "Updated"
        });

        Assert.Equal(expected, result.Status);
        await using NexoraDbContext reader = fixture.CreateContext();
        Assert.Equal(expected == ResultStatus.Success ? "Updated" : "Original", await reader.Organisations.Where(x => x.Id == organisation.Id).Select(x => x.Name).SingleAsync());
        Assert.Equal("Other", await reader.Organisations.Where(x => x.Id == other.Id).Select(x => x.Name).SingleAsync());
    }

    [Theory]
    [InlineData("staff no claim", true)]
    [InlineData("staff other claim", true)]
    [InlineData("staff other target", true)]
    [InlineData("customer matching", true)]
    [InlineData("customer mismatched", false)]
    [InlineData("customer missing selection", false)]
    [InlineData("customer duplicate selection", false)]
    [InlineData("customer malformed selection", false)]
    [InlineData("customer null target", false)]
    [InlineData("missing user ID", false)]
    [InlineData("missing user", false)]
    [InlineData("inactive user", false)]
    [InlineData("missing user type", false)]
    [InlineData("inactive user type", false)]
    [InlineData("unsupported user type", false)]
    public async Task OrganisationWritesReusePersistedAccessGuard(string scenario, bool allowed)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser caller, Organisation organisation, Organisation other) = await SeedOrganisations(setup);
        if (scenario.StartsWith("staff", StringComparison.Ordinal))
        {
            caller.UserTypeId = await StaffTypeId(setup);
        }
        else if (scenario == "unsupported user type")
        {
            caller.UserType = new UserType { Code = "OTHER", Name = "Test type" };
        }
        else if (scenario == "inactive user type")
        {
            await setup.UserTypes.Where(x => x.Id == caller.UserTypeId).ExecuteUpdateAsync(x => x.SetProperty(type => type.Active, false));
        }
        else if (scenario == "inactive user")
        {
            caller.Active = false;
        }
        await setup.SaveChangesAsync();

        if (scenario == "missing user type")
        {
            // Simulate an orphaned lookup in this isolated SQLite fixture.
            await setup.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF");
            try
            {
                await setup.Database.ExecuteSqlInterpolatedAsync($"UPDATE AspNetUsers SET UserTypeId = -1 WHERE Id = {caller.Id}");
            }
            finally
            {
                await setup.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON");
            }
        }

        string? selected = scenario switch
        {
            "staff no claim" or "customer missing selection" => null,
            "staff other claim" or "customer mismatched" => other.Id,
            "customer malformed selection" => "invalid",
            _ => organisation.Id
        };
        string? userId = scenario == "missing user ID" ? null : scenario == "missing user" ? Guid.NewGuid().ToString() : caller.Id;
        Organisation target = scenario == "staff other target" ? other : organisation;
        List<Claim> claims = [];
        if (userId is not null)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));
        }
        if (selected is not null)
        {
            claims.Add(new Claim("organisation_id", selected));
        }
        if (scenario == "customer duplicate selection")
        {
            claims.Add(new Claim("organisation_id", selected!));
        }

        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))
        };
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();
        string targetId = scenario == "customer null target" ? null! : target.Id;
        Result<string> update = await service.UpdateOrganisation(new UpdateOrganisationRequest { OrganisationId = targetId, Name = "Changed" });
        Result<string> toggle = await service.ToggleOrganisationStatus(new ToggleOrganisationStatusRequest { OrganisationId = targetId });
        ResultStatus expected = allowed ? ResultStatus.Success : scenario == "customer null target" ? ResultStatus.ValidationError : ResultStatus.Forbidden;
        Assert.Equal(expected, update.Status);
        Assert.Equal(expected, toggle.Status);

        await using NexoraDbContext reader = fixture.CreateContext();
        Organisation stored = await reader.Organisations.SingleAsync(x => x.Id == target.Id);
        Assert.Equal(allowed ? "Changed" : target.Name, stored.Name);
        Assert.Equal(!allowed, stored.Active);
        string untouchedId = target.Id == organisation.Id ? other.Id : organisation.Id;
        Assert.True(await reader.Organisations.Where(x => x.Id == untouchedId).Select(x => x.Active).SingleAsync());
    }

    [Theory]
    [InlineData("unlimited and zero")]
    [InlineData("missing subscription")]
    [InlineData("missing usage")]
    public async Task GetOrganisationDoesNotInventSubscriptionOrUsage(string scenario)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser owner, Organisation organisation, _) = await SeedOrganisations(setup);
        if (scenario == "unlimited and zero")
        {
            await setup.PlanEntitlements.ExecuteUpdateAsync(x => x.SetProperty(e => e.MaxStaticQrCodes, (long?)null).SetProperty(e => e.MaxDynamicQrCodes, 0L));
        }
        else if (scenario == "missing subscription")
        {
            await setup.Subscriptions.ExecuteDeleteAsync();
        }
        else
        {
            await setup.OrganisationQrUsages.ExecuteDeleteAsync();
        }

        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, owner.Id, organisation.Id);
        Result<OrganisationDetailsResponse> result = await scope.ServiceProvider.GetRequiredService<IOrganisationService>()
            .GetOrganisation(new GetOrganisationRequest { OrganisationId = organisation.Id });
        Assert.True(result.IsSuccess);
        OrganisationDetailsResponse details = Assert.IsType<OrganisationDetailsResponse>(result.Value);
        Assert.Equal(scenario == "missing subscription", details.CurrentSubscription is null);
        Assert.Equal(scenario == "missing usage", details.QrUsage is null);
        Assert.Null(details.QrUsage?.MaxStaticQrCodes);
        Assert.Null(details.QrUsage?.RemainingStaticQrCodes);
        Assert.Equal(scenario == "unlimited and zero" ? 0L : null, details.QrUsage?.RemainingDynamicQrCodes);
        await using NexoraDbContext reader = fixture.CreateContext();
        Assert.Equal(scenario == "missing subscription" ? 0 : 1, await reader.Subscriptions.CountAsync());
        Assert.Equal(scenario == "missing usage" ? 0 : 1, await reader.OrganisationQrUsages.CountAsync());
    }

    [Fact]
    public async Task GetOrganisationsFiltersCurrentSubscriptionAndIncludesEndOfDay()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (_, Organisation matching, Organisation noSubscription) = await SeedOrganisations(setup);
        matching.Name = "Matching plan";
        noSubscription.Name = "Matching without subscription";
        noSubscription.Active = false;
        await setup.SaveChangesAsync();
        DateTime date = new(2025, 6, 12, 0, 0, 0, DateTimeKind.Utc);
        await setup.Organisations.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CreatedAt, date.AddDays(1).AddTicks(-1)));
        Subscription subscription = Assert.Single(matching.Subscriptions);
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();

        GetOrganisationsRequest request = new() { SearchTerm = "  Matching  ", Active = true, PlanId = subscription.PlanId,
            SubscriptionStatusId = subscription.SubscriptionStatusId, StartDate = "2025-06-12", EndDate = "2025-06-12" };
        Result<PagedResponse<OrganisationResponse>> result = await service.GetOrganisations(request);
        OrganisationResponse found = Assert.Single(Assert.IsType<PagedResponse<OrganisationResponse>>(result.Value).Items!);
        Assert.Equal(matching.Id, found.OrganisationId);
        Assert.Equal(subscription.PlanId, found.PlanId);
        Assert.Equal(2, found.TotalMembers);
        Assert.All(found.Members, x => Assert.Equal(matching.Id, x.OrganisationId));

        Result<PagedResponse<OrganisationResponse>> inactive = await service.GetOrganisations(new GetOrganisationsRequest { Active = false });
        OrganisationResponse withoutPlan = Assert.Single(Assert.IsType<PagedResponse<OrganisationResponse>>(inactive.Value).Items!);
        Assert.Equal(noSubscription.Id, withoutPlan.OrganisationId);
        Assert.Null(withoutPlan.PlanId);
        Assert.Null(withoutPlan.SubscriptionStatus);
        request.StartDate = "2025-06-13";
        request.EndDate = "2025-06-13";
        Assert.Empty(Assert.IsType<PagedResponse<OrganisationResponse>>((await service.GetOrganisations(request)).Value).Items!);
    }

    [Fact]
    public async Task GetOrganisationsBreaksTimestampTiesAcrossPages()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        Organisation first = new() { Name = "Zebra" };
        Organisation second = new() { Name = "Alpha" };
        setup.Organisations.AddRange(first, second);
        await setup.SaveChangesAsync();
        DateTime date = new(2025, 6, 12);
        await setup.Organisations.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CreatedAt, date));
        string[] orderedIds = await setup.Organisations.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();

        for (int pageNumber = 1; pageNumber <= 2; pageNumber++)
        {
            Result<PagedResponse<OrganisationResponse>> result = await service.GetOrganisations(new GetOrganisationsRequest { PageNumber = pageNumber, PageSize = 1 });
            PagedResponse<OrganisationResponse> page = Assert.IsType<PagedResponse<OrganisationResponse>>(result.Value);
            Assert.Equal(orderedIds[pageNumber - 1], Assert.Single(page.Items!).OrganisationId);
            MetaData metadata = Assert.IsType<MetaData>(page.MetaData);
            Assert.Equal(pageNumber, metadata.CurrentPage);
            Assert.Equal(2, metadata.TotalCount);
            Assert.Equal(2, metadata.TotalPages);
        }
    }

    [Theory]
    [InlineData("FirstMatch")]
    [InlineData("LastMatch")]
    [InlineData("emailmatch@example.test")]
    public async Task GetOrganisationMembersCombinesSearchRoleStatusAndDate(string search)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser owner, Organisation organisation, Organisation other) = await SeedOrganisations(setup);
        OrganisationMembership membership = await setup.OrganisationMemberships.Include(x => x.User).SingleAsync(x => x.OrganisationId == organisation.Id && x.UserId != owner.Id);
        membership.User.FirstName = "FirstMatch";
        membership.User.LastName = "LastMatch";
        membership.User.Email = "emailmatch@example.test";
        membership.Active = false;
        await setup.SaveChangesAsync();
        DateTime day = new(2025, 7, 17);
        await setup.OrganisationMemberships.Where(x => x.Id == membership.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CreatedAt, day));
        string roleId = await setup.UserRoles.Where(x => x.OrganisationMembershipId == membership.Id).Select(x => x.RoleId).SingleAsync();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, owner.Id, organisation.Id);
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();

        GetOrganisationMembersRequest request = new() { OrganisationId = organisation.Id, RoleId = roleId, Active = false, SearchTerm = search,
            StartDate = "2025-07-17", EndDate = "2025-07-17", PageSize = 1 };
        Result<PagedResponse<OrganisationMemberResponse>> result = await service.GetOrganisationMembers(request);
        PagedResponse<OrganisationMemberResponse> page = Assert.IsType<PagedResponse<OrganisationMemberResponse>>(result.Value);
        OrganisationMemberResponse found = Assert.Single(page.Items!);
        Assert.Equal(membership.Id, found.MembershipId);
        Assert.Equal(organisation.Id, found.OrganisationId);
        Assert.Equal("MEMBER", found.RoleCode);
        Assert.False(found.MembershipActive);
        Assert.Equal(1, Assert.IsType<MetaData>(page.MetaData).TotalCount);
        request.OrganisationId = other.Id;
        Assert.Equal(ResultStatus.Forbidden, (await service.GetOrganisationMembers(request)).Status);
    }

    [Fact]
    public async Task GetOrganisationMembersOrdersByNameAndReturnsEmptyAndMissingResults()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (_, Organisation organisation, _) = await SeedOrganisations(setup);
        Organisation empty = new() { Name = "No members" };
        setup.Organisations.Add(empty);
        ApplicationUser staff = await ClaimsControllerTests.AddUser(setup, "membership-reader", SeedingConstants.UserTypes.StaffCode);
        await setup.SaveChangesAsync();
        string[] expected = await setup.OrganisationMemberships.Where(x => x.OrganisationId == organisation.Id)
            .OrderBy(x => x.User.LastName).ThenBy(x => x.User.FirstName).ThenBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, staff.Id, null);
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();

        GetOrganisationMembersRequest request = new() { OrganisationId = organisation.Id, PageSize = 1 };
        for (int index = 0; index < expected.Length; index++)
        {
            request.PageNumber = index + 1;
            PagedResponse<OrganisationMemberResponse> page = Assert.IsType<PagedResponse<OrganisationMemberResponse>>((await service.GetOrganisationMembers(request)).Value);
            Assert.Equal(expected[index], Assert.Single(page.Items!).MembershipId);
            Assert.Equal(expected.Length, Assert.IsType<MetaData>(page.MetaData).TotalCount);
        }

        PagedResponse<OrganisationMemberResponse> emptyPage = Assert.IsType<PagedResponse<OrganisationMemberResponse>>((await service.GetOrganisationMembers(new GetOrganisationMembersRequest { OrganisationId = empty.Id })).Value);
        Assert.Empty(emptyPage.Items!);
        Assert.Equal(0, Assert.IsType<MetaData>(emptyPage.MetaData).TotalCount);
        Assert.Equal(ResultStatus.NotFound, (await service.GetOrganisationMembers(new GetOrganisationMembersRequest { OrganisationId = Guid.NewGuid().ToString() })).Status);
    }

    [Theory]
    [InlineData("invalid organisation", ResultStatus.ValidationError)]
    [InlineData("invalid membership", ResultStatus.ValidationError)]
    [InlineData("missing membership", ResultStatus.NotFound)]
    [InlineData("other organisation membership", ResultStatus.NotFound)]
    public async Task GetOrganisationMemberValidatesIdentifiersAndOwnership(string scenario, ResultStatus expected)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser owner, Organisation organisation, Organisation other) = await SeedOrganisations(setup);
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, owner.Id, organisation.Id);
        string membershipId = scenario == "other organisation membership" ? Assert.Single(other.Memberships).Id : Guid.NewGuid().ToString();
        GetOrganisationMemberRequest request = new()
        {
            OrganisationId = scenario == "invalid organisation" ? "invalid" : organisation.Id,
            MembershipId = scenario == "invalid membership" ? "invalid" : membershipId
        };
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();
        Assert.Equal(expected, (await service.GetOrganisationMember(request)).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MembershipWriteRollsBackWhenCommitFails(bool leaving)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser owner, Organisation organisation, _) = await SeedOrganisations(setup);
        OrganisationMembership target = await setup.OrganisationMemberships.SingleAsync(x => x.OrganisationId == organisation.Id && x.UserId != owner.Id);
        target.IsCurrent = true;
        await setup.SaveChangesAsync();
        int auditsBefore = await setup.AuditTrails.CountAsync();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue(), new RejectCommit());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, leaving ? target.UserId : owner.Id, organisation.Id);
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();
        Func<Task<Result<string>>> operation = leaving
            ? () => service.LeaveOrganisation(new GetOrganisationRequest { OrganisationId = organisation.Id })
            : () => service.ToggleOrganisationMemberStatus(new GetOrganisationMemberRequest { OrganisationId = organisation.Id, MembershipId = target.Id });

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(operation);
        Assert.Equal("Controlled information update commit failure.", error.Message);
        await using NexoraDbContext reader = fixture.CreateContext();
        OrganisationMembership unchanged = await reader.OrganisationMemberships.SingleAsync(x => x.Id == target.Id);
        Assert.True(unchanged.Active);
        Assert.True(unchanged.IsCurrent);
        Assert.Equal(auditsBefore, await reader.AuditTrails.CountAsync());
    }

    [Fact]
    public async Task GetOrganisationStatisticsCountsRegistrationPeriodsUsingUtc()
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        DateTime today = DateTime.UtcNow.Date;
        DateTime month = new(today.Year, today.Month, 1);
        DateTime year = new(today.Year, 1, 1);
        DateTime[] dates = [today, today.AddTicks(-1), month.AddTicks(-1), year.AddTicks(-1)];
        foreach (DateTime date in dates)
        {
            Organisation organisation = new() { Name = $"Organisation {Guid.NewGuid():N}" };
            setup.Organisations.Add(organisation);
            await setup.SaveChangesAsync();
            await setup.Organisations.Where(x => x.Id == organisation.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CreatedAt, date));
        }

        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();
        OrganisationStatisticsResponse totals = Assert.IsType<OrganisationStatisticsResponse>((await service.GetOrganisationStatistics()).Value);
        Assert.Equal(dates.Length, totals.TotalOrganisations);
        Assert.Equal(dates.Count(x => x >= today && x < today.AddDays(1)), totals.OrganisationsRegisteredToday);
        Assert.Equal(dates.Count(x => x >= month && x < month.AddMonths(1)), totals.OrganisationsRegisteredThisMonth);
        Assert.Equal(dates.Count(x => x >= year && x < year.AddYears(1)), totals.OrganisationsRegisteredThisYear);
    }

    [SqlServerTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentMembershipWritesPreserveEveryCommittedChange(bool leaving)
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraMembershipWrites_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext setup = new(options);
        try
        {
            await setup.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(setup);
            (ApplicationUser owner, Organisation organisation, _) = await SeedOrganisations(setup);
            OrganisationMembership member = await setup.OrganisationMemberships.SingleAsync(x => x.OrganisationId == organisation.Id && x.UserId != owner.Id);
            member.IsCurrent = true;
            await setup.SaveChangesAsync();

            ToggleReadGate gate = new("OrganisationMemberships", transactionalOnly: true);
            DbContextOptions<NexoraDbContext> gated = new DbContextOptionsBuilder<NexoraDbContext>(options).AddInterceptors(gate).Options;
            await using WebApplication app = CreateApp(new RecordingQueue(), builder => builder.Services.AddScoped(_ => new NexoraDbContext(gated)));
            await using AsyncServiceScope first = app.Services.CreateAsyncScope();
            await using AsyncServiceScope second = app.Services.CreateAsyncScope();
            SetOrganisationContext(first.ServiceProvider, leaving ? member.UserId : owner.Id, organisation.Id);
            IOrganisationService firstService = first.ServiceProvider.GetRequiredService<IOrganisationService>();
            IOrganisationService secondService = second.ServiceProvider.GetRequiredService<IOrganisationService>();
            GetOrganisationRequest leave = new() { OrganisationId = organisation.Id };
            GetOrganisationMemberRequest toggle = new() { OrganisationId = organisation.Id, MembershipId = member.Id };
            Task<Result<string>> left = leaving ? firstService.LeaveOrganisation(leave) : firstService.ToggleOrganisationMemberStatus(toggle);
            Task<Result<string>> right = leaving ? secondService.LeaveOrganisation(leave) : secondService.ToggleOrganisationMemberStatus(toggle);
            Task<Result<string>[]> writes = Task.WhenAll(left, right);
            Result<string>[] results;
            try
            {
                await gate.BothRead.Task.WaitAsync(TimeSpan.FromSeconds(30));
            }
            finally
            {
                gate.Release.TrySetResult();
                results = await writes.WaitAsync(TimeSpan.FromSeconds(45));
            }

            Assert.All(results, x => Assert.True(x.IsSuccess || x.Status == ResultStatus.Conflict || (leaving && x.Status == ResultStatus.NotFound)));
            int commits = results.Count(x => x.IsSuccess);
            await using NexoraDbContext reader = new(options);
            OrganisationMembership stored = await reader.OrganisationMemberships.SingleAsync(x => x.Id == member.Id);
            if (leaving)
            {
                Assert.Equal(1, commits);
                Assert.False(stored.Active);
            }
            else
            {
                Assert.InRange(commits, 1, 2);
                Assert.Equal(commits == 2, stored.Active);
            }

            Assert.False(stored.IsCurrent);
            Assert.True(await reader.OrganisationMemberships.AnyAsync(x => x.UserId == owner.Id && x.OrganisationId == organisation.Id && x.Active && x.IsCurrent));
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }

    [Theory]
    [InlineData("invalid organisation", ResultStatus.ValidationError)]
    [InlineData("invalid membership", ResultStatus.ValidationError)]
    [InlineData("missing membership", ResultStatus.NotFound)]
    [InlineData("membership in another organisation", ResultStatus.NotFound)]
    [InlineData("request for another organisation", ResultStatus.Forbidden)]
    public async Task ToggleOrganisationMemberStatusRejectsInvalidOrOutOfScopeTargets(string scenario, ResultStatus expected)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser owner, Organisation organisation, Organisation other) = await SeedOrganisations(setup);
        OrganisationMembership otherMembership = Assert.Single(other.Memberships);
        int auditsBefore = await setup.AuditTrails.CountAsync();
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, owner.Id, organisation.Id);
        GetOrganisationMemberRequest request = new()
        {
            OrganisationId = scenario == "invalid organisation" ? "invalid" : scenario == "request for another organisation" ? other.Id : organisation.Id,
            MembershipId = scenario == "invalid membership" ? "invalid" : scenario == "missing membership" ? Guid.NewGuid().ToString() : otherMembership.Id
        };
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();
        Assert.Equal(expected, (await service.ToggleOrganisationMemberStatus(request)).Status);
        Assert.True(await setup.OrganisationMemberships.AnyAsync(x => x.Id == otherMembership.Id && x.Active));
        Assert.Equal(auditsBefore, await setup.AuditTrails.CountAsync());
    }

    [Theory]
    [InlineData(false, ResultStatus.Conflict)]
    [InlineData(true, ResultStatus.Success)]
    public async Task LeaveOrganisationRequiresAnotherEligibleOwner(bool otherOwnerActive, ResultStatus expected)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        (ApplicationUser owner, Organisation organisation, Organisation other) = await SeedOrganisations(setup);
        ApplicationUser replacement = await ClaimsControllerTests.AddUser(setup, "other-owner");
        ApplicationRole ownerRole = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        OrganisationMembership otherOwner = new() { Organisation = organisation, User = replacement, Active = otherOwnerActive };
        setup.UserRoles.Add(new ApplicationUserRole { User = replacement, Role = ownerRole, OrganisationMembership = otherOwner });
        await setup.SaveChangesAsync();

        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, owner.Id, organisation.Id);
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();
        Result<string> result = await service.LeaveOrganisation(new GetOrganisationRequest { OrganisationId = organisation.Id });
        Assert.Equal(expected, result.Status);

        OrganisationMembership original = await setup.OrganisationMemberships.AsNoTracking().SingleAsync(x => x.OrganisationId == organisation.Id && x.UserId == owner.Id);
        Assert.Equal(!otherOwnerActive, original.Active);
        Assert.Equal(!otherOwnerActive, original.IsCurrent);
        Assert.True(await setup.OrganisationMemberships.AnyAsync(x => x.OrganisationId == other.Id && x.UserId == owner.Id && x.Active));
        Assert.True(await setup.UserRoles.AnyAsync(x => x.OrganisationMembershipId == original.Id && x.RoleId == ownerRole.Id));
        Assert.True(await setup.OrganisationMemberships.AnyAsync(x => x.Id == otherOwner.Id && x.Active == otherOwnerActive));
    }

    [Theory]
    [InlineData("none", false)]
    [InlineData("eligible", true)]
    [InlineData("inactive membership", false)]
    [InlineData("inactive user", false)]
    [InlineData("inactive assignment", false)]
    [InlineData("inactive role", false)]
    [InlineData("inactive role type", false)]
    [InlineData("other organisation", false)]
    [InlineData("admin target", true)]
    [InlineData("member target", true)]
    public async Task ToggleOrganisationMemberStatusRequiresAnotherEligibleOwnerOnlyForOwnerDeactivation(string scenario, bool allowed)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        ApplicationUser caller = await ClaimsControllerTests.AddUser(setup, "owner-guard-staff", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser targetUser = await ClaimsControllerTests.AddUser(setup, "owner-guard-target");
        Organisation organisation = new() { Name = "Owner guard target" };
        OrganisationMembership target = new() { Organisation = organisation, User = targetUser, IsCurrent = true };
        string roleCode = scenario switch
        {
            "admin target" => SeedingConstants.Roles.AdminCode,
            "member target" => SeedingConstants.Roles.MemberCode,
            _ => SeedingConstants.Roles.OwnerCode
        };
        ApplicationRole role = await setup.Roles.Include(x => x.RoleType).SingleAsync(x => x.Code == roleCode);
        setup.UserRoles.Add(new ApplicationUserRole { User = targetUser, Role = role, OrganisationMembership = target });
        OrganisationMembership? other = null;
        if (roleCode == SeedingConstants.Roles.OwnerCode && scenario != "none")
        {
            ApplicationUser otherUser = await ClaimsControllerTests.AddUser(setup, "owner-guard-other");
            otherUser.Active = scenario != "inactive user";
            other = new OrganisationMembership
            {
                Organisation = scenario == "other organisation" ? new Organisation { Name = "Other organisation" } : organisation,
                User = otherUser,
                Active = scenario != "inactive membership"
            };
            setup.UserRoles.Add(new ApplicationUserRole { User = otherUser, Role = role, OrganisationMembership = other, Active = scenario != "inactive assignment" });
            role.Active = scenario != "inactive role";
            role.RoleType.Active = scenario != "inactive role type";
        }
        await setup.SaveChangesAsync();

        int auditsBefore = await setup.AuditTrails.CountAsync();
        DateTime updatedBefore = target.UpdatedAt;
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, caller.Id, null);
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();
        Result<string> result = await service.ToggleOrganisationMemberStatus(new GetOrganisationMemberRequest { OrganisationId = organisation.Id, MembershipId = target.Id });

        await using NexoraDbContext reader = fixture.CreateContext();
        OrganisationMembership stored = await reader.OrganisationMemberships.SingleAsync(x => x.Id == target.Id);
        Assert.Equal(!allowed, stored.Active);
        Assert.Equal(!allowed, stored.IsCurrent);
        Assert.True(await reader.UserRoles.AnyAsync(x => x.OrganisationMembershipId == target.Id && x.RoleId == role.Id));
        if (other is not null)
        {
            Assert.True(await reader.OrganisationMemberships.AnyAsync(x => x.Id == other.Id && x.Active == other.Active));
        }

        if (allowed)
        {
            Assert.True(result.IsSuccess);
            Assert.Equal(target.Id, result.Value);
        }
        else
        {
            Assert.Equal(ResultStatus.Conflict, result.Status);
            Assert.Equal("The last active owner cannot be deactivated.", result.Error);
            Assert.Equal(updatedBefore, stored.UpdatedAt);
            Assert.Equal(auditsBefore, await reader.AuditTrails.CountAsync());
        }
    }

    [Theory]
    [InlineData("same organisation", false)]
    [InlineData("no active membership", true)]
    [InlineData("another organisation", true)]
    public async Task ToggleOrganisationMemberStatusOnlyReactivatesWhenNoActiveMembershipExistsInSameOrganisation(string scenario, bool allowed)
    {
        using SqliteTestDatabase fixture = new();
        await using NexoraDbContext setup = fixture.CreateContext();
        ApplicationUser caller = await ClaimsControllerTests.AddUser(setup, "reactivation-staff", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser user = await ClaimsControllerTests.AddUser(setup, "reactivation-user");
        ApplicationRole role = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.MemberCode);
        Organisation organisation = new() { Name = "Reactivation target" };
        OrganisationMembership historical = new() { Organisation = organisation, User = user, Active = false };
        ApplicationUserRole assignment = new() { User = user, Role = role, OrganisationMembership = historical };
        ApplicationUserClaim claim = new() { User = user, OrganisationMembership = historical, ClaimType = "permission", ClaimValue = "get-organisation", Active = true };
        setup.AddRange(assignment, claim);
        OrganisationMembership? active = null;
        if (scenario != "no active membership")
        {
            Organisation activeOrganisation = scenario == "same organisation" ? organisation : new Organisation { Name = "Other active organisation" };
            active = new OrganisationMembership { Organisation = activeOrganisation, User = user, IsCurrent = true };
            setup.UserRoles.Add(new ApplicationUserRole { User = user, Role = role, OrganisationMembership = active });
        }

        await setup.SaveChangesAsync();
        int auditsBefore = await setup.AuditTrails.CountAsync();
        DateTime historicalUpdatedBefore = historical.UpdatedAt;
        await using WebApplication app = CreateApp(fixture, new RecordingQueue());
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        SetOrganisationContext(scope.ServiceProvider, caller.Id, null);
        IOrganisationService service = scope.ServiceProvider.GetRequiredService<IOrganisationService>();
        Result<string> result = await service.ToggleOrganisationMemberStatus(new GetOrganisationMemberRequest { OrganisationId = organisation.Id, MembershipId = historical.Id });

        await using NexoraDbContext reader = fixture.CreateContext();
        OrganisationMembership stored = await reader.OrganisationMemberships.SingleAsync(x => x.Id == historical.Id);
        Assert.Equal(allowed, stored.Active);
        Assert.False(stored.IsCurrent);
        Assert.True(await reader.UserRoles.AnyAsync(x => x.Id == assignment.Id && x.OrganisationMembershipId == historical.Id && x.RoleId == role.Id && x.Active));
        Assert.True(await reader.UserClaims.AnyAsync(x => x.Id == claim.Id && x.OrganisationMembershipId == historical.Id && x.ClaimValue == claim.ClaimValue && x.Active));
        if (active is not null)
        {
            OrganisationMembership existing = await reader.OrganisationMemberships.SingleAsync(x => x.Id == active.Id);
            Assert.True(existing.Active);
            Assert.True(existing.IsCurrent);
            Assert.Equal(active.UpdatedAt, existing.UpdatedAt);
        }

        Assert.Equal(1, await reader.OrganisationMemberships.CountAsync(x => x.UserId == user.Id && x.OrganisationId == organisation.Id && x.Active));
        if (allowed)
        {
            Assert.True(result.IsSuccess);
            Assert.Equal(historical.Id, result.Value);
        }
        else
        {
            Assert.Equal(ResultStatus.Conflict, result.Status);
            Assert.Equal("The user already has an active membership in this organisation.", result.Error);
            Assert.Equal(historicalUpdatedBefore, stored.UpdatedAt);
            Assert.Equal(auditsBefore, await reader.AuditTrails.CountAsync());
        }
    }

    [SqlServerTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentMembershipTogglesPreserveOwnerAndActiveMembershipConstraints(bool reactivate)
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraMembershipIntegrity_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext setup = new(options);
        try
        {
            await setup.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(setup);
            ApplicationUser caller = await ClaimsControllerTests.AddUser(setup, "race-staff", SeedingConstants.UserTypes.StaffCode);
            ApplicationUser firstUser = await ClaimsControllerTests.AddUser(setup, "race-first-user");
            ApplicationUser secondUser = reactivate ? firstUser : await ClaimsControllerTests.AddUser(setup, "race-second-user");
            string roleCode = reactivate ? SeedingConstants.Roles.MemberCode : SeedingConstants.Roles.OwnerCode;
            ApplicationRole role = await setup.Roles.SingleAsync(x => x.Code == roleCode);
            Organisation organisation = new() { Name = "Membership race" };
            OrganisationMembership firstMembership = new() { User = firstUser, Organisation = organisation, Active = !reactivate, IsCurrent = !reactivate };
            OrganisationMembership secondMembership = new() { User = secondUser, Organisation = organisation, Active = !reactivate, IsCurrent = !reactivate };
            setup.UserRoles.AddRange(
                new ApplicationUserRole { User = firstUser, Role = role, OrganisationMembership = firstMembership },
                new ApplicationUserRole { User = secondUser, Role = role, OrganisationMembership = secondMembership });
            await setup.SaveChangesAsync();
            int auditsBefore = await setup.AuditTrails.CountAsync();

            ToggleReadGate gate = new("OrganisationMemberships", transactionalOnly: true);
            DbContextOptions<NexoraDbContext> gated = new DbContextOptionsBuilder<NexoraDbContext>(options).AddInterceptors(gate).Options;
            await using WebApplication app = CreateApp(new RecordingQueue(), builder => builder.Services.AddScoped(_ => new NexoraDbContext(gated)));
            await using AsyncServiceScope first = app.Services.CreateAsyncScope();
            await using AsyncServiceScope second = app.Services.CreateAsyncScope();
            SetOrganisationContext(first.ServiceProvider, caller.Id, null);
            IOrganisationService firstService = first.ServiceProvider.GetRequiredService<IOrganisationService>();
            IOrganisationService secondService = second.ServiceProvider.GetRequiredService<IOrganisationService>();
            Task<Result<string>> left = firstService.ToggleOrganisationMemberStatus(new GetOrganisationMemberRequest { OrganisationId = organisation.Id, MembershipId = firstMembership.Id });
            Task<Result<string>> right = secondService.ToggleOrganisationMemberStatus(new GetOrganisationMemberRequest { OrganisationId = organisation.Id, MembershipId = secondMembership.Id });
            Task<Result<string>[]> writes = Task.WhenAll(left, right);
            Result<string>[] results;
            try
            {
                await gate.BothRead.Task.WaitAsync(TimeSpan.FromSeconds(30));
            }
            finally
            {
                gate.Release.TrySetResult();
                results = await writes.WaitAsync(TimeSpan.FromSeconds(45));
            }

            Result<string> committed = Assert.Single(results, x => x.IsSuccess);
            Assert.Single(results, x => x.Status == ResultStatus.Conflict);
            await using NexoraDbContext reader = new(options);
            List<OrganisationMembership> memberships = await reader.OrganisationMemberships.Where(x => x.OrganisationId == organisation.Id).ToListAsync();
            Assert.Equal(2, memberships.Count);
            OrganisationMembership active = Assert.Single(memberships, x => x.Active);
            OrganisationMembership inactive = Assert.Single(memberships, x => !x.Active);
            Assert.Equal(reactivate ? active.Id : inactive.Id, committed.Value);
            Assert.False(inactive.IsCurrent);
            Assert.Equal(!reactivate, active.IsCurrent);
            Assert.Equal(auditsBefore + 1, await reader.AuditTrails.CountAsync());
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ConcurrentAccountAndMembershipWritesPreserveAnEligibleOwner(bool bulk, bool leaving)
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = $"NexoraCrossOwnerWrites_{Guid.NewGuid():N}",
            MultipleActiveResultSets = false
        };
        DbContextOptions<NexoraDbContext> options = new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using NexoraDbContext setup = new(options);
        try
        {
            await setup.Database.MigrateAsync();
            await SeedApplicationData.EnsurePopulated(setup);
            ApplicationUser firstOwner = await ClaimsControllerTests.AddUser(setup, "account-owner");
            ApplicationUser secondOwner = await ClaimsControllerTests.AddUser(setup, "membership-owner");
            ApplicationRole owner = await setup.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
            Organisation organisation = new() { Name = "Concurrent ownership" };
            OrganisationMembership accountMembership = new() { Organisation = organisation, User = firstOwner };
            OrganisationMembership target = new() { Organisation = organisation, User = secondOwner, IsCurrent = true };
            setup.UserRoles.AddRange(
                new ApplicationUserRole { User = firstOwner, Role = owner, OrganisationMembership = accountMembership },
                new ApplicationUserRole { User = secondOwner, Role = owner, OrganisationMembership = target });
            await setup.SaveChangesAsync();
            int audits = await setup.AuditTrails.CountAsync();

            ToggleReadGate gate = new("AspNetUsers", transactionalOnly: true, alternativeTable: "OrganisationMemberships");
            DbContextOptions<NexoraDbContext> gated = new DbContextOptionsBuilder<NexoraDbContext>(options).AddInterceptors(gate).Options;
            await using WebApplication app = CreateApp(new RecordingQueue(), builder => builder.Services.AddScoped(_ => new NexoraDbContext(gated)));
            await using AsyncServiceScope accountScope = app.Services.CreateAsyncScope();
            await using AsyncServiceScope membershipScope = app.Services.CreateAsyncScope();
            SetOrganisationContext(accountScope.ServiceProvider, secondOwner.Id, organisation.Id);
            IUserService users = accountScope.ServiceProvider.GetRequiredService<IUserService>();
            IOrganisationService organisations = membershipScope.ServiceProvider.GetRequiredService<IOrganisationService>();

            async Task<bool> ToggleAccount()
            {
                if (bulk)
                {
                    Result<ToggleUsersStatusResponse> result = await users.ToggleUsersStatus(new ToggleUsersStatusRequest { UserIds = [firstOwner.Id] });
                    if (result.Status == ResultStatus.Conflict)
                    {
                        return false;
                    }

                    Assert.True(result.IsSuccess);
                    ToggleUsersStatusResponse response = Assert.IsType<ToggleUsersStatusResponse>(result.Value);
                    if (response.Toggled.Count == 0)
                    {
                        SkippedUserResponse skipped = Assert.Single(response.Skipped);
                        Assert.Equal(firstOwner.Id, skipped.UserId);
                        Assert.Contains("only eligible active Owner", skipped.Reason);
                        return false;
                    }

                    Assert.Equal(firstOwner.Id, Assert.Single(response.Toggled).UserId);
                    Assert.Empty(response.Skipped);
                    return true;
                }

                Result<string> single = await users.ToggleUserStatus(new GetUserRequest { UserId = firstOwner.Id });
                Assert.True(single.IsSuccess || single.Status == ResultStatus.Conflict);
                if (single.IsSuccess)
                {
                    Assert.Equal(firstOwner.Id, single.Value);
                }
                return single.IsSuccess;
            }

            Task<bool> account = ToggleAccount();
            Task<Result<string>> membership = leaving
                ? organisations.LeaveOrganisation(new GetOrganisationRequest { OrganisationId = organisation.Id })
                : organisations.ToggleOrganisationMemberStatus(new GetOrganisationMemberRequest { OrganisationId = organisation.Id, MembershipId = target.Id });
            try
            {
                await gate.BothRead.Task.WaitAsync(TimeSpan.FromSeconds(30));
            }
            finally
            {
                gate.Release.TrySetResult();
                await Task.WhenAll(account, membership).WaitAsync(TimeSpan.FromSeconds(45));
            }

            bool accountCommitted = await account;
            Result<string> membershipResult = await membership;
            Assert.True(membershipResult.IsSuccess || membershipResult.Status == ResultStatus.Conflict);
            Assert.NotEqual(accountCommitted, membershipResult.IsSuccess);
            if (membershipResult.IsSuccess)
            {
                Assert.Equal(leaving ? organisation.Id : target.Id, membershipResult.Value);
            }

            await using NexoraDbContext reader = new(options);
            Assert.Equal(!accountCommitted, await reader.Users.Where(x => x.Id == firstOwner.Id).Select(x => x.Active).SingleAsync());
            OrganisationMembership stored = await reader.OrganisationMemberships.SingleAsync(x => x.Id == target.Id);
            Assert.Equal(!membershipResult.IsSuccess, stored.Active);
            Assert.Equal(!membershipResult.IsSuccess, stored.IsCurrent);
            Assert.True(await reader.OrganisationMemberships.AnyAsync(x => x.Id == accountMembership.Id && x.Active));
            Assert.True(await reader.Users.AnyAsync(x => x.Id == secondOwner.Id && x.Active));
            Assert.Equal(1, await reader.UserRoles.CountAsync(x => x.RoleId == owner.Id && x.Active && x.User.Active &&
                x.OrganisationMembership!.OrganisationId == organisation.Id && x.OrganisationMembership.Active
                && x.Role.Active && x.Role.RoleType.Active));
            string changedId = accountCommitted ? firstOwner.Id : target.Id;
            Assert.Equal(audits + 1, await reader.AuditTrails.CountAsync());
            Assert.Equal(1, await reader.AuditTrails.CountAsync(x => x.EntityId == changedId && x.EventName == AppConstants.Auditing.UpdatedEvent));
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }
}