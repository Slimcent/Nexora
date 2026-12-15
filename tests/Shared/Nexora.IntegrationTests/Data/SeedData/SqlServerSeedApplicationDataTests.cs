using Nexora.IntegrationTests.Shared.Application.Infrastructures.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using System.Data.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Hosting;
using Nexora.Api.Extensions;
using Nexora.Caching.Extensions;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.Data.SeedData;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Enums;
using Nexora.Models.Results;
using Nexora.Models.Pagination;
using Shared.Application.Extensions;
using Shared.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Nexora.Models.Entities.Auditing;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.SubscriptionManagement;
using Xunit;

namespace Nexora.IntegrationTests.Data.SeedData;

public class SqlServerSeedApplicationDataTests
{
    [SqlServerFact]
    public async Task OrganisationClaimTableRenamePreservesRecordsAndRelationshipsInBothDirections()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        const string previous = "20261213154111_AddPlanEntitlementId";
        IMigrator migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(previous);
        await SeedApplicationData.EnsurePopulated(context);

        ApplicationRole role = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        long userTypeId = await context.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync();
        ApplicationUser user = new() { UserName = "claim-migration-user", UserTypeId = userTypeId };
        Organisation organisation = new() { Name = "Claim migration" };
        OrganisationMembership membership = new() { User = user, Organisation = organisation, Role = role };
        Permission permission = new() { Name = "Migration permission", ClaimValue = "claims-migrate", RoleTypeId = role.RoleTypeId };
        context.AddRange(user, organisation, permission);
        await context.SaveChangesAsync();
        await InsertHistoricalMembership(context, membership.Id, organisation.Id, user.Id, role.Id);

        string roleClaimId = Guid.NewGuid().ToString();
        string userClaimId = Guid.NewGuid().ToString();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [OrganisationRolePermissions] ([Id], [OrganisationId], [RoleId], [PermissionId], [Active], [CreatedAt], [UpdatedAt])
            VALUES ({roleClaimId}, {organisation.Id}, {role.Id}, {permission.Id}, 1, SYSUTCDATETIME(), SYSUTCDATETIME());
            INSERT INTO [OrganisationUserPermissions] ([Id], [OrganisationMembershipId], [PermissionId], [Active], [CreatedAt], [UpdatedAt])
            VALUES ({userClaimId}, {membership.Id}, {permission.Id}, 0, SYSUTCDATETIME(), SYSUTCDATETIME());
            """);

        await migrator.MigrateAsync("20261214152110_RenameOrganisationPermissionTables");
        OrganisationRoleClaim roleClaim = await context.OrganisationRoleClaims.AsNoTracking().Include(x => x.Permission).SingleAsync();
        OrganisationUserClaim userClaim = await context.OrganisationUserClaims.AsNoTracking().SingleAsync();
        string membershipId = await context.OrganisationUserClaims.Select(x => x.OrganisationMembership.Id).SingleAsync();
        Assert.Equal((roleClaimId, organisation.Id, role.Id, permission.Id, true),
            (roleClaim.Id, roleClaim.OrganisationId, roleClaim.RoleId, roleClaim.Permission.Id, roleClaim.Active));
        Assert.Equal((userClaimId, membership.Id, permission.Id, false),
            (userClaim.Id, membershipId, userClaim.PermissionId, userClaim.Active));
        context.OrganisationRoleClaims.Add(new OrganisationRoleClaim { OrganisationId = organisation.Id, RoleId = role.Id, PermissionId = permission.Id });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        context.ChangeTracker.Clear();
        context.OrganisationUserClaims.Add(new OrganisationUserClaim { OrganisationMembershipId = membership.Id, PermissionId = permission.Id });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        context.ChangeTracker.Clear();

        await migrator.MigrateAsync(previous);
        Assert.Equal(roleClaimId, await context.Database.SqlQueryRaw<string>("SELECT [Id] AS [Value] FROM [OrganisationRolePermissions]").SingleAsync());
        Assert.Equal(userClaimId, await context.Database.SqlQueryRaw<string>("SELECT [Id] AS [Value] FROM [OrganisationUserPermissions]").SingleAsync());
        await migrator.MigrateAsync("20261214152110_RenameOrganisationPermissionTables");
        Assert.Equal(roleClaimId, await context.OrganisationRoleClaims.Select(x => x.Id).SingleAsync());
        Assert.Equal(userClaimId, await context.OrganisationUserClaims.Select(x => x.Id).SingleAsync());
    }

    [SqlServerFact]
    public async Task PlanEntitlementMigrationPreservesRowsAndUniquePairs()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        const string previous = "20261213004052_ScopeUserClaimBlacklistAndKeyDirectPermissions";
        IMigrator migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(previous);
        Plan plan = new() { Code = "test-plan", Name = "Plan" };
        Feature first = new() { Code = "test-first", Name = "First feature" };
        Feature second = new() { Code = "test-second", Name = "Second feature" };
        context.AddRange(plan, first, second);
        await context.SaveChangesAsync();

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [PlanEntitlements] ([PlanId], [FeatureId], [Enabled], [Limit], [Active], [CreatedAt], [UpdatedAt])
            VALUES ({plan.Id}, {first.Id}, 1, 25, 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
                   ({plan.Id}, {second.Id}, 0, NULL, 1, SYSUTCDATETIME(), SYSUTCDATETIME());
            """);

        await context.Database.MigrateAsync();
        List<PlanEntitlement> entitlements = await context.Set<PlanEntitlement>().AsNoTracking().ToListAsync();
        Assert.Equal(2, entitlements.Count);
        Assert.All(entitlements, x => Assert.True(Guid.TryParseExact(x.Id, "D", out _)));
        Assert.NotEqual(entitlements[0].Id, entitlements[1].Id);
        Assert.Equal(25L, entitlements.Single(x => x.FeatureId == first.Id).Limit);
        context.Add(new PlanEntitlement { PlanId = plan.Id, FeatureId = first.Id });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        context.ChangeTracker.Clear();

        await migrator.MigrateAsync(previous);
        await context.Database.MigrateAsync();
        Assert.Equal(2, await context.Set<PlanEntitlement>().CountAsync());
    }

    [SqlServerFact]
    public async Task ClaimScopeMigrationBackfillsDirectAssignmentIdsAndSeparatesBlacklistScopes()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await context.GetService<IMigrator>().MigrateAsync("20261211135026_RenamePermissionClaimValueAndKeyOrganisationRolePermissions");
        await SeedApplicationData.EnsurePopulated(context);
        ApplicationRole role = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        long userTypeId = await context.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync();
        ApplicationUser user = new() { UserName = "migration-user", UserTypeId = userTypeId };
        Organisation first = new() { Name = "First scope" };
        Organisation second = new() { Name = "Second scope" };
        OrganisationMembership membership = new() { Organisation = first, User = user, RoleId = role.Id };
        Permission read = new() { ClaimValue = "migrate-read", Name = "Read", RoleTypeId = role.RoleTypeId };
        Permission write = new() { ClaimValue = "migrate-write", Name = "Write", RoleTypeId = role.RoleTypeId };
        context.AddRange(user, first, second, read, write);
        await context.SaveChangesAsync();
        await InsertHistoricalMembership(context, membership.Id, first.Id, user.Id, role.Id);

        foreach (Permission permission in new[] { read, write })
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [OrganisationUserPermissions] ([OrganisationMembershipId], [PermissionId], [Active], [CreatedAt], [UpdatedAt])
                VALUES ({membership.Id}, {permission.Id}, 1, SYSUTCDATETIME(), SYSUTCDATETIME());
                """);
        }

        await context.GetService<IMigrator>().MigrateAsync("20261213004052_ScopeUserClaimBlacklistAndKeyDirectPermissions");
        List<string> grantIds = await context.Database.SqlQueryRaw<string>("SELECT [Id] AS [Value] FROM [OrganisationUserPermissions]").ToListAsync();
        List<string> permissionIds = await context.Database.SqlQueryRaw<string>("SELECT [PermissionId] AS [Value] FROM [OrganisationUserPermissions]").ToListAsync();
        Assert.Equal(2, grantIds.Distinct().Count());
        Assert.All(grantIds, id => Assert.True(Guid.TryParseExact(id, "D", out _)));
        Assert.Equal(new[] { read.Id, write.Id }.Order(), permissionIds.Order());

        context.UserClaimBlacklist.AddRange(
            new UserClaimBlacklist { UserId = user.Id, Claim = "migrate-read" },
            new UserClaimBlacklist { UserId = user.Id, OrganisationId = first.Id, Claim = "migrate-read" },
            new UserClaimBlacklist { UserId = user.Id, OrganisationId = second.Id, Claim = "migrate-read" });
        await context.SaveChangesAsync();
        Assert.Equal(3, await context.UserClaimBlacklist.CountAsync());
        context.UserClaimBlacklist.Add(new UserClaimBlacklist { UserId = user.Id, OrganisationId = second.Id, Claim = "MIGRATE-READ" });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        context.ChangeTracker.Clear();
        SqlException duplicateGrant = await Assert.ThrowsAsync<SqlException>(() => context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [OrganisationUserPermissions] ([Id], [OrganisationMembershipId], [PermissionId], [Active], [CreatedAt], [UpdatedAt])
            VALUES ({Guid.NewGuid().ToString()}, {membership.Id}, {read.Id}, 1, SYSUTCDATETIME(), SYSUTCDATETIME());
            """));
        Assert.Equal(2601, duplicateGrant.Number);
    }

    private static Task<int> InsertHistoricalMembership(NexoraDbContext context, string membershipId, string organisationId, string userId, string roleId) =>
        context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [OrganisationMemberships] ([Id], [OrganisationId], [UserId], [RoleId], [Active], [CreatedAt], [UpdatedAt])
            VALUES ({membershipId}, {organisationId}, {userId}, {roleId}, 1, SYSUTCDATETIME(), SYSUTCDATETIME());
            """);

    [SqlServerFact]
    public async Task RoleCursorUsesSqlServerKeysetOrderingAndBindsFilters()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext reader = database.CreateContext();
        await reader.Database.MigrateAsync();
        await SeedApplicationData.EnsurePopulated(reader);
        long platformId = await reader.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        ApplicationRole first = new() { Name = "Cursor tie", NormalizedName = "CURSOR-1", Code = "CURSOR_A", RoleTypeId = platformId };
        ApplicationRole second = new() { Name = "Cursor tie", NormalizedName = "CURSOR-2", Code = "CURSOR_B", RoleTypeId = platformId };
        ApplicationRole third = new() { Name = "Cursor tie", NormalizedName = "CURSOR-3", Code = "CURSOR_C", RoleTypeId = platformId };
        reader.Roles.AddRange(first, second, third);
        await reader.SaveChangesAsync();

        await using WebApplication app = database.CreateApp(Environments.Production, services =>
        {
            IConfiguration settings = new ConfigurationBuilder().Build();
            services.AddSharedServices(settings).AddApplicationCaching(settings);
        });
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        GetRolesCursorRequest request = new() { PageSize = 1, SearchTerm = "Cursor tie", Active = true, RoleTypeId = platformId };
        ApplicationRole[] expected = new[] { first, second, third }.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        CursorPagedResponse<RoleResponse> firstPage = (await service.GetRolesByCursor(request)).Value!;
        Assert.Equal(expected[0].Id, Assert.Single(firstPage.Items).Id);
        Assert.True(firstPage.HasNextPage);

        reader.Roles.Remove(expected[0]);
        reader.Roles.Add(new ApplicationRole
        {
            Id = "00000000-0000-0000-0000-000000000001", Name = "Cursor tie", NormalizedName = "CURSOR-NEW", Code = "CURSOR_0", RoleTypeId = platformId
        });
        await reader.SaveChangesAsync();
        request.Cursor = firstPage.NextCursor;
        CursorPagedResponse<RoleResponse> secondPage = (await service.GetRolesByCursor(request)).Value!;
        Assert.Equal(expected[1].Id, Assert.Single(secondPage.Items).Id);
        request.Cursor = secondPage.NextCursor;
        CursorPagedResponse<RoleResponse> finalPage = (await service.GetRolesByCursor(request)).Value!;
        Assert.Equal(expected[2].Id, Assert.Single(finalPage.Items).Id);
        Assert.False(finalPage.HasNextPage);

        request.Descending = true;
        Assert.Equal(ResultStatus.ValidationError, (await service.GetRolesByCursor(request)).Status);
        request.Cursor = null;
        request.OrderBy = "Code";
        Assert.Equal(new[] { expected[1], expected[2] }.MaxBy(x => x.Code)!.Id, Assert.Single((await service.GetRolesByCursor(request)).Value!.Items).Id);
        request.Cursor = "invalid";
        Assert.Equal(ResultStatus.ValidationError, (await service.GetRolesByCursor(request)).Status);
        request.Cursor = null;
        request.PageSize = int.MaxValue;
        Assert.Equal(ResultStatus.ValidationError, (await service.GetRolesByCursor(request)).Status);
        request.PageSize = 1;
        request.SearchTerm = "no matching roles";
        Assert.Empty((await service.GetRolesByCursor(request)).Value!.Items);
    }

    [SqlServerFact]
    public async Task ConcurrentRoleClaimUpdatesCreateOneAssignmentPerScope()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext reader = database.CreateContext();
        await reader.Database.MigrateAsync();
        await SeedApplicationData.EnsurePopulated(reader);
        ApplicationRole platform = await reader.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
        ApplicationRole organisationRole = await reader.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        Menu menu = new() { Name = "Concurrent claim updates" };
        Organisation organisation = new() { Name = "Concurrent claim organisation" };
        Permission permission = new() { ClaimValue = "concurrent-claim", Name = "Concurrent claim", RoleTypeId = organisationRole.RoleTypeId };
        reader.AddRange(organisation, permission,
            new MenuClaim { Menu = menu, RoleTypeId = platform.RoleTypeId, ClaimValue = permission.ClaimValue },
            new MenuClaim { Menu = menu, RoleTypeId = organisationRole.RoleTypeId, ClaimValue = permission.ClaimValue });
        await reader.SaveChangesAsync();

        await using WebApplication app = database.CreateApp(Environments.Production, services =>
        {
            IConfiguration config = new ConfigurationBuilder().Build();
            services.AddSharedServices(config).AddApplicationCaching(config);
        });

        foreach (ApplicationRole role in new[] { platform, organisationRole })
        {
            UpdateRoleClaimsRequest request = new()
            {
                RoleId = role.Id, RoleTypeId = role.RoleTypeId, OrganisationId = role.Id == organisationRole.Id ? organisation.Id : null,
                Menus = [new MenuClaimsRequest { MenuId = menu.Id, Claims = [permission.ClaimValue] }]
            };
            await using AsyncServiceScope first = app.Services.CreateAsyncScope();
            await using AsyncServiceScope second = app.Services.CreateAsyncScope();
            IRoleClaimService firstService = first.ServiceProvider.GetRequiredService<IRoleClaimService>();
            IRoleClaimService secondService = second.ServiceProvider.GetRequiredService<IRoleClaimService>();
            Result<bool>[] results = await Task.WhenAll(firstService.UpdateRoleClaims(request), secondService.UpdateRoleClaims(request));
            Assert.Contains(results, x => x.IsSuccess);
            Assert.All(results, x => Assert.True(x.IsSuccess || x.Status == ResultStatus.Conflict, x.Error));
            Assert.True((await secondService.UpdateRoleClaims(request)).Value);
        }

        Assert.Equal(1, await reader.RoleClaims.CountAsync(x => x.RoleId == platform.Id && x.MenuId == menu.Id));
        Assert.Equal(1, await reader.OrganisationRoleClaims.CountAsync(x => x.OrganisationId == organisation.Id
            && x.RoleId == organisationRole.Id && x.PermissionId == permission.Id));
    }

    [SqlServerFact]
    public async Task OrganisationAssignmentRetriesFailedCommitWithFreshMembershipState()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext reader = database.CreateContext();
        await reader.Database.MigrateAsync();
        await SeedApplicationData.EnsurePopulated(reader);
        long customerTypeId = await reader.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync();
        string ownerId = await reader.Roles.Where(x => x.Code == SeedingConstants.Roles.OwnerCode).Select(x => x.Id).SingleAsync();
        string memberId = await reader.Roles.Where(x => x.Code == SeedingConstants.Roles.MemberCode).Select(x => x.Id).SingleAsync();
        Organisation organisation = new() { Name = "Retrying assignment" };
        ApplicationUser first = new() { UserName = "retry-first", UserTypeId = customerTypeId };
        ApplicationUser second = new() { UserName = "retry-second", UserTypeId = customerTypeId };
        ApplicationUser newcomer = new() { UserName = "retry-newcomer", UserTypeId = customerTypeId };
        reader.AddRange(
            new OrganisationMembership { Organisation = organisation, User = first, RoleId = ownerId },
            new OrganisationMembership { Organisation = organisation, User = second, RoleId = ownerId },
            newcomer);
        await reader.SaveChangesAsync();

        RoleAssignmentCommitTimeout timeout = new();
        await using WebApplication app = database.CreateApp(Environments.Production, services =>
        {
            IConfiguration settings = new ConfigurationBuilder().Build();
            services.AddSharedServices(settings).AddApplicationCaching(settings);
            services.AddScoped<NexoraDbContext>(_ => database.CreateRetryingContext(timeout));
        });
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();

        Result<AddUsersToRoleResponse> result = await service.AddUsersToRole(new AddUsersToRoleRequest
        {
            OrganisationId = organisation.Id, RoleId = memberId, UserIds = [first.Id, newcomer.Id]
        });

        Assert.Equal(ResultStatus.Success, result.Status);
        Assert.Equal([first.Id, newcomer.Id], result.Value!.AddedUserIds);
        Assert.Equal(2, timeout.Attempts.Count);
        Assert.NotEqual(timeout.Attempts[0], timeout.Attempts[1]);
        Assert.Null(context.Database.CurrentTransaction);
        Assert.Equal(1, await reader.OrganisationMemberships.CountAsync(x => x.OrganisationId == organisation.Id && x.RoleId == ownerId && x.Active));
        Assert.Equal(2, await reader.OrganisationMemberships.CountAsync(x => x.OrganisationId == organisation.Id && x.RoleId == memberId && x.Active));
    }

    private sealed class RoleAssignmentCommitTimeout : DbTransactionInterceptor
    {
        public List<Guid> Attempts { get; } = [];

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            Attempts.Add(eventData.TransactionId);
            if (Attempts.Count == 1)
            {
                throw new TimeoutException("Test timeout before role assignment commit.");
            }

            return ValueTask.FromResult(result);
        }
    }


    [SqlServerTheory]
    [InlineData(false, false, "unchanged")]
    [InlineData(false, true, "unchanged")]
    [InlineData(true, false, "unchanged")]
    [InlineData(true, true, "unchanged")]
    [InlineData(false, false, "type first")]
    [InlineData(false, true, "type first")]
    [InlineData(true, false, "type first")]
    [InlineData(true, true, "type first")]
    [InlineData(false, false, "assignment first")]
    [InlineData(false, true, "assignment first")]
    [InlineData(true, false, "assignment first")]
    [InlineData(true, true, "assignment first")]
    public Task RoleAssignmentAndTypeChangeCannotCommitIncompatibleScope(bool organisationScope, bool bulk, string commitOrder) =>
        VerifyRoleAssignmentAndTypeChange(organisationScope, bulk, commitOrder, bulkUpdate: false);

    [SqlServerTheory]
    [InlineData(false, false, "type first")]
    [InlineData(false, true, "type first")]
    [InlineData(true, false, "type first")]
    [InlineData(true, true, "type first")]
    [InlineData(false, false, "assignment first")]
    [InlineData(false, true, "assignment first")]
    [InlineData(true, false, "assignment first")]
    [InlineData(true, true, "assignment first")]
    public Task RoleAssignmentAndBulkTypeChangeCannotCommitIncompatibleScope(bool organisationScope, bool bulk, string commitOrder) =>
        VerifyRoleAssignmentAndTypeChange(organisationScope, bulk, commitOrder, bulkUpdate: true);

    private async Task VerifyRoleAssignmentAndTypeChange(bool organisationScope, bool bulk, string commitOrder, bool bulkUpdate)
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext reader = database.CreateContext();
        await reader.Database.MigrateAsync();
        await SeedApplicationData.EnsurePopulated(reader);
        long platformId = await reader.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        long organisationTypeId = await reader.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.OrganisationCode).Select(x => x.Id).SingleAsync();
        long userTypeId = await reader.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync();
        long originalTypeId = organisationScope ? organisationTypeId : platformId;
        long otherTypeId = organisationScope ? platformId : organisationTypeId;

        ApplicationRole role = new() { Name = "Concurrency role", NormalizedName = "CONCURRENCY ROLE", Code = "CONCURRENCY_ROLE", RoleTypeId = originalTypeId };
        ApplicationUser first = new() { UserName = "scope-first", Email = "scope-first@example.invalid", UserTypeId = userTypeId, SecurityStamp = Guid.NewGuid().ToString() };
        List<ApplicationUser> users = [first];
        if (bulk)
        {
            users.Add(new ApplicationUser { UserName = "scope-second", Email = "scope-second@example.invalid", UserTypeId = userTypeId, SecurityStamp = Guid.NewGuid().ToString() });
        }

        Organisation? organisation = organisationScope ? new Organisation { Name = "Scope test" } : null;
        if (organisation is not null)
        {
            reader.Organisations.Add(organisation);
        }

        reader.Add(role);
        reader.Users.AddRange(users);
        await reader.SaveChangesAsync();

        RoleScopeSaveGate gate = new();
        RoleScopeTransactionObserver contender = new();
        await using WebApplication app = database.CreateApp(Environments.Production, services =>
        {
            IConfiguration settings = new ConfigurationBuilder().Build();
            services.AddSharedServices(settings).AddApplicationCaching(settings);
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(gate, contender));
        });
        await using AsyncServiceScope assignmentScope = app.Services.CreateAsyncScope();
        await using AsyncServiceScope updateScope = app.Services.CreateAsyncScope();
        IRoleClaimService assignments = assignmentScope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        IRoleClaimService roles = updateScope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        async Task<ResultStatus> Assign()
        {
            if (bulk)
            {
                return (await assignments.AddUsersToRole(new AddUsersToRoleRequest
                {
                    RoleId = role.Id, OrganisationId = organisation?.Id, UserIds = users.Select(user => user.Id).ToList()
                })).Status;
            }

            return (await assignments.AddUserToRole(new AddUserToRoleRequest
            {
                RoleId = role.Id, OrganisationId = organisation?.Id, UserId = first.Id
            })).Status;
        }

        Result<UpdateRolesResponse>? bulkResult = null;
        async Task<ResultStatus> Retype()
        {
            UpdateRoleRequest update = new() { RoleId = role.Id, Name = role.Name!, Code = role.Code, RoleTypeId = otherTypeId };
            if (bulkUpdate)
            {
                bulkResult = await roles.UpdateRoles(new UpdateRolesRequest { Roles = [update] });
                return bulkResult.Status;
            }

            return (await roles.UpdateRole(update)).Status;
        }

        ResultStatus assignmentResult;
        ResultStatus? updateResult = null;
        if (commitOrder == "unchanged")
        {
            assignmentResult = await Assign();
        }
        else
        {
            bool typeFirst = commitOrder == "type first";
            NexoraDbContext leaderContext = (typeFirst ? updateScope : assignmentScope).ServiceProvider.GetRequiredService<NexoraDbContext>();
            if (bulkUpdate)
            {
                // Hold the leader after its SQL writes, with its serializable locks still active.
                contender.CommitContext = leaderContext;
            }
            else
            {
                gate.Context = leaderContext;
            }

            Task leaderReady = bulkUpdate ? contender.Committing.Task : gate.Entered.Task;
            contender.Context = (typeFirst ? assignmentScope : updateScope).ServiceProvider.GetRequiredService<NexoraDbContext>();
            Task<ResultStatus> leader = typeFirst ? Retype() : Assign();
            Task<ResultStatus>? follower = null;
            try
            {
                Task firstSignal = await Task.WhenAny(leaderReady, leader).WaitAsync(TimeSpan.FromSeconds(45));
                Assert.Same(leaderReady, firstSignal);

                if (!bulkUpdate)
                {
                    await using NexoraDbContext probe = database.CreateContext();
                    await using IDbContextTransaction transaction = await probe.Database.BeginTransactionAsync();
                    string resource = $"Nexora:RoleWrite:{role.Id.ToLowerInvariant()}";
                    int available = await probe.Database.SqlQuery<int>($"""
                        SELECT APPLOCK_TEST(N'public', {resource}, N'Exclusive', N'Transaction') AS [Value]
                        """).SingleAsync();
                    Assert.Equal(0, available);
                }

                follower = typeFirst ? Assign() : Retype();
                Task secondSignal = await Task.WhenAny(contender.Started.Task, follower).WaitAsync(TimeSpan.FromSeconds(45));
                Assert.Same(contender.Started.Task, secondSignal);
            }
            finally
            {
                gate.Release.TrySetResult();
                contender.ReleaseCommit.TrySetResult();
                await Task.WhenAll(leader, follower ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(45));
            }

            Assert.Equal(ResultStatus.Success, await leader);
            assignmentResult = typeFirst ? await follower! : await leader;
            updateResult = typeFirst ? await leader : await follower!;
        }

        long storedTypeId = await reader.Roles.Where(x => x.Id == role.Id).Select(x => x.RoleTypeId).SingleAsync();
        int platformAssignments = await reader.UserRoles.CountAsync(x => x.RoleId == role.Id);
        int organisationMemberships = await reader.OrganisationMemberships.CountAsync(x => x.RoleId == role.Id);
        Assert.True((storedTypeId == platformId || platformAssignments == 0) &&
            (storedTypeId == organisationTypeId || organisationMemberships == 0),
            $"Commit order: {commitOrder}. Assignment: {assignmentResult}. Role update: {updateResult}. " +
            $"Stored role scope: {(storedTypeId == platformId ? "Platform" : "Organisation")}. " +
            $"Platform assignments: {platformAssignments}. Organisation memberships: {organisationMemberships}.");

        if (commitOrder == "type first")
        {
            Assert.NotEqual(ResultStatus.Success, assignmentResult);
            if (bulkUpdate)
            {
                Assert.Equal(role.Id, Assert.Single(bulkResult!.Value!.Updated).Id);
            }
            Assert.Equal(otherTypeId, storedTypeId);
            Assert.Equal(0, platformAssignments + organisationMemberships);
        }
        else
        {
            Assert.Equal(ResultStatus.Success, assignmentResult);
            Assert.Equal(originalTypeId, storedTypeId);
            Assert.Equal(organisationScope ? 0 : users.Count, platformAssignments);
            Assert.Equal(organisationScope ? users.Count : 0, organisationMemberships);
            if (bulkUpdate)
            {
                Assert.Equal(ResultStatus.Success, updateResult);
                Assert.Empty(bulkResult!.Value!.Updated);
                Assert.Equal("The role type cannot change while the role has users, organisation memberships or claims.",
                    Assert.Single(bulkResult.Value.Skipped).Reason);
            }
            else if (updateResult.HasValue)
            {
                Assert.NotEqual(ResultStatus.Success, updateResult.Value);
            }
        }
    }

    private sealed class RoleScopeSaveGate : SaveChangesInterceptor
    {
        public NexoraDbContext? Context { get; set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (ReferenceEquals(Context, eventData.Context) && Entered.TrySetResult())
            {
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);
            }

            return result;
        }
    }

    private sealed class RoleScopeTransactionObserver : DbTransactionInterceptor
    {
        public NexoraDbContext? Context { get; set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public NexoraDbContext? CommitContext { get; set; }
        public TaskCompletionSource Committing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseCommit { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (ReferenceEquals(CommitContext, eventData.Context) && Committing.TrySetResult())
            {
                await ReleaseCommit.Task.WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);
            }

            return result;
        }

        public override ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction result,
            CancellationToken cancellationToken = default)
        {
            if (ReferenceEquals(Context, eventData.Context))
            {
                Started.TrySetResult();
            }

            return ValueTask.FromResult(result);
        }
    }

    [SqlServerFact]
    public async Task ConcurrentOrganisationOwnerDemotionsLeaveOneOwner()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext reader = database.CreateContext();
        await reader.Database.MigrateAsync();
        await SeedApplicationData.EnsurePopulated(reader);
        long customerTypeId = await reader.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync();
        string ownerId = await reader.Roles.Where(x => x.Code == SeedingConstants.Roles.OwnerCode).Select(x => x.Id).SingleAsync();
        string memberId = await reader.Roles.Where(x => x.Code == SeedingConstants.Roles.MemberCode).Select(x => x.Id).SingleAsync();
        ApplicationUser first = new() { UserName = "owner-first", UserTypeId = customerTypeId };
        ApplicationUser second = new() { UserName = "owner-second", UserTypeId = customerTypeId };
        Organisation organisation = new() { Name = "Concurrent Owners" };
        reader.AddRange(
            new OrganisationMembership { Organisation = organisation, User = first, RoleId = ownerId },
            new OrganisationMembership { Organisation = organisation, User = second, RoleId = ownerId });
        await reader.SaveChangesAsync();

        await using WebApplication app = database.CreateApp(Environments.Production, services =>
        {
            IConfiguration settings = new ConfigurationBuilder().Build();
            services.AddSharedServices(settings).AddApplicationCaching(settings);
            services.AddScoped<NexoraDbContext>(_ => database.CreateRetryingContext());
        });
        await using AsyncServiceScope firstScope = app.Services.CreateAsyncScope();
        await using AsyncServiceScope secondScope = app.Services.CreateAsyncScope();
        IRoleClaimService firstService = firstScope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        IRoleClaimService secondService = secondScope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        Result<bool>[] results = await Task.WhenAll(
            firstService.AddUserToRole(new AddUserToRoleRequest { OrganisationId = organisation.Id, UserId = first.Id, RoleId = memberId }),
            secondService.AddUserToRole(new AddUserToRoleRequest { OrganisationId = organisation.Id, UserId = second.Id, RoleId = memberId }));

        Assert.Single(results, x => x.Status == ResultStatus.Success);
        Assert.Single(results, x => x.Status == ResultStatus.Conflict);
        Assert.Equal(1, await reader.OrganisationMemberships.CountAsync(x => x.OrganisationId == organisation.Id && x.RoleId == ownerId && x.Active));
    }


    [SqlServerFact]
    public async Task CreateRoleReturnsConflictWhenACompetingInsertWinsTheUniqueCode()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext reader = database.CreateContext();
        await reader.Database.MigrateAsync();
        await SeedApplicationData.EnsurePopulated(reader);
        long platformId = await reader.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        await using WebApplication app = database.CreateApp(Environments.Production, services =>
        {
            IConfiguration settings = new ConfigurationBuilder().Build();
            services.AddSharedServices(settings).AddApplicationCaching(settings);
            services.AddScoped<IRoleValidator<ApplicationRole>>(_ => new CompetingRoleValidator(database));
        });
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        Result<RoleResponse> result = await service.CreateRole(new CreateRoleRequest
        {
            Name = "Requested role", Code = "RACING_CODE", RoleTypeId = platformId
        });

        Assert.Equal(ResultStatus.Conflict, result.Status);
        Assert.Equal("Competing role", await reader.Roles.Where(x => x.Code == "RACING_CODE").Select(x => x.Name).SingleAsync());
    }

    [SqlServerFact]
    public async Task CreateRolesRollsBackTheBatchWhenACompetingInsertWinsTheUniqueCode()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext reader = database.CreateContext();
        await reader.Database.MigrateAsync();
        await SeedApplicationData.EnsurePopulated(reader);
        long platformId = await reader.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        await using WebApplication app = database.CreateApp(Environments.Production, services =>
        {
            IConfiguration settings = new ConfigurationBuilder().Build();
            services.AddSharedServices(settings).AddApplicationCaching(settings);
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(new CompetingRoleInsert(database)));
        });
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        Result<CreateRolesResponse> result = await service.CreateRoles(new CreateRolesRequest
        {
            Roles =
            [
                new CreateRoleRequest { Name = "Batch role", Code = "BATCH_ROLE", RoleTypeId = platformId },
                new CreateRoleRequest { Name = "Requested role", Code = "RACING_CODE", RoleTypeId = platformId }
            ]
        });

        Assert.Equal(ResultStatus.Conflict, result.Status);
        Assert.False(await reader.Roles.AnyAsync(x => x.Code == "BATCH_ROLE"));
        Assert.Equal("Competing role", await reader.Roles.Where(x => x.Code == "RACING_CODE").Select(x => x.Name).SingleAsync());
    }


    private sealed class CompetingRoleInsert : DbTransactionInterceptor
    {
        private readonly SeedDatabase _database;

        public CompetingRoleInsert(SeedDatabase database)
        {
            _database = database;
        }

        public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
        {
            await using NexoraDbContext competitor = _database.CreateContext();
            long roleTypeId = await competitor.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync(cancellationToken);
            competitor.Roles.Add(new ApplicationRole { Name = "Competing role", NormalizedName = "COMPETING ROLE", Code = "RACING_CODE", RoleTypeId = roleTypeId });
            await competitor.SaveChangesAsync(cancellationToken);
            return result;
        }
    }


    private sealed class CompetingRoleValidator : IRoleValidator<ApplicationRole>
    {
        private readonly SeedDatabase _database;

        public CompetingRoleValidator(SeedDatabase database)
        {
            _database = database;
        }

        public async Task<IdentityResult> ValidateAsync(RoleManager<ApplicationRole> manager, ApplicationRole role)
        {
            if (role.Code != "RACING_CODE")
            {
                return IdentityResult.Success;
            }

            await using NexoraDbContext competitor = _database.CreateContext();
            competitor.Roles.Add(new ApplicationRole
            {
                Name = "Competing role", NormalizedName = "COMPETING ROLE", Code = role.Code, RoleTypeId = role.RoleTypeId
            });
            await competitor.SaveChangesAsync();
            return IdentityResult.Success;
        }
    }

    [SqlServerFact]
    public async Task MigratedBlacklistEnforcesGlobalAndMenuScopedUniqueness()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await context.Database.MigrateAsync();
        await SeedApplicationData.EnsurePopulated(context);
        long userTypeId = await context.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.StaffCode)
            .Select(x => x.Id).SingleAsync();
        string menuId = await context.Menus.Select(x => x.Id).FirstAsync();

        ApplicationUser user = new() { UserName = "blacklist-test", UserTypeId = userTypeId };
        context.Users.Add(user);
        context.UserClaimBlacklist.AddRange(
            new UserClaimBlacklist { User = user, Claim = "REPORTS-READ" },
            new UserClaimBlacklist { User = user, Claim = "REPORTS-READ", MenuId = menuId });
        await context.SaveChangesAsync();

        foreach (string? scope in new string?[] { null, menuId })
        {
            await using NexoraDbContext duplicate = database.CreateContext();
            duplicate.UserClaimBlacklist.Add(new UserClaimBlacklist { UserId = user.Id, Claim = "reports-read", MenuId = scope });
            DbUpdateException failure = await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync());
            SqlException collision = Assert.IsType<SqlException>(failure.InnerException);
            Assert.Contains(collision.Number, new[] { 2601, 2627 });
        }

        Assert.Equal(2, await context.UserClaimBlacklist.CountAsync());
    }

    [SqlServerFact]
    public async Task DevelopmentProvisionsConfiguredAccountsOnceAndKeepsPermissionsOnTheRole()
    {
        await using SeedDatabase database = new();
        await using WebApplication development = database.CreateApp(Environments.Development);
        string adminPassword = $"Aa!9{Guid.NewGuid():N}";
        ConfigureAccounts(development, adminPassword, $"Bb!8{Guid.NewGuid():N}");

        Assert.True(await development.InitialiseAsync(provisionAdmin: false));
        await using NexoraDbContext reader = database.CreateContext();
        ApplicationUser admin = await reader.Users.AsNoTracking().Include(user => user.Staff)
            .Include(user => user.UserType).SingleAsync(user => user.UserName == "initial-admin");
        ApplicationUser customer = await reader.Users.AsNoTracking().Include(user => user.Customer)
            .Include(user => user.UserType).SingleAsync(user => user.UserName == "initial-customer");
        Assert.NotNull(admin.Staff);
        Assert.NotNull(customer.Customer);
        Assert.Equal(SeedingConstants.UserTypes.StaffCode, admin.UserType.Code);
        Assert.Equal(SeedingConstants.UserTypes.CustomerCode, customer.UserType.Code);
        Assert.NotNull(admin.PasswordHash);
        Assert.NotEqual(adminPassword, admin.PasswordHash);
        Assert.Equal(SeedingConstants.Roles.SuperAdminCode, await reader.UserRoles.Where(link => link.UserId == admin.Id)
            .Select(link => link.Role.Code).SingleAsync());
        Assert.Equal(SeedingConstants.Roles.CustomerCode, await reader.UserRoles.Where(link => link.UserId == customer.Id)
            .Select(link => link.Role.Code).SingleAsync());
        Assert.Empty(await reader.UserClaims.ToListAsync());
        string[] claims = await reader.RoleClaims.Where(claim => claim.Role!.Code == SeedingConstants.Roles.SuperAdminCode)
            .Select(claim => claim.ClaimValue!).ToArrayAsync();
        Assert.Equal(SeedingConstants.Administration.PermissionCodes.Order(), claims.Order());
        Assert.Equal(claims.Length, await reader.MenuClaims.CountAsync());
        Assert.Equal(SeedApplicationData.Operations.Count, await reader.SeedHistory.CountAsync());

        development.Configuration["Seed:AdminUser:Password"] = $"Cc!7{Guid.NewGuid():N}";
        await development.InitializeDevelopmentDatabaseAsync();
        Assert.Equal(2, await reader.Users.CountAsync());
        Assert.Equal(admin.PasswordHash, await reader.Users.Where(user => user.Id == admin.Id).Select(user => user.PasswordHash).SingleAsync());

        development.Configuration["Seed:AdminUser:UserName"] = customer.UserName;
        development.Configuration["Seed:AdminUser:Email"] = customer.Email;
        await using AsyncServiceScope scope = development.Services.CreateAsyncScope();
        await Assert.ThrowsAsync<AccountProvisioningValidationException>(() =>
            development.ProvisionAccountsAsync(scope.ServiceProvider, administratorOnly: true));
        Assert.Equal(SeedingConstants.Roles.CustomerCode, await reader.UserRoles.Where(link => link.UserId == customer.Id)
            .Select(link => link.Role.Code).SingleAsync());
    }

    [SqlServerFact]
    public async Task ProductionOnlyCreatesTheAdministratorAndRejectsAnotherAssignment()
    {
        await using SeedDatabase database = new();
        await using WebApplication production = database.CreateApp(Environments.Production,
            services => services.AddNexoraApi(new ConfigurationBuilder().AddInMemoryCollection(JwtTestConfiguration.Values()).Build()));
        ConfigureAccounts(production, $"Aa!9{Guid.NewGuid():N}", Guid.NewGuid().ToString("N")[..1]);
        Assert.True(await production.InitialiseAsync(provisionAdmin: false));

        await using NexoraDbContext context = database.CreateContext();
        Assert.False(await context.Database.CanConnectAsync());
        await context.Database.MigrateAsync();
        Assert.Equal(0, await production.ExecuteStartupAsync(StartupCommand.SeedReferenceData));
        Assert.Equal(SeedingConstants.Administration.PermissionCodes.Order(),
            (await context.Permissions.Select(x => x.ClaimValue).ToListAsync()).Order());
        Assert.Equal(SeedApplicationData.Operations.Count, await context.SeedHistory.CountAsync());
        await using AsyncServiceScope scope = production.Services.CreateAsyncScope();
        AccountProvisioningValidationException productionError = await Assert.ThrowsAsync<AccountProvisioningValidationException>(() =>
            production.ProvisionAccountsAsync(scope.ServiceProvider, administratorOnly: false));
        Assert.Contains(productionError.Errors, issue => issue.Code == "PasswordTooShort");
        Assert.False(await context.Users.AnyAsync());
        Assert.False(await context.Staff.AnyAsync());
        Assert.False(await context.UserRoles.AnyAsync());

        Assert.Equal(0, await production.ExecuteStartupAsync(StartupCommand.ProvisionInitialAdmin));
        Assert.Equal("initial-admin", (await context.Users.SingleAsync()).UserName);
        Assert.False(await context.Customers.AnyAsync());

        production.Configuration["Seed:AdminUser:UserName"] = "other-admin";
        production.Configuration["Seed:AdminUser:Email"] = "other-admin@example.invalid";
        Assert.Equal(1, await production.ExecuteStartupAsync(StartupCommand.ProvisionInitialAdmin));
        Assert.Equal(1, await context.Users.CountAsync());

        await using WebApplication development = database.CreateApp(Environments.Development);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            development.ExecuteStartupAsync(StartupCommand.ProvisionInitialAdmin));
        ConfigureAccounts(development, $"Aa!9{Guid.NewGuid():N}", "");
        development.Configuration["Seed:CustomerUser:UserName"] = "";
        development.Configuration["Seed:CustomerUser:Email"] = "";
        Assert.True(await development.InitialiseAsync(provisionAdmin: false));
        Assert.False(await context.Customers.AnyAsync());
    }

    [SqlServerFact]
    public async Task DevelopmentLogsInvalidOptionalCredentialsAndInitialisesWithoutAccounts()
    {
        await using SeedDatabase database = new();
        StartupLog log = new();
        await using WebApplication development = database.CreateApp(Environments.Development, services =>
        {
            services.Configure<IdentityOptions>(options => options.Password.RequiredLength = 8);
            services.AddSingleton<ILogger<Nexora.Api.Program>>(log);
        });
        await using AsyncServiceScope scope = development.Services.CreateAsyncScope();
        string validPassword = $"Aa!9{Guid.NewGuid():N}";
        ConfigureAccounts(development, validPassword, validPassword);
        (string Password, string[] Codes)[] samples =
        [
            ("Aa!aaaaa", ["PasswordRequiresDigit"]),
            ("aa!9aaaa", ["PasswordRequiresUpper"]),
            ("AA!9AAAA", ["PasswordRequiresLower"]),
            ("Aa99aaaa", ["PasswordRequiresNonAlphanumeric"]),
            ("Aa!9aaa", ["PasswordTooShort"]),
            ("a!", ["PasswordTooShort", "PasswordRequiresDigit", "PasswordRequiresUpper"])
        ];

        foreach ((string password, string[] codes) in samples)
        {
            development.Configuration["Seed:CustomerUser:Password"] = password;
            AccountProvisioningValidationException failure = await Assert.ThrowsAsync<AccountProvisioningValidationException>(
                () => development.ProvisionAccountsAsync(scope.ServiceProvider, administratorOnly: false));
            Assert.Equal(codes.Order(), failure.Errors.Select(issue => issue.Code).Order());
            Assert.All(failure.Errors, issue => Assert.Equal("Seed:CustomerUser:Password", issue.Field));
        }

        development.Configuration["Seed:AdminUser:Password"] = "";
        development.Configuration["Seed:AdminUser:UserName"] = "";
        development.Configuration["Seed:CustomerUser:Email"] = "invalid email";
        AccountProvisioningValidationException fields = await Assert.ThrowsAsync<AccountProvisioningValidationException>(
            () => development.ProvisionAccountsAsync(scope.ServiceProvider, administratorOnly: false));
        Assert.Contains(fields.Errors, issue => issue.Field == "Seed:AdminUser:UserName" && issue.Code == "InvalidUserName");
        Assert.Contains(fields.Errors, issue => issue.Field == "Seed:AdminUser:Password" && issue.Code == "RequiredPassword");
        Assert.Contains(fields.Errors, issue => issue.Field == "Seed:CustomerUser:Email" && issue.Code == "InvalidEmail");

        ConfigureAccounts(development, validPassword, validPassword);
        development.Configuration["Seed:CustomerUser:UserName"] = "invalid customer";
        AccountProvisioningValidationException username = await Assert.ThrowsAsync<AccountProvisioningValidationException>(
            () => development.ProvisionAccountsAsync(scope.ServiceProvider, administratorOnly: false));
        Assert.Contains(username.Errors, issue => issue.Code == "InvalidUserName");
        Assert.DoesNotContain(username.Errors, issue => issue.Description.Contains("invalid customer", StringComparison.Ordinal));

        development.Configuration["Seed:CustomerUser:UserName"] = "INITIAL-ADMIN";
        AccountProvisioningValidationException duplicate = await Assert.ThrowsAsync<AccountProvisioningValidationException>(
            () => development.ProvisionAccountsAsync(scope.ServiceProvider, administratorOnly: false));
        Assert.Contains(duplicate.Errors, issue => issue.Code == "DuplicateUserName");

        ConfigureAccounts(development, validPassword, "");
        development.Configuration["Seed:CustomerUser:Email"] = "";
        await using NexoraDbContext reader = database.CreateContext();
        Assert.False(await reader.Database.CanConnectAsync());
        Assert.True(await development.InitialiseAsync(provisionAdmin: false));
        Assert.Contains(log.Warnings, error => error.Field == "Seed:CustomerUser:Email" && error.Code == "InvalidEmail");
        Assert.Contains(log.Warnings, error => error.Field == "Seed:CustomerUser:Password" && error.Code == "RequiredPassword");

        Assert.Equal(SeedApplicationData.Operations.Count, await reader.SeedHistory.CountAsync());
        Assert.False(await reader.Users.AnyAsync());
        Assert.False(await reader.Staff.AnyAsync());
        Assert.False(await reader.Customers.AnyAsync());
        Assert.False(await reader.UserRoles.AnyAsync());
    }

    [SqlServerFact]
    public async Task CustomPasswordValidationRunsBeforeDatabaseCreation()
    {
        await using SeedDatabase database = new();
        await using WebApplication development = database.CreateApp(Environments.Development,
            services => services.AddScoped<IPasswordValidator<ApplicationUser>, RejectBootstrapPassword>());
        await using AsyncServiceScope scope = development.Services.CreateAsyncScope();
        ConfigureAccounts(development, $"Aa!9{Guid.NewGuid():N}", $"Bb!8{Guid.NewGuid():N}");

        AccountProvisioningValidationException failure = await Assert.ThrowsAsync<AccountProvisioningValidationException>(
            () => development.ProvisionAccountsAsync(scope.ServiceProvider, administratorOnly: false));
        Assert.Equal(2, failure.Errors.Count);
        Assert.All(failure.Errors, issue =>
        {
            Assert.EndsWith(":Password", issue.Field);
            Assert.Equal("UnrecognisedIdentityError", issue.Code);
        });
        await using NexoraDbContext reader = database.CreateContext();
        Assert.False(await reader.Database.CanConnectAsync());
    }

    private sealed class StartupLog : ILogger<Nexora.Api.Program>
    {
        internal List<(string Field, string Code)> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel) && state is IEnumerable<KeyValuePair<string, object?>> properties)
            {
                Assert.Null(exception);
                Dictionary<string, object?> fields = properties.ToDictionary(property => property.Key, property => property.Value);
                Warnings.Add(((string)fields["ConfigurationField"]!, (string)fields["ErrorCode"]!));
            }
        }
    }


    private sealed class RejectBootstrapPassword : IPasswordValidator<ApplicationUser>
    {
        public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string? password) =>
            Task.FromResult(IdentityResult.Failed(new IdentityError { Code = password!, Description = password! }));
    }


    [SqlServerFact]
    public async Task RoleAssignmentIdentityFailureIsSanitisedAndRollsBackTheCreatedUser()
    {
        await using SeedDatabase database = new();
        string marker = Guid.NewGuid().ToString("N");
        await using WebApplication development = database.CreateApp(Environments.Development,
            services => services.AddScoped<IUserValidator<ApplicationUser>>(_ => new RejectIdentityUpdate(marker)));
        await development.InitializeDevelopmentDatabaseAsync();
        await using AsyncServiceScope scope = development.Services.CreateAsyncScope();
        ConfigureAccounts(development, $"Aa!9{Guid.NewGuid():N}", $"Bb!8{Guid.NewGuid():N}");

        AccountProvisioningValidationException error = await Assert.ThrowsAsync<AccountProvisioningValidationException>(
            () => development.ProvisionAccountsAsync(scope.ServiceProvider, administratorOnly: false));
        Assert.Contains(error.Errors, issue => issue.Field == "Seed:AdminUser:Role" && issue.Code == "ConcurrencyFailure");
        Assert.Contains(error.Errors, issue => issue.Code == "UnrecognisedIdentityError");
        Assert.DoesNotContain(error.Errors, issue => issue.Code.Contains(marker) || issue.Description.Contains(marker));
        Assert.True(await development.InitialiseAsync(provisionAdmin: false));

        await using WebApplication unexpected = database.CreateApp(Environments.Development,
            services => services.AddScoped<IUserValidator<ApplicationUser>>(_ => new RejectIdentityUpdate(marker, throwOnUpdate: true)));
        ConfigureAccounts(unexpected, $"Aa!9{Guid.NewGuid():N}", $"Bb!8{Guid.NewGuid():N}");
        InvalidOperationException propagated = await Assert.ThrowsAsync<InvalidOperationException>(
            () => unexpected.InitialiseAsync(provisionAdmin: false));
        Assert.Equal("Injected unexpected Identity failure.", propagated.Message);

        await using NexoraDbContext reader = database.CreateContext();
        Assert.False(await reader.Users.AnyAsync());
        Assert.False(await reader.Staff.AnyAsync());
        Assert.False(await reader.UserRoles.AnyAsync());
        Assert.False(await reader.AuditTrails.AnyAsync(audit => audit.EntityType == nameof(ApplicationUser)));
    }

    private sealed class RejectIdentityUpdate : IUserValidator<ApplicationUser>
    {
        private readonly string _marker;
        private readonly bool _throwOnUpdate;
        private int _calls;

        internal RejectIdentityUpdate(string marker, bool throwOnUpdate = false)
        {
            _marker = marker;
            _throwOnUpdate = throwOnUpdate;
        }

        public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
        {
            if (user.PasswordHash is null || ++_calls == 1)
            {
                return Task.FromResult(IdentityResult.Success);
            }

            if (_throwOnUpdate)
            {
                throw new InvalidOperationException("Injected unexpected Identity failure.");
            }

            return Task.FromResult(IdentityResult.Failed(
                new IdentityError { Code = nameof(IdentityErrorDescriber.ConcurrencyFailure), Description = _marker },
                new IdentityError { Code = _marker, Description = _marker }));
        }
    }


    private static void ConfigureAccounts(WebApplication app, string adminPassword, string customerPassword)
    {
        app.Configuration["Seed:AdminUser:UserName"] = "initial-admin";
        app.Configuration["Seed:AdminUser:Email"] = "initial-admin@example.invalid";
        app.Configuration["Seed:AdminUser:Password"] = adminPassword;
        app.Configuration["Seed:AdminUser:Role"] = SeedingConstants.Roles.SuperAdminCode;
        app.Configuration["Seed:AdminUser:UserType"] = SeedingConstants.UserTypes.StaffCode;
        app.Configuration["Seed:CustomerUser:UserName"] = "initial-customer";
        app.Configuration["Seed:CustomerUser:Email"] = "initial-customer@example.invalid";
        app.Configuration["Seed:CustomerUser:Password"] = customerPassword;
        app.Configuration["Seed:CustomerUser:Role"] = SeedingConstants.Roles.CustomerCode;
        app.Configuration["Seed:CustomerUser:UserType"] = SeedingConstants.UserTypes.CustomerCode;
    }


    [SqlServerFact]
    public async Task DevelopmentInitializesNewLocalDatabaseAndSubsequentStartupSkipsCompletedOperations()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext reader = database.CreateContext();
        await using (WebApplication production = database.CreateApp(Environments.Production))
        {
            Assert.True(await production.InitialiseAsync(provisionAdmin: false));
        }

        Assert.False(await reader.Database.CanConnectAsync());

        await using WebApplication development = database.CreateApp(Environments.Development);
        await development.InitializeDevelopmentDatabaseAsync();

        Assert.Equal(SeedApplicationData.Operations.Count, await reader.SeedHistory.CountAsync());
        Assert.Equal(Seed.Foundation.Genders.Count, await reader.Genders.CountAsync());
        await reader.Genders.Where(gender => gender.Code == SeedingConstants.Genders.FemaleCode).ExecuteDeleteAsync();

        await development.InitializeDevelopmentDatabaseAsync();

        Assert.Equal(SeedApplicationData.Operations.Count, await reader.SeedHistory.CountAsync());
        Assert.False(await reader.Genders.AnyAsync(gender => gender.Code == SeedingConstants.Genders.FemaleCode));
    }

    [SqlServerFact]
    public async Task ProtectionMigrationBackfillsFoundationCodesWithoutChangingSeedHistory()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        string previous = context.Database.GetMigrations().Single(name => name.EndsWith("_UseGeneratedLookupIdentifiers", StringComparison.Ordinal));
        await context.Database.MigrateAsync(previous);
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [Genders] ([Code], [Name], [Active], [CreatedAt], [UpdatedAt])
            VALUES ('CUSTOM', 'Custom', 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
                ({SeedingConstants.Genders.MaleCode}, 'Male', 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
                ({SeedingConstants.Genders.FemaleCode}, 'Female', 1, SYSUTCDATETIME(), SYSUTCDATETIME());
            INSERT INTO [SeedHistory] ([Code], [Version], [CompletedAt])
            VALUES ({SeedingConstants.Operations.GenderV1.Code}, 1, SYSUTCDATETIME());
            """);

        await context.Database.MigrateAsync();

        Assert.Equal(Seed.Foundation.Genders.Count, await context.Genders.CountAsync(gender => gender.IsSystemDefined));
        Assert.False(await context.Genders.Where(gender => gender.Code == "CUSTOM").Select(gender => gender.IsSystemDefined).SingleAsync());
        Assert.Equal(Seed.Foundation.Roles.Count, await context.Roles.CountAsync(role => role.IsSystemDefined));
        AuditOutcome[] outcomes = await context.AuditOutcomes.ToArrayAsync();
        Assert.Equal(Seed.Foundation.AuditOutcomes.Count, outcomes.Length);
        Assert.All(outcomes, outcome =>
        {
            Assert.True(outcome.Active);
            Assert.True(outcome.IsSystemDefined);
            Assert.True(outcome.CreatedAt > DateTime.UnixEpoch);
            Assert.Equal(DateTimeKind.Utc, outcome.CreatedAt.Kind);
            Assert.Equal(outcome.CreatedAt, outcome.UpdatedAt);
            Assert.Null(outcome.CreatedBy);
            Assert.Null(outcome.UpdatedBy);
        });
        Assert.Equal(SeedingConstants.Operations.GenderV1.Code, (await context.SeedHistory.SingleAsync()).Code);

        Gender detached = await context.Genders.AsNoTracking().SingleAsync(gender => gender.Code == SeedingConstants.Genders.MaleCode);
        detached.IsSystemDefined = false;
        context.Remove(detached);
        await Assert.ThrowsAsync<Nexora.Models.Exceptions.ConflictException>(() => context.SaveChangesAsync());
    }


    [SqlServerFact]
    public async Task ConcurrentOperationsRecheckHistoryUnderTheTransactionLock()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext first = database.CreateContext();
        await first.Database.MigrateAsync();
        HistoryReadObserver observer = new();
        await using NexoraDbContext second = database.CreateContext(observer);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource cancellation = new(TimeSpan.FromSeconds(30));
        int executions = 0;
        SeedOperation operation = new(SeedingConstants.Operations.GenderV1, async (context, seed, token) =>
        {
            Interlocked.Increment(ref executions);
            entered.TrySetResult();
            await release.Task.WaitAsync(token);
            await SeedGenderData.SeedGenders(context, seed, token);
        });

        Task firstRun = SeedApplicationData.EnsurePopulated(first, Seed.Foundation, [operation], cancellation.Token);
        Task? secondRun = null;
        try
        {
            await entered.Task.WaitAsync(cancellation.Token);
            secondRun = SeedApplicationData.EnsurePopulated(second, Seed.Foundation, [operation], cancellation.Token);
            await observer.Read.Task.WaitAsync(cancellation.Token);
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(firstRun, secondRun ?? Task.CompletedTask);
        }

        Assert.Equal(1, executions);
        Assert.Equal(1, await first.SeedHistory.CountAsync());
        Assert.Equal(Seed.Foundation.Genders.Count, await first.Genders.CountAsync());
    }

    [SqlServerFact]
    public async Task GeneratedLookupKeysSupportRolesAuditsAndQrTypeConstraints()
    {
        await using SeedDatabase database = new();
        HistoryReadObserver observer = new();
        await using NexoraDbContext context = database.CreateContext(observer);
        await context.Database.MigrateAsync();
        await context.Roles.ExecuteDeleteAsync();
        await context.RoleTypes.ExecuteDeleteAsync();
        await context.QrCodeTypes.ExecuteDeleteAsync();
        await context.AuditOutcomes.ExecuteDeleteAsync();

        (string Code, int Version) rolesV1 = SeedingConstants.Operations.RoleV1;
        SeedOperation[] operations =
        [
            ..SeedApplicationData.Operations,
            new SeedOperation((rolesV1.Code, 2), SeedRoleData.SeedRoles, rolesV1)
        ];
        await SeedApplicationData.EnsurePopulated(context, Seed.Foundation, operations, CancellationToken.None);

        Assert.Equal(1, observer.RoleTypeReads);
        Assert.Equal(1, observer.RoleReads);
        Assert.Equal(Seed.Foundation.Roles.Count + 1, await context.Roles.CountAsync());
        long platformId = await context.RoleTypes.Where(type => type.Code == SeedingConstants.RoleTypes.PlatformCode)
            .Select(type => type.Id).SingleAsync();
        Assert.True(platformId > 2);
        Assert.Equal(platformId, await context.Roles.Where(role => role.Code == SeedingConstants.Roles.SupportCode)
            .Select(role => role.RoleTypeId).SingleAsync());
        int successId = await context.AuditOutcomes.Where(outcome => outcome.Code == SeedingConstants.AuditOutcomes.SuccessCode)
            .Select(outcome => outcome.Id).SingleAsync();
        Assert.True(successId > 3);
        Assert.Equal(new[] { successId }, await context.AuditTrails.Select(audit => audit.OutcomeId).Distinct().ToArrayAsync());

        QrCodeType dynamicType = await context.QrCodeTypes.SingleAsync(type => type.Code == SeedingConstants.QrCodeTypes.DynamicCode);
        Assert.True(dynamicType.Id > 2);
        Organisation organisation = new() { Name = "QR lookup test" };
        context.QrCodes.Add(new QrCode
        {
            Type = dynamicType, Organisation = organisation, Name = "Dynamic",
            WebsiteUrl = "https://example.test", PublicCode = "sql-probe"
        });
        await context.SaveChangesAsync();

        context.QrCodes.Add(new QrCode
        {
            QrCodeTypeId = dynamicType.Id, QrCodeTypeCode = SeedingConstants.QrCodeTypes.StaticCode,
            Organisation = organisation, Name = "Invalid type pair", WebsiteUrl = "https://example.test"
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        Assert.Equal(1, await context.QrCodes.CountAsync());
    }

    [SqlServerFact]
    public async Task SavedRoleTypeAndRoleRemainCachedAfterDetaching()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await context.Database.MigrateAsync();
        const string roleTypeCode = "ADDITIONAL_TYPE";
        Seed definitions = new()
        {
            RoleTypes = [(roleTypeCode, "Additional type")],
            Roles = [("ADDITIONAL_ROLE", "Additional role", "Additional role", roleTypeCode)]
        };

        (string Code, int Version) typeVersion = (SeedingConstants.Operations.RoleTypeV1.Code, 2);
        SeedOperation addType = new(typeVersion, async (batch, _, token) =>
        {
            await SeedRoleTypeData.SeedRoleTypes(batch, definitions, token);
            await batch.SaveChangesAsync(token);
            batch.Context.ChangeTracker.Clear();
            Assert.True((await batch.ReadRoleTypes(token))[roleTypeCode].Id > 0);
        }, SeedingConstants.Operations.RoleTypeV1);
        SeedOperation addRole = new((SeedingConstants.Operations.RoleV1.Code, 2), async (batch, _, token) =>
        {
            await SeedRoleData.SeedRoles(batch, definitions, token);
            await batch.SaveChangesAsync(token);
            batch.Context.ChangeTracker.Clear();
            await SeedRoleData.SeedRoles(batch, definitions, token);
            Assert.False(batch.Context.ChangeTracker.HasChanges());
        }, typeVersion, SeedingConstants.Operations.RoleV1);

        await SeedApplicationData.EnsurePopulated(context, Seed.Foundation, [..SeedApplicationData.Operations, addType, addRole], CancellationToken.None);

        RoleType parent = await context.RoleTypes.SingleAsync(type => type.Code == roleTypeCode);
        ApplicationRole role = await context.Roles.SingleAsync(role => role.Code == "ADDITIONAL_ROLE");
        Assert.Equal(parent.Id, role.RoleTypeId);
    }


    [SqlServerFact]
    public async Task MoreThanThirtyOperationsShareOneTransactionLockAndHistoryRecheck()
    {
        await using SeedDatabase database = new();
        await using (NexoraDbContext setup = database.CreateContext())
        {
            await setup.Database.MigrateAsync();
        }

        HistoryReadObserver observer = new();
        await using NexoraDbContext context = database.CreateContext(observer);
        SeedOperation[] operations = Enumerable.Range(1, 32).Select(number =>
        {
            string code = $"TEST_{number}";
            return new SeedOperation((code, 1), (db, _, token) =>
                SeedGenderData.SeedGenders(db, new Seed { Genders = [(code, code), ("TEST_SHARED", "Shared code")] }, token));
        }).ToArray();

        await SeedApplicationData.EnsurePopulated(context, Seed.Foundation, operations, CancellationToken.None);

        Assert.Equal(1, observer.LockedHistoryReads);
        Assert.Equal(2, observer.HistoryReads);
        Assert.Equal(1, observer.GenderReads);
        Assert.Equal(0, observer.RoleTypeReads);
        Assert.Single(observer.Transactions);
        Assert.Equal(32, await context.SeedHistory.CountAsync());
        Assert.Equal(33, await context.Genders.CountAsync());
    }

    [SqlServerFact]
    public async Task FailedCompletionRollsBackItsLookupWritesAndCanBeRetried()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await context.Database.MigrateAsync();
        SeedOperation genderV1 = new(SeedingConstants.Operations.GenderV1, SeedGenderData.SeedGenders);
        SeedOperation genderV2 = new((genderV1.Key.Code, 2), (db, _, token) =>
            SeedGenderData.SeedGenders(db, new Seed { Genders = [("TEST_ADDITIONAL", "Additional test value")] }, token), genderV1.Key);
        SeedOperation genderV3 = new((genderV1.Key.Code, 3), (db, _, token) =>
            SeedGenderData.SeedGenders(db, new Seed { Genders = [("TEST_LATER", "Later test value")] }, token), genderV2.Key);
        await SeedApplicationData.EnsurePopulated(context, Seed.Foundation, [genderV1], CancellationToken.None);
        await context.Database.ExecuteSqlRawAsync(
            "ALTER TABLE SeedHistory ADD CONSTRAINT CK_SeedHistory_TestFailure CHECK (Version <> 3)");

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            SeedApplicationData.EnsurePopulated(context, Seed.Foundation, [genderV1, genderV2, genderV3], CancellationToken.None));

        Assert.Equal(1, (await context.SeedHistory.SingleAsync()).Version);
        Assert.Equal(Seed.Foundation.Genders.Count, await context.Genders.CountAsync());
        await context.Database.ExecuteSqlRawAsync("ALTER TABLE SeedHistory DROP CONSTRAINT CK_SeedHistory_TestFailure");
        context.Genders.Add(new() { Code = "TEST_LATER", Name = "Existing value before retry" });
        await context.SaveChangesAsync();
        await SeedApplicationData.EnsurePopulated(context, Seed.Foundation, [genderV1, genderV2, genderV3], CancellationToken.None);

        Assert.Equal(3, await context.SeedHistory.CountAsync());
        Assert.True(await context.Genders.AnyAsync(gender => gender.Code == "TEST_ADDITIONAL"));
        Assert.Equal("Existing value before retry", await context.Genders.Where(gender => gender.Code == "TEST_LATER")
            .Select(gender => gender.Name).SingleAsync());
    }

    [SqlServerFact]
    public async Task FailedAuditSaveKeepsSnapshotsAndRollsBackEarlierWrites()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await context.Database.MigrateAsync();
        await context.Database.ExecuteSqlRawAsync(
            "ALTER TABLE AuditTrails WITH NOCHECK ADD CONSTRAINT CK_AuditTrails_TestFailure CHECK (1 = 0)");

        SeedOperation operation = new(("AUDIT_FAILURE_TEST", 1), async (batch, _, token) =>
        {
            Seed definitions = new() { Genders = [("AUDIT_TEST", "Audit test")] };
            await SeedGenderData.SeedGenders(batch, definitions, token);
            await batch.SaveChangesAsync(token);
            batch.Context.ChangeTracker.Clear();
            await SeedGenderData.SeedGenders(batch, definitions, token);
            Assert.False(batch.Context.ChangeTracker.HasChanges());

            await SeedRoleData.SeedRoles(batch, new Seed
            {
                Roles = [("AUDIT_TEST_ROLE", "Audit test role", "Audit test role", SeedingConstants.RoleTypes.OrganisationCode)]
            }, token);
            try
            {
                await batch.SaveChangesAsync(token);
            }
            catch (DbUpdateException)
            {
                IReadOnlyDictionary<string, (long RoleTypeId, string? NormalizedName, ApplicationRole? Tracked)> roles =
                    await batch.ReadRoles(token);
                Assert.Contains(SeedingConstants.Roles.MemberCode, roles.Keys);
                Assert.DoesNotContain("AUDIT_TEST_ROLE", roles.Keys);
                throw;
            }
        });

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            SeedApplicationData.EnsurePopulated(context, Seed.Foundation, [operation], CancellationToken.None));
        Assert.False(await context.Genders.AnyAsync(gender => gender.Code == "AUDIT_TEST"));
        Assert.Empty(await context.SeedHistory.ToListAsync());

        await context.Database.ExecuteSqlRawAsync("ALTER TABLE AuditTrails DROP CONSTRAINT CK_AuditTrails_TestFailure");
        await SeedApplicationData.EnsurePopulated(context, Seed.Foundation, [operation], CancellationToken.None);
        Assert.True(await context.Genders.AnyAsync(gender => gender.Code == "AUDIT_TEST"));
        Assert.True(await context.Roles.AnyAsync(role => role.Code == "AUDIT_TEST_ROLE"));
        Assert.Single(await context.SeedHistory.ToListAsync());
    }

    [SqlServerFact]
    public async Task UncertainCommitIsVerifiedFromHistoryWithoutReplayingTheBatch()
    {
        await using SeedDatabase database = new();
        await using (NexoraDbContext setup = database.CreateContext())
        {
            await setup.Database.MigrateAsync();
        }

        CommitAcknowledgementFailure failure = new();
        HistoryReadObserver observer = new() { FailInitialHistoryRead = true };
        await using NexoraDbContext context = database.CreateRetryingContext(failure, observer);
        int executions = 0;
        SeedOperation operation = new(("RETRY_TEST", 1), (batch, _, token) =>
        {
            executions++;
            return SeedGenderData.SeedGenders(batch, new Seed { Genders = [("RETRY_TEST", "Retry test")] }, token);
        });

        await SeedApplicationData.EnsurePopulated(context, Seed.Foundation, [operation], CancellationToken.None);

        Assert.Equal(1, failure.Commits);
        Assert.Equal(1, observer.InitialHistoryFailures);
        Assert.Equal(1, observer.LockedHistoryReads);
        Assert.Equal(3, observer.HistoryReads);
        Assert.Equal(1, executions);
        Assert.Equal(1, observer.GenderReads);
        Assert.Equal(1, await context.Genders.CountAsync(gender => gender.Code == "RETRY_TEST"));
        Assert.Single(await context.SeedHistory.ToListAsync());
    }

    [SqlServerFact]
    public async Task LockTimeoutDoesNotExecuteSeedOperations()
    {
        await using SeedDatabase database = new();
        await using NexoraDbContext owner = database.CreateContext();
        await owner.Database.MigrateAsync();
        await using IDbContextTransaction transaction = await owner.Database.BeginTransactionAsync();
        await owner.Database.ExecuteSqlInterpolatedAsync(
            $"EXEC sys.sp_getapplock @Resource = {SeedingConstants.Operations.LockResource}, @LockMode = N'Exclusive', @LockOwner = N'Transaction'");
        await using NexoraDbContext contender = database.CreateContext();
        await contender.Database.OpenConnectionAsync();
        await contender.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 0");

        SeedOperation operation = new(("LOCK_TEST", 1), (_, _, _) =>
            throw new InvalidOperationException("The locked seed operation must never execute."));
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SeedApplicationData.EnsurePopulated(contender, Seed.Foundation, [operation], CancellationToken.None));

        Assert.Contains("Result: -1.", error.Message);
        await transaction.RollbackAsync();
        Assert.Empty(await contender.SeedHistory.ToListAsync());
    }


    private sealed class CommitAcknowledgementFailure : DbTransactionInterceptor
    {
        internal int Commits { get; private set; }

        public override async Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (++Commits == 1)
            {
                await eventData.Context!.Database.GetDbConnection().CloseAsync();
                throw new TimeoutException("Test failure after SQL Server committed the transaction.");
            }
        }
    }


    private sealed class HistoryReadObserver : DbCommandInterceptor
    {
        public TaskCompletionSource Read { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool FailInitialHistoryRead { get; init; }
        public int InitialHistoryFailures { get; private set; }
        public int LockedHistoryReads { get; private set; }
        public int HistoryReads { get; private set; }
        public int GenderReads { get; private set; }
        public int RoleReads { get; private set; }
        public int RoleTypeReads { get; private set; }
        public HashSet<DbTransaction> Transactions { get; } = new(ReferenceEqualityComparer.Instance);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (FailInitialHistoryRead && InitialHistoryFailures == 0 && command.Transaction is null
                && command.CommandText.Contains("FROM [SeedHistory]", StringComparison.Ordinal))
            {
                InitialHistoryFailures++;
                throw new TimeoutException("Test failure before reading initial seed history.");
            }

            if (command.Transaction is DbTransaction transaction
                && command.CommandText.Contains("FROM [SeedHistory]", StringComparison.Ordinal))
            {
                await using DbCommand probe = transaction.Connection!.CreateCommand();
                probe.Transaction = transaction;
                probe.CommandText = "SELECT APPLOCK_MODE(N'public', @resource, N'Transaction');";
                DbParameter resource = probe.CreateParameter();
                resource.ParameterName = "@resource";
                resource.Value = SeedingConstants.Operations.LockResource;
                probe.Parameters.Add(resource);
                Assert.Equal("Exclusive", await probe.ExecuteScalarAsync(cancellationToken));
                LockedHistoryReads++;
            }

            return result;
        }


        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.Transaction is DbTransaction transaction)
            {
                Transactions.Add(transaction);
            }

            if (command.CommandText.StartsWith("SELECT", StringComparison.Ordinal))
            {
                if (command.CommandText.Contains("FROM [Genders]", StringComparison.Ordinal))
                {
                    GenderReads++;
                }

                if (command.CommandText.Contains("FROM [RoleTypes]", StringComparison.Ordinal))
                {
                    RoleTypeReads++;
                }

                if (command.CommandText.Contains("FROM [AspNetRoles]", StringComparison.Ordinal))
                {
                    RoleReads++;
                }

                if (command.CommandText.Contains("FROM [SeedHistory]", StringComparison.Ordinal))
                {
                    HistoryReads++;
                    if (command.Transaction is null)
                    {
                        Read.TrySetResult();
                    }
                }
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class SeedDatabase : IAsyncDisposable
    {
        private readonly string _connectionString;

        public SeedDatabase()
        {
            SqlConnectionStringBuilder builder = new(Environment.GetEnvironmentVariable(SqlServerFactAttribute.ConnectionSetting))
            {
                InitialCatalog = $"NexoraSeedTests_{Guid.NewGuid():N}",
                MultipleActiveResultSets = false
            };
            if (!builder.DataSource.StartsWith("(localdb)\\", StringComparison.OrdinalIgnoreCase)
                || !string.IsNullOrEmpty(builder.AttachDBFilename))
            {
                throw new InvalidOperationException("The SQL Server seed tests require a LocalDB connection without an attached file.");
            }

            _connectionString = builder.ConnectionString;
        }

        public NexoraDbContext CreateContext(params IInterceptor[] interceptors) =>
            new(new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(_connectionString).AddInterceptors(interceptors).Options);

        internal NexoraDbContext CreateRetryingContext(params IInterceptor[] interceptors) =>
            new(new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(_connectionString, sql => sql.EnableRetryOnFailure())
                .AddInterceptors(interceptors).Options);

        public WebApplication CreateApp(string environment, Action<IServiceCollection>? configure = null)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = environment,
                ContentRootPath = AppContext.BaseDirectory
            });
            builder.Configuration["ConnectionStrings:Nexora"] = _connectionString;
            builder.Services.AddNexoraData();
            configure?.Invoke(builder.Services);
            return builder.Build();
        }

        public async ValueTask DisposeAsync()
        {
            await using NexoraDbContext context = CreateContext();
            await context.Database.EnsureDeletedAsync();
        }
    }

    public sealed class SqlServerTheoryAttribute : TheoryAttribute
    {
        public SqlServerTheoryAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SqlServerFactAttribute.ConnectionSetting)))
            {
                Skip = $"{SqlServerFactAttribute.ConnectionSetting} is required for isolated SQL Server LocalDB tests.";
            }
        }
    }

    public sealed class SqlServerFactAttribute : FactAttribute
    {
        public const string ConnectionSetting = "NEXORA_SQLSERVER_TEST_CONNECTION";

        public SqlServerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionSetting)))
            {
                Skip = $"{ConnectionSetting} is required for isolated SQL Server LocalDB tests.";
            }
        }
    }
}