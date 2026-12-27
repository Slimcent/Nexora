using System.Data.Common;
using System.Reflection;
using AutoMapper;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexora.Caching.Extensions;
using Nexora.Caching.Interfaces;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.Data.Extensions;
using Nexora.Data.Interfaces;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Constants;
using Nexora.Models.Dtos.Requests;
using Nexora.Models.Dtos.Responses;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Enums;
using Nexora.Models.Pagination;
using Nexora.Models.Results;
using Nexora.Models.Validators.Request;
using Shared.Application.Caching.Keys;
using Shared.Application.Caching.Policies;
using Shared.Application.Extensions;
using Shared.Application.Interfaces;
using Shared.Application.Services;
using Xunit;
using SqlServerFact = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerFactAttribute;
using SqlServerTheory = Nexora.IntegrationTests.Data.SeedData.SqlServerSeedApplicationDataTests.SqlServerTheoryAttribute;

namespace Nexora.IntegrationTests.Shared.Application.Services;

public class RoleClaimServiceTests
{
    [SqlServerTheory]
    [InlineData(2601)]
    [InlineData(2627)]
    [InlineData(1205)]
    [InlineData(50000)]
    public async Task RoleConflictsRecognizeSecondarySqlErrorsThroughNestedAggregateBranches(int number)
    {
        SqlConnectionStringBuilder connection = new(Environment.GetEnvironmentVariable(SqlServerFact.ConnectionSetting))
        {
            InitialCatalog = "tempdb",
            MultipleActiveResultSets = false
        };
        Assert.StartsWith("(localdb)\\", connection.DataSource, StringComparison.OrdinalIgnoreCase);
        Assert.True(string.IsNullOrEmpty(connection.AttachDBFilename));
        await using SqlConnection sql = new(connection.ConnectionString);
        await sql.OpenAsync();
        await using SqlCommand command = sql.CreateCommand();
        string secondary = number switch
        {
            2601 => "CREATE TABLE #RoleIndex (Id int NOT NULL); CREATE UNIQUE INDEX IX_RoleIndex ON #RoleIndex(Id); INSERT INTO #RoleIndex VALUES (1), (1);",
            2627 => "CREATE TABLE #RoleKey (Id int NOT NULL PRIMARY KEY); INSERT INTO #RoleKey VALUES (1), (1);",
            _ => "RAISERROR (N'Unrelated secondary SQL error.', 16, 1);"
        };
        command.CommandText = "SET NOCOUNT ON; RAISERROR (N'Unrelated primary SQL error.', 16, 1); " + secondary;
        SqlException sqlError = number == 1205
            ? await CreateDeadlockWithLeadingSqlError(sql)
            : await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(50000, sqlError.Number);
        Assert.Contains(sqlError.Errors.Cast<SqlError>().Skip(1), error => error.Number == number);

        DbUpdateException failure = new("Database write failed.", new AggregateException(new InvalidOperationException("Unrelated branch."),
            new InvalidOperationException("Wrapped provider failure.", new AggregateException(new ArgumentException("Other branch."), sqlError))));
        Assert.True(failure.ContainsSqlServerError(number));
        Assert.False(failure.ContainsSqlServerError(547));

        MethodInfo classifier = Assert.IsAssignableFrom<MethodInfo>(typeof(RoleClaimService).GetMethod("IsRoleClaimWriteConflict", BindingFlags.Static | BindingFlags.NonPublic));
        Assert.Equal(number != 50000, Assert.IsType<bool>(classifier.Invoke(null, [failure])));
        Assert.True(Assert.IsType<bool>(classifier.Invoke(null, [new AggregateException(new InvalidOperationException(), new DbUpdateConcurrencyException())])));
        Assert.False(Assert.IsType<bool>(classifier.Invoke(null, [new AggregateException(new InvalidOperationException(), new TimeoutException())])));

        if (number != 1205)
        {
            using SqliteTestDatabase database = new();
            await using ServiceProvider provider = CreateProvider(database, services =>
                services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [new RejectRoleSave(failure)])));
            await using AsyncServiceScope scope = provider.CreateAsyncScope();
            IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
            CreateRoleRequest request = NewRole(database, "Nested SQL role", "NESTED_SQL_ROLE");

            if (number is 2601 or 2627)
            {
                Assert.Equal(ResultStatus.Conflict, (await service.CreateRole(request)).Status);
            }
            else
            {
                Assert.Same(failure, await Assert.ThrowsAsync<DbUpdateException>(() => service.CreateRole(request)));
            }

            await using NexoraDbContext reader = database.CreateContext();
            Assert.False(await reader.Roles.AnyAsync(x => x.Code == "NESTED_SQL_ROLE"));
        }
    }

    private static async Task<SqlException> CreateDeadlockWithLeadingSqlError(SqlConnection victim)
    {
        string table = $"[##RoleConflict_{Guid.NewGuid():N}]";
        await using SqlCommand first = victim.CreateCommand();
        first.CommandText = $"SET DEADLOCK_PRIORITY LOW; CREATE TABLE {table} (Id int NOT NULL PRIMARY KEY, Value int NOT NULL); INSERT INTO {table} VALUES (1, 0), (2, 0);";
        await first.ExecuteNonQueryAsync();

        await using SqlConnection survivor = new(victim.ConnectionString);
        await survivor.OpenAsync();
        await using SqlTransaction victimTransaction = (SqlTransaction)await victim.BeginTransactionAsync();
        await using SqlTransaction survivorTransaction = (SqlTransaction)await survivor.BeginTransactionAsync();
        first.Transaction = victimTransaction;
        first.CommandText = $"UPDATE {table} WITH (ROWLOCK) SET Value = 1 WHERE Id = 1;";
        await first.ExecuteNonQueryAsync();
        await using SqlCommand second = survivor.CreateCommand();
        second.Transaction = survivorTransaction;
        second.CommandText = $"UPDATE {table} WITH (ROWLOCK) SET Value = 1 WHERE Id = 2;";
        await second.ExecuteNonQueryAsync();

        first.CommandText = $"RAISERROR (N'Unrelated primary SQL error.', 16, 1); UPDATE {table} WITH (ROWLOCK) SET Value = 2 WHERE Id = 2;";
        second.CommandText = $"UPDATE {table} WITH (ROWLOCK) SET Value = 2 WHERE Id = 1;";
        Task<int> victimWrite = first.ExecuteNonQueryAsync();
        Task<int> survivorWrite = second.ExecuteNonQueryAsync();
        SqlException error = await Assert.ThrowsAsync<SqlException>(() => victimWrite);
        await survivorWrite;
        await survivorTransaction.RollbackAsync();
        return error;
    }

    private sealed class RejectRoleSave(DbUpdateException failure) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default) => ValueTask.FromException<InterceptionResult<int>>(failure);
    }


    [Fact]
    public async Task RegisteredValidatorsApplyRulesForTheRequestedOperation()
    {
        IConfiguration configuration = new ConfigurationBuilder().Build();
        using ServiceProvider provider = new ServiceCollection().AddSharedServices(configuration).BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        IValidator<CreateRoleRequest> creation = scope.ServiceProvider.GetRequiredService<IValidator<CreateRoleRequest>>();
        IValidator<RoleRequest> roles = scope.ServiceProvider.GetRequiredService<IValidator<RoleRequest>>();


        IValidator<AddUserToRoleRequest> assignment = scope.ServiceProvider.GetRequiredService<IValidator<AddUserToRoleRequest>>();
        ValidationResult invalidAssignment = await assignment.ValidateAsync(new AddUserToRoleRequest { UserId = "bad-id" });
        Assert.Contains(invalidAssignment.Errors, x => x.PropertyName == nameof(AddUserToRoleRequest.UserId));
        Assert.Contains(invalidAssignment.Errors, x => x.PropertyName == nameof(AddUserToRoleRequest.RoleId));

        CreateRoleRequest valid = NewRole(" Test role ", "test_role");
        valid.Description = null;
        Assert.True((await creation.ValidateAsync(valid)).IsValid);
        ValidationResult malformed = await creation.ValidateAsync(NewRole(new string('x', 257), "invalid-code"));
        Assert.Contains(malformed.Errors, error => error.PropertyName == nameof(CreateRoleRequest.Name));
        Assert.Contains(malformed.Errors, error => error.PropertyName == nameof(CreateRoleRequest.Code));
        CreateRoleRequest tooLong = NewRole("Report author", new string('A', SeedingConstants.MaxCodeLength + 1), 0);
        tooLong.Description = new string('x', 501);
        ValidationResult invalid = await creation.ValidateAsync(tooLong);
        Assert.Contains(invalid.Errors, x => x.PropertyName == nameof(CreateRoleRequest.Code));
        Assert.Contains(invalid.Errors, x => x.PropertyName == nameof(CreateRoleRequest.RoleTypeId));
        Assert.Contains(invalid.Errors, x => x.PropertyName == nameof(CreateRoleRequest.Description));

        Assert.True((await roles.ValidateAsync(new RoleRequest())).IsValid);
        ValidationResult invalidPaging = await roles.ValidateAsync(new RoleRequest { PageNumber = 0, PageSize = int.MaxValue });
        Assert.Contains(invalidPaging.Errors, error => error.PropertyName == nameof(RoleRequest.PageNumber));
        Assert.Contains(invalidPaging.Errors, error => error.PropertyName == nameof(RoleRequest.PageSize));
        IValidator<RoleIdRequest> roleIds = scope.ServiceProvider.GetRequiredService<IValidator<RoleIdRequest>>();
        Assert.False((await roleIds.ValidateAsync(new RoleIdRequest { RoleId = "bad-id" })).IsValid);
        Assert.False((await roles.ValidateAsync(new RoleRequest { OrderBy = "unknown" })).IsValid);
        Assert.False((await roles.ValidateAsync(new RoleRequest { PageNumber = int.MaxValue })).IsValid);

    }

    [Fact]
    public void RoleListCacheKeysNormaliseEquivalentInputsAndSeparateFilters()
    {
        RoleRequest baseline = new() { SearchTerm = " test ", RoleTypeId = 11 };
        string key = RoleCacheKeys.GetRoles(baseline);
        Assert.Equal(key, RoleCacheKeys.GetRoles(new RoleRequest { SearchTerm = "TEST", OrderBy = " name ", RoleTypeId = 11 }));

        string[] keys =
        [
            key,
            RoleCacheKeys.GetRoles(new RoleRequest { SearchTerm = "test", RoleTypeId = 11, Active = true }),
            RoleCacheKeys.GetRoles(new RoleRequest { SearchTerm = "test", RoleTypeId = 11, Active = false }),
            RoleCacheKeys.GetRoles(new RoleRequest { SearchTerm = "test", RoleTypeId = 12 }),
            RoleCacheKeys.GetRoles(new RoleRequest { SearchTerm = "test", RoleTypeId = 11, PageNumber = 2 }),
            RoleCacheKeys.GetRoles(new RoleRequest { SearchTerm = "test", RoleTypeId = 11, PageSize = 1 }),
            RoleCacheKeys.GetRoles(new RoleRequest { SearchTerm = "test", RoleTypeId = 11, OrderBy = "Code" }),
            RoleCacheKeys.GetRoles(new RoleRequest { SearchTerm = "test:list", RoleTypeId = 11 }),
            RoleCacheKeys.GetRole(Guid.NewGuid().ToString())
        ];
        Assert.Equal(keys.Length, keys.Distinct().Count());
    }

    [Fact]
    public async Task CreateRolePersistsAndMapsNormalisedRoleAndInvalidatesCache()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "before", CachePolicies.Roles);

        CreateRoleRequest request = NewRole(database, " Report author ", " report_author ", " platform ");
        request.Description = " Creates reports. ";
        Result<RoleResponse> result = await service.CreateRole(request);

        Assert.Equal(ResultStatus.Created, result.Status);
        RoleResponse response = Assert.IsType<RoleResponse>(result.Value);
        Assert.Equal("Report author", response.Name);
        Assert.Equal("REPORT_AUTHOR", response.Code);
        Assert.Equal("Creates reports.", response.Description);
        Assert.Equal(SeedingConstants.RoleTypes.PlatformCode, response.RoleTypeCode);
        Assert.True(response.Active);
        Assert.False(response.IsSystemDefined);
        await using NexoraDbContext reader = database.CreateContext();
        ApplicationRole stored = await reader.Roles.SingleAsync(x => x.Id == response.Id);
        Assert.Equal("REPORT AUTHOR", stored.NormalizedName);
        Assert.Equal("after", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
    }

    [Theory]
    [InlineData("REPORT AUTHOR", "different", "PLATFORM", ResultStatus.Conflict)]
    [InlineData("Different", "report_author", "PLATFORM", ResultStatus.Conflict)]
    [InlineData(" super-admin ", "new_code", "PLATFORM", ResultStatus.Forbidden)]
    [InlineData("Different", "super_admin", "PLATFORM", ResultStatus.Forbidden)]
    [InlineData(" customer ", "new_code", "PLATFORM", ResultStatus.Forbidden)]
    [InlineData("Different", "customer", "PLATFORM", ResultStatus.Forbidden)]
    [InlineData("Different", "new_code", "UNKNOWN", ResultStatus.ValidationError)]
    [InlineData("Different", "new_code", "INACTIVE", ResultStatus.ValidationError)]
    public async Task CreateRoleRejectsInvalidBusinessInputsWithoutInvalidatingCache(string name, string code, string type, ResultStatus expected)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        context.RoleTypes.Add(new RoleType { Code = "INACTIVE", Name = "Inactive test", Active = false });
        await context.SaveChangesAsync();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        Assert.Equal(ResultStatus.Created, (await service.CreateRole(NewRole(database, "Report author", "REPORT_AUTHOR"))).Status);
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "preserved", CachePolicies.Roles);
        int before = await context.Roles.CountAsync();

        Result<RoleResponse> result = await service.CreateRole(NewRole(database, name, code, type));

        Assert.Equal(expected, result.Status);
        Assert.Equal(before, await context.Roles.CountAsync());
        Assert.Equal("preserved", await cache.GetOrCreate(key, _ => ValueTask.FromResult("invalidated"), CachePolicies.Roles));
    }

    [Fact]
    public async Task CreateRoleReturnsIdentityErrorsWithoutInvalidatingCache()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<IRoleValidator<ApplicationRole>, RejectRoleCreation>());
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "preserved", CachePolicies.Roles);

        Result<RoleResponse> result = await service.CreateRole(NewRole(database, "Report author", "REPORT_AUTHOR"));

        Assert.Equal(ResultStatus.ValidationError, result.Status);
        Assert.Equal("The role name failed validation.", Assert.Single(result.Errors!["Role"]));
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        Assert.False(await context.Roles.AnyAsync(x => x.Code == "REPORT_AUTHOR"));
        Assert.Equal("preserved", await cache.GetOrCreate(key, _ => ValueTask.FromResult("invalidated"), CachePolicies.Roles));
    }

    [Fact]
    public void CreateRoleMappingPreservesServerManagedFields()
    {
        IConfiguration configuration = new ConfigurationBuilder().Build();
        using ServiceProvider provider = new ServiceCollection().AddLogging().AddSharedServices(configuration).BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        IMapper mapper = scope.ServiceProvider.GetRequiredService<IMapper>();
        mapper.ConfigurationProvider.AssertConfigurationIsValid();
        RoleType roleType = new() { Id = 42, Code = "PLATFORM" };
        DateTime created = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        ApplicationRole role = new()
        {
            Id = "protected", IsSystemDefined = true, RoleTypeId = roleType.Id, RoleType = roleType,
            Active = false, NormalizedName = "ORIGINAL", ConcurrencyStamp = "stamp",
            CreatedBy = "creator", UpdatedBy = "editor", CreatedAt = created, UpdatedAt = created
        };

        mapper.Map(NewRole("New name", "NEW_CODE"), role);

        Assert.Equal("New name", role.Name);
        Assert.Equal("NEW_CODE", role.Code);
        Assert.Equal("protected", role.Id);
        Assert.True(role.IsSystemDefined);
        Assert.False(role.Active);
        Assert.Equal(roleType.Id, role.RoleTypeId);
        Assert.Same(roleType, role.RoleType);
        Assert.Equal("ORIGINAL", role.NormalizedName);
        Assert.Equal("stamp", role.ConcurrencyStamp);
        Assert.Equal("creator", role.CreatedBy);
        Assert.Equal("editor", role.UpdatedBy);
        Assert.Equal(created, role.CreatedAt);
        Assert.Equal(created, role.UpdatedAt);
    }

    [Fact]
    public async Task CreateRolesValidatorRejectsEmptyAndInvalidEntriesAndAcceptsDuplicates()
    {
        IConfiguration configuration = new ConfigurationBuilder().Build();
        using ServiceProvider provider = new ServiceCollection().AddSharedServices(configuration).BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        IValidator<CreateRolesRequest> validator = scope.ServiceProvider.GetRequiredService<IValidator<CreateRolesRequest>>();

        Assert.False((await validator.ValidateAsync(new CreateRolesRequest())).IsValid);
        ValidationResult names = await validator.ValidateAsync(new CreateRolesRequest
        {
            Roles = [NewRole("Reports", "REPORTS"), NewRole(" reports ", "OTHER")]
        });
        Assert.True(names.IsValid);
        ValidationResult codes = await validator.ValidateAsync(new CreateRolesRequest
        {
            Roles = [NewRole("Reports", "REPORTS"), NewRole("Other", " reports ")]
        });
        Assert.True(codes.IsValid);
        ValidationResult invalid = await validator.ValidateAsync(new CreateRolesRequest { Roles = [NewRole("Reports", "invalid-code")] });
        Assert.Contains(invalid.Errors, x => x.PropertyName == "Roles[0].Code");
    }

    [Fact]
    public async Task CreateRolesSavesBothRoleTypesOnceAndInvalidatesCacheAfterCommit()
    {
        using SqliteTestDatabase database = new();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        CountRoleSaves saves = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(x => database.CreateContext(
                interceptors: [new CheckCacheBeforeCommit(x.GetRequiredService<ICacheService>(), key), saves])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        await cache.Set(key, "before", CachePolicies.Roles);
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        Result<CreateRolesResponse> result = await service.CreateRoles(new CreateRolesRequest
        {
            Roles = [NewRole(database, " Reports ", " reports ", " platform "), NewRole(database, "Audits", "AUDITS", SeedingConstants.RoleTypes.OrganisationCode)]
        });

        Assert.Equal(ResultStatus.Created, result.Status);
        Assert.Equal(2, result.Value!.CreatedCount);
        Assert.Equal(0, result.Value.SkippedCount);
        Assert.Equal(1, saves.Count);
        Assert.Collection(result.Value.Created,
            x => { Assert.Equal("Reports", x.Name); Assert.Equal("REPORTS", x.Code); Assert.Equal(SeedingConstants.RoleTypes.PlatformCode, x.RoleTypeCode); },
            x => { Assert.Equal("AUDITS", x.Code); Assert.Equal(SeedingConstants.RoleTypes.OrganisationCode, x.RoleTypeCode); });
        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(2, await reader.Roles.CountAsync(x => x.Code == "REPORTS" || x.Code == "AUDITS"));
        ApplicationRole reports = await reader.Roles.SingleAsync(x => x.Code == "REPORTS");
        Assert.Equal("REPORTS", reports.NormalizedName);
        Assert.True(Guid.TryParse(reports.Id, out _));
        Assert.False(string.IsNullOrEmpty(reports.ConcurrencyStamp));
        Assert.Equal("after", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
    }

    [Fact]
    public async Task CreateRolesKeepsFirstEligibleRoleAndReportsSkippedRoles()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        Assert.Equal(ResultStatus.Created, (await service.CreateRole(NewRole(database, "Existing role", "EXISTING"))).Status);

        Result<CreateRolesResponse> result = await service.CreateRoles(new CreateRolesRequest
        {
            Roles =
            [
                NewRole(database, "Customer", "REPORTS", "UNKNOWN"),
                NewRole(database, "Reports", "REPORTS"),
                NewRole(database, " reports ", "AUDITS", "UNKNOWN"),
                NewRole(database, "Other reports", " reports "),
                NewRole(database, "Audits", "AUDITS"),
                NewRole(database, " existing ROLE ", "UNUSED", "UNKNOWN"),
                NewRole(database, "Uses existing code", " existing "),
                NewRole(database, "Reserved code", "super_admin")
            ]
        });

        Assert.Equal(ResultStatus.Created, result.Status);
        CreateRolesResponse response = Assert.IsType<CreateRolesResponse>(result.Value);
        Assert.Equal(2, response.CreatedCount);
        Assert.Equal(["REPORTS", "AUDITS"], response.Created.Select(x => x.Code));
        Assert.Equal(6, response.SkippedCount);
        Assert.Equal(["Customer", "reports", "Other reports", "existing ROLE", "Uses existing code", "Reserved code"],
            response.Skipped.Select(x => x.Name));
        Assert.Contains("reserved", response.Skipped[0].Reason);
        Assert.Contains("repeated", response.Skipped[1].Reason);
        Assert.Contains("exists", response.Skipped[3].Reason);
    }

    [Fact]
    public async Task CreateRolesWithAllRolesSkippedDoesNotSaveOrInvalidateCache()
    {
        using SqliteTestDatabase database = new();
        CountRoleSaves saves = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [saves])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "preserved", CachePolicies.Roles);

        Result<CreateRolesResponse> result = await service.CreateRoles(new CreateRolesRequest
        {
            Roles = [NewRole(database, "Customer", "OTHER", "UNKNOWN"), NewRole(database, "Other", "customer", "UNKNOWN")]
        });

        Assert.Equal(ResultStatus.Success, result.Status);
        Assert.Equal(0, result.Value!.CreatedCount);
        Assert.Equal(2, result.Value.SkippedCount);
        Assert.Equal(0, saves.Count);
        Assert.Equal("preserved", await cache.GetOrCreate(key, _ => ValueTask.FromResult("invalidated"), CachePolicies.Roles));
    }

    [Theory]
    [InlineData("UNKNOWN")]
    [InlineData("INACTIVE")]
    public async Task CreateRolesRejectsUnsupportedRoleTypes(string type)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        context.RoleTypes.Add(new RoleType { Code = "INACTIVE", Name = "Inactive test", Active = false });
        await context.SaveChangesAsync();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        Result<CreateRolesResponse> result = await service.CreateRoles(new CreateRolesRequest
        {
            Roles = [NewRole(database, "Reports", "REPORTS"), NewRole(database, "Audits", "AUDITS", type)]
        });

        Assert.Equal(ResultStatus.ValidationError, result.Status);
        Assert.Equal(type == "UNKNOWN" ? $"Role type '{long.MaxValue}' does not exist." : "Role type 'Inactive test (INACTIVE)' is inactive.", result.Error);
        Assert.False(await context.Roles.AnyAsync(x => x.Code == "REPORTS" || x.Code == "AUDITS"));
    }

    private sealed class CountRoleSaves : SaveChangesInterceptor
    {
        private readonly EntityState _expectedState;

        public CountRoleSaves(EntityState expectedState = EntityState.Added)
        {
            _expectedState = expectedState;
        }

        internal int Count { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<ApplicationRole>().Any(x => x.State == _expectedState))
            {
                Count++;
            }

            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task CreateRolesRollsBackWhenCommitFails()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [new RejectPermissionCommit()])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "preserved", CachePolicies.Roles);
        CreateRolesRequest request = new() { Roles = [NewRole(database, "Reports", "REPORTS"), NewRole(database, "Audits", "AUDITS")] };

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateRoles(request));

        await using NexoraDbContext reader = database.CreateContext();
        Assert.False(await reader.Roles.AnyAsync(x => x.Code == "REPORTS" || x.Code == "AUDITS"));
        Assert.Equal("preserved", await cache.GetOrCreate(key, _ => ValueTask.FromResult("invalidated"), CachePolicies.Roles));
    }

    private sealed class CheckCacheBeforeCommit : DbTransactionInterceptor
    {
        private readonly ICacheService _cache;
        private readonly string _key;

        private readonly Func<bool>? _observe;

        public CheckCacheBeforeCommit(ICacheService cache, string key, Func<bool>? observe = null)
        {
            _cache = cache;
            _key = key;
            _observe = observe;
        }

        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (_observe is null || _observe())
            {
                Assert.Equal("before", await _cache.GetOrCreate(_key, _ => ValueTask.FromResult("invalidated"), CachePolicies.Roles));
            }

            return result;
        }
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RoleUpdatesPersistTheSameNormalizedFieldsAndIdentityMetadata(bool bulk)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        RoleResponse original = (await service.CreateRole(NewRole(database, "Reports", "REPORTS"))).Value!;
        await using NexoraDbContext reader = database.CreateContext();
        string? stamp = await reader.Roles.Where(x => x.Id == original.Id).Select(x => x.ConcurrencyStamp).SingleAsync();
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "before", CachePolicies.Roles);

        UpdateRoleRequest request = EditRole(database, original.Id, " Report editor ", " report_editor ", " organisation ");
        request.Description = " Edited details ";
        RoleResponse updated;
        if (bulk)
        {
            Result<UpdateRolesResponse> result = await service.UpdateRoles(new UpdateRolesRequest { Roles = [request] });
            Assert.Equal(ResultStatus.Success, result.Status);
            updated = Assert.Single(result.Value!.Updated);
        }
        else
        {
            Result<RoleResponse> result = await service.UpdateRole(request);
            Assert.Equal(ResultStatus.Success, result.Status);
            updated = result.Value!;
        }

        Assert.Equal(original.Id, updated.Id);
        Assert.Equal(SeedingConstants.RoleTypes.OrganisationCode, updated.RoleTypeCode);
        ApplicationRole stored = await reader.Roles.AsNoTracking().SingleAsync(x => x.Id == original.Id);
        Assert.Equal("Report editor", stored.Name);
        Assert.Equal("REPORT EDITOR", stored.NormalizedName);
        Assert.Equal("REPORT_EDITOR", stored.Code);
        Assert.Equal("Edited details", stored.Description);
        Assert.Equal(await reader.RoleTypes.Where(x => x.Code == updated.RoleTypeCode).Select(x => x.Id).SingleAsync(), stored.RoleTypeId);
        Assert.NotEqual(stamp, stored.ConcurrencyStamp);
        Assert.Equal("after", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
    }

    [Theory]
    [InlineData("missing", ResultStatus.NotFound)]
    [InlineData("name", ResultStatus.Conflict)]
    [InlineData("code", ResultStatus.Conflict)]
    [InlineData("reserved", ResultStatus.Forbidden)]
    [InlineData("system", ResultStatus.Forbidden)]
    [InlineData("unknown", ResultStatus.ValidationError)]
    [InlineData("inactive", ResultStatus.ValidationError)]
    public async Task UpdateRoleRejectsInvalidUpdates(string scenario, ResultStatus expected)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        context.RoleTypes.Add(new RoleType { Code = "INACTIVE", Name = "Inactive test", Active = false });
        await context.SaveChangesAsync();
        RoleResponse original = (await service.CreateRole(NewRole(database, "Reports", "REPORTS"))).Value!;
        await service.CreateRole(NewRole(database, "Audits", "AUDITS"));
        string protectedId = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.SuperAdminCode).Select(x => x.Id).SingleAsync();
        UpdateRoleRequest request = scenario switch
        {
            "missing" => EditRole(database, Guid.NewGuid().ToString()),
            "name" => EditRole(database, original.Id, " audits "),
            "code" => EditRole(database, original.Id, code: " audits "),
            "reserved" => EditRole(database, original.Id, "Customer"),
            "system" => EditRole(database, protectedId),
            _ => EditRole(database, original.Id, type: scenario)
        };

        Assert.Equal(expected, (await service.UpdateRole(request)).Status);
        Assert.Equal("Reports", await context.Roles.Where(x => x.Id == original.Id).Select(x => x.Name).SingleAsync());
    }

    [Theory]
    [InlineData("user")]
    [InlineData("membership")]
    [InlineData("claim")]
    public async Task RoleTypeChangesAreBlockedByExistingDependencies(string dependency)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        RoleResponse role = (await service.CreateRole(NewRole(database, "Reports", "REPORTS"))).Value!;
        if (dependency == "claim")
        {
            context.RoleClaims.Add(new ApplicationRoleClaim { RoleId = role.Id, ClaimType = "test", ClaimValue = "reports", Active = true });
        }
        else
        {
            UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            ApplicationUser user = await CreateUserAsync(context, users, "role-dependency", SeedingConstants.UserTypes.StaffCode);
            if (dependency == "user")
            {
                context.UserRoles.Add(new ApplicationUserRole { RoleId = role.Id, UserId = user.Id });
            }
            else
            {
                context.UserRoles.Add(new ApplicationUserRole { RoleId = role.Id, UserId = user.Id, OrganisationMembership = new OrganisationMembership { UserId = user.Id, Organisation = new Organisation { Name = "Test" } } });
            }
        }

        await context.SaveChangesAsync();
        UpdateRoleRequest request = EditRole(database, role.Id, type: SeedingConstants.RoleTypes.OrganisationCode);

        Assert.Equal(ResultStatus.Conflict, (await service.UpdateRole(request)).Status);
        Result<UpdateRolesResponse> batch = await service.UpdateRoles(new UpdateRolesRequest { Roles = [request] });
        Assert.Equal(ResultStatus.Success, batch.Status);
        Assert.Equal(0, batch.Value!.UpdatedCount);
        Assert.Contains("cannot change", Assert.Single(batch.Value.Skipped).Reason);
        Assert.Equal(ResultStatus.Conflict, (await service.DeleteRole(new RoleIdRequest { RoleId = role.Id })).Status);
        Result<DeleteRolesResponse> deletion = await service.DeleteRoles(new DeleteRolesRequest { RoleIds = [role.Id] });
        Assert.Equal(ResultStatus.Success, deletion.Status);
        Assert.Equal(0, deletion.Value!.DeletedCount);
        Assert.Contains("cannot be deleted", Assert.Single(deletion.Value.Skipped).Reason);
    }

    [Fact]
    public async Task UpdateRolesSavesOnceAndReportsSuccessfulAndSkippedUpdates()
    {
        using SqliteTestDatabase database = new();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        CountRoleSaves saves = new(EntityState.Modified);
        bool observeCommit = false;
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(x => database.CreateContext(interceptors: [saves, new CheckCacheBeforeCommit(x.GetRequiredService<ICacheService>(), key, () => observeCommit)])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        RoleResponse reports = (await service.CreateRole(NewRole(database, "Reports", "REPORTS"))).Value!;
        RoleResponse audits = (await service.CreateRole(NewRole(database, "Audits", "AUDITS"))).Value!;
        RoleResponse other = (await service.CreateRole(NewRole(database, "Other", "OTHER"))).Value!;
        string protectedId = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.SuperAdminCode).Select(x => x.Id).SingleAsync();
        context.RoleTypes.Add(new RoleType { Code = "INACTIVE", Name = "Inactive test", Active = false });
        await context.SaveChangesAsync();
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        await cache.Set(key, "before", CachePolicies.Roles);

        observeCommit = true;
        Result<UpdateRolesResponse> result = await service.UpdateRoles(new UpdateRolesRequest
        {
            Roles =
            [
                EditRole(database, reports.Id, " Re\u0301port editor ", " report_editor ", " platform "),
                EditRole(database, reports.Id, "Repeated"), EditRole(database, Guid.NewGuid().ToString(), "Missing"),
                EditRole(database, protectedId, "Protected"), EditRole(database, other.Id, "Customer"),
                EditRole(database, audits.Id, " Audit editor ", " audit_editor ", " organisation ")
            ]
        });

        Assert.Equal(ResultStatus.Success, result.Status);
        Assert.Equal(2, result.Value!.UpdatedCount);
        Assert.Equal([reports.Id, audits.Id], result.Value.Updated.Select(x => x.Id));
        Assert.Equal(4, result.Value.SkippedCount);
        Assert.Equal(1, saves.Count);
        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal("R\u00c9PORT EDITOR", await reader.Roles.Where(x => x.Id == reports.Id).Select(x => x.NormalizedName).SingleAsync());
        List<ApplicationRole> storedRoles = await reader.Roles.Where(x => x.Id == reports.Id || x.Id == audits.Id).Include(x => x.RoleType).ToListAsync();
        foreach (RoleResponse updatedRole in result.Value.Updated)
        {
            ApplicationRole storedRole = Assert.Single(storedRoles, x => x.Id == updatedRole.Id);
            Assert.Equal(storedRole.Name, updatedRole.Name);
            Assert.Equal(storedRole.Code, updatedRole.Code);
            Assert.Equal(storedRole.Description, updatedRole.Description);
            Assert.Equal(storedRole.RoleTypeId, updatedRole.RoleTypeId);
            Assert.Equal(storedRole.RoleType.Code, updatedRole.RoleTypeCode);
        }

        Assert.Equal("OTHER", await reader.Roles.Where(x => x.Id == other.Id).Select(x => x.Code).SingleAsync());
        Assert.Equal("after", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));

        await cache.Set(key, "preserved", CachePolicies.Roles);
        Result<UpdateRolesResponse> skipped = await service.UpdateRoles(new UpdateRolesRequest
        {
            Roles =
            [
                EditRole(database, other.Id, " r\u00e9port editor "), EditRole(database, other.Id, "Repeated"),
                EditRole(database, reports.Id, code: " audit_editor "),
                EditRole(database, audits.Id, type: "INACTIVE"),
                EditRole(database, Guid.NewGuid().ToString(), "Missing")
            ]
        });
        Assert.Equal(ResultStatus.Success, skipped.Status);
        Assert.Equal(0, skipped.Value!.UpdatedCount);
        Assert.Equal(5, skipped.Value.SkippedCount);
        Assert.Contains("same name or code", skipped.Value.Skipped[0].Reason);
        Assert.Contains(skipped.Value.Skipped, x => x.Reason.Contains("Inactive test (INACTIVE)"));
        Assert.Equal(1, saves.Count);
        Assert.Equal("preserved", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task UpdateFailuresPreserveRolesAndCache(bool bulk, bool concurrency)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
        {
            if (bulk && !concurrency)
            {
                services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [new RejectPermissionCommit()]));
            }
            else if (!concurrency)
            {
                services.AddScoped<IRoleValidator<ApplicationRole>, RejectRoleCreation>();
            }
        });
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        await using NexoraDbContext reader = database.CreateContext();
        long type = await reader.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        ApplicationRole role = new() { Name = "Reports", NormalizedName = "REPORTS", Code = "REPORTS", RoleTypeId = type };
        reader.Roles.Add(role);
        await reader.SaveChangesAsync();
        if (concurrency)
        {
            NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
            ApplicationRole tracked = await context.Roles.SingleAsync(x => x.Id == role.Id);
            string? originalStamp = tracked.ConcurrencyStamp;
            role.ConcurrencyStamp = Guid.NewGuid().ToString();
            role.Description = "Concurrent update";
            await reader.SaveChangesAsync();

            Assert.Equal(originalStamp, context.Entry(tracked).Property(x => x.ConcurrencyStamp).OriginalValue);
        }
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "preserved", CachePolicies.Roles);

        UpdateRoleRequest request = EditRole(database, role.Id);
        if (bulk && !concurrency)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateRoles(new UpdateRolesRequest { Roles = [request] }));
        }
        else
        {
            ResultStatus status = bulk
                ? (await service.UpdateRoles(new UpdateRolesRequest { Roles = [request] })).Status
                : (await service.UpdateRole(request)).Status;
            Assert.Equal(concurrency ? ResultStatus.Conflict : ResultStatus.ValidationError, status);
        }

        ApplicationRole stored = await reader.Roles.AsNoTracking().SingleAsync(x => x.Id == role.Id);
        Assert.Equal("Reports", stored.Name);
        Assert.Equal(role.ConcurrencyStamp, stored.ConcurrencyStamp);
        Assert.Equal(role.Description, stored.Description);
        Assert.Equal("preserved", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
    }

    [Fact]
    public async Task DeleteRoleRemovesCustomRoleAndInvalidatesCache()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        RoleResponse role = (await service.CreateRole(NewRole(database, "Reports", "REPORTS"))).Value!;
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "before", CachePolicies.Roles);

        Result<bool> result = await service.DeleteRole(new RoleIdRequest { RoleId = role.Id });

        Assert.Equal(ResultStatus.Success, result.Status);
        Assert.True(result.Value);
        await using NexoraDbContext reader = database.CreateContext();
        Assert.False(await reader.Roles.AnyAsync(x => x.Id == role.Id));
        Assert.Equal("after", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
        Assert.Equal(ResultStatus.NotFound, (await service.DeleteRole(new RoleIdRequest { RoleId = role.Id })).Status);
    }

    [Fact]
    public async Task DeleteRolesSavesOnceAndReportsMissingRepeatedAndProtectedRoles()
    {
        using SqliteTestDatabase database = new();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        CountRoleSaves saves = new(EntityState.Deleted);
        bool observeCommit = false;
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(x => database.CreateContext(interceptors: [saves, new CheckCacheBeforeCommit(x.GetRequiredService<ICacheService>(), key, () => observeCommit)])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        RoleResponse reports = (await service.CreateRole(NewRole(database, "Reports", "REPORTS"))).Value!;
        RoleResponse audits = (await service.CreateRole(NewRole(database, "Audits", "AUDITS"))).Value!;
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        long roleTypeId = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        ApplicationRole systemRole = new() { Name = "System test", NormalizedName = "SYSTEM TEST", Code = "SYSTEM_TEST", RoleTypeId = roleTypeId, IsSystemDefined = true };
        ApplicationRole reservedRole = new() { Name = "Customer", Code = "RESERVED_TEST", RoleTypeId = roleTypeId };
        context.Roles.AddRange(systemRole, reservedRole);
        await context.SaveChangesAsync();
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        await cache.Set(key, "before", CachePolicies.Roles);
        string missingId = Guid.NewGuid().ToString();
        Assert.Equal(ResultStatus.Forbidden, (await service.DeleteRole(new RoleIdRequest { RoleId = reservedRole.Id })).Status);
        Assert.Equal(ResultStatus.Forbidden, (await service.DeleteRole(new RoleIdRequest { RoleId = systemRole.Id })).Status);

        observeCommit = true;
        Result<DeleteRolesResponse> result = await service.DeleteRoles(new DeleteRolesRequest
        {
            RoleIds = [reports.Id, reports.Id.ToUpperInvariant(), reservedRole.Id, systemRole.Id, missingId, audits.Id]
        });

        Assert.Equal(ResultStatus.Success, result.Status);
        Assert.Equal([reports.Id, audits.Id], result.Value!.DeletedRoleIds);
        Assert.Equal(2, result.Value.DeletedCount);
        Assert.Equal(4, result.Value.SkippedCount);
        Assert.Equal([reports.Id.ToUpperInvariant(), reservedRole.Id, systemRole.Id, missingId], result.Value.Skipped.Select(x => x.RoleId));
        Assert.Contains("repeated", result.Value.Skipped[0].Reason);
        Assert.Contains("protected", result.Value.Skipped[1].Reason);
        Assert.Contains("does not exist", result.Value.Skipped[3].Reason);
        Assert.Equal(1, saves.Count);
        await using NexoraDbContext reader = database.CreateContext();
        Assert.False(await reader.Roles.AnyAsync(x => x.Id == reports.Id || x.Id == audits.Id));
        Assert.Equal(2, await reader.Roles.CountAsync(x => x.Id == reservedRole.Id || x.Id == systemRole.Id));
        Assert.Equal("after", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));

        await cache.Set(key, "preserved", CachePolicies.Roles);
        Result<DeleteRolesResponse> skipped = await service.DeleteRoles(new DeleteRolesRequest { RoleIds = [reservedRole.Id, missingId] });
        Assert.Equal(ResultStatus.Success, skipped.Status);
        Assert.Equal(0, skipped.Value!.DeletedCount);
        Assert.Equal(2, skipped.Value.SkippedCount);
        Assert.Equal(1, saves.Count);
        Assert.Equal("preserved", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DeletionConflictsPreserveRolesAndCache(bool bulk, bool concurrency)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        RoleResponse first = (await service.CreateRole(NewRole(database, "Reports", "REPORTS"))).Value!;
        RoleResponse second = (await service.CreateRole(NewRole(database, "Audits", "AUDITS"))).Value!;
        await using NexoraDbContext reader = database.CreateContext();
        if (concurrency)
        {
            ApplicationRole changed = await reader.Roles.SingleAsync(x => x.Id == second.Id);
            changed.ConcurrencyStamp = Guid.NewGuid().ToString();
            await reader.SaveChangesAsync();
        }
        else
        {
            await reader.Database.ExecuteSqlRawAsync("CREATE TABLE TestRoleReferences (RoleId TEXT NOT NULL REFERENCES AspNetRoles (Id));");
            await reader.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO TestRoleReferences (RoleId) VALUES ({second.Id});");
        }

        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "preserved", CachePolicies.Roles);

        ResultStatus status = bulk
            ? (await service.DeleteRoles(new DeleteRolesRequest { RoleIds = [first.Id, second.Id] })).Status
            : (await service.DeleteRole(new RoleIdRequest { RoleId = second.Id })).Status;

        Assert.Equal(ResultStatus.Conflict, status);
        Assert.Equal(2, await reader.Roles.CountAsync(x => x.Id == first.Id || x.Id == second.Id));
        Assert.Equal("preserved", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TogglingTwiceRestoresStatusAndBulkDuplicatesOnlyToggleOnce(bool bulk)
    {
        using SqliteTestDatabase database = new();
        CountRoleSaves saves = new(EntityState.Modified);
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [saves])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        RoleResponse role = (await service.CreateRole(NewRole(database, "Reports", "REPORTS"))).Value!;
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        context.RoleClaims.Add(new ApplicationRoleClaim { RoleId = role.Id, ClaimType = "test", ClaimValue = "reports", Active = true });
        long roleTypeId = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        ApplicationRole inactive = new() { Name = "Audits", NormalizedName = "AUDITS", Code = "AUDITS", RoleTypeId = roleTypeId, Active = false };
        if (bulk)
        {
            context.Roles.Add(inactive);
        }

        await context.SaveChangesAsync();

        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "before", CachePolicies.Roles);
        if (bulk)
        {
            ToggleRolesRequest request = new() { RoleIds = [role.Id, role.Id.ToUpperInvariant(), inactive.Id, Guid.NewGuid().ToString()] };
            Result<ToggleRolesResponse> first = await service.ToggleRoles(request);
            Assert.Equal(ResultStatus.Success, first.Status);
            Assert.Equal(2, first.Value!.ToggledCount);
            Assert.Equal(2, first.Value.SkippedCount);
            Assert.Equal([false, true], first.Value.Toggled.Select(x => x.Active));
            Assert.Contains("repeated", first.Value.Skipped[0].Reason);
            Assert.Contains("does not exist", first.Value.Skipped[1].Reason);
            Assert.Equal(1, saves.Count);
            Assert.Equal("after", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
            Assert.Equal([true, false], (await service.ToggleRoles(request)).Value!.Toggled.Select(x => x.Active));
        }
        else
        {
            RoleIdRequest request = new() { RoleId = role.Id };
            Assert.False((await service.ToggleRole(request)).Value);
            Assert.Equal("after", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
            Assert.True((await service.ToggleRole(request)).Value);
        }

        Assert.Equal(2, saves.Count);
        await using NexoraDbContext reader = database.CreateContext();
        Assert.True(await reader.Roles.Where(x => x.Id == role.Id).Select(x => x.Active).SingleAsync());
        Assert.True(await reader.RoleClaims.AnyAsync(x => x.RoleId == role.Id));
    }

    [Theory]
    [InlineData("user")]
    [InlineData("membership")]
    [InlineData("inactive-type")]
    [InlineData("protected")]
    [InlineData("reserved")]
    [InlineData("missing")]
    public async Task ToggleRoleRestrictionsAlsoProduceBulkSkipReasons(string restriction)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        RoleResponse role = (await service.CreateRole(NewRole(database, "Reports", "REPORTS"))).Value!;
        string roleId = role.Id;
        ResultStatus expected = ResultStatus.Conflict;
        if (restriction is "user" or "membership")
        {
            UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            ApplicationUser user = await CreateUserAsync(context, users, "role-toggle", SeedingConstants.UserTypes.StaffCode);
            if (restriction == "user")
            {
                context.UserRoles.Add(new ApplicationUserRole { RoleId = role.Id, UserId = user.Id });
            }
            else
            {
                context.UserRoles.Add(new ApplicationUserRole { RoleId = role.Id, UserId = user.Id, OrganisationMembership = new OrganisationMembership { UserId = user.Id, Organisation = new Organisation { Name = "Test" } } });
            }
        }
        else if (restriction == "inactive-type")
        {
            ApplicationRole tracked = await context.Roles.SingleAsync(x => x.Id == role.Id);
            tracked.Active = false;
            tracked.RoleType = new RoleType { Code = "INACTIVE", Name = "Inactive test", Active = false };
            expected = ResultStatus.Conflict;
        }
        else if (restriction is "protected" or "reserved")
        {
            long roleTypeId = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
            ApplicationRole protectedRole = new()
            {
                Name = restriction == "reserved" ? "Customer" : "Protected test",
                Code = "PROTECTED_TEST",
                RoleTypeId = roleTypeId,
                IsSystemDefined = restriction == "protected"
            };
            context.Roles.Add(protectedRole);
            roleId = protectedRole.Id;
            expected = ResultStatus.Forbidden;
        }
        else
        {
            roleId = Guid.NewGuid().ToString();
            expected = ResultStatus.NotFound;
        }

        await context.SaveChangesAsync();
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "preserved", CachePolicies.Roles);

        Assert.Equal(expected, (await service.ToggleRole(new RoleIdRequest { RoleId = roleId })).Status);
        Result<ToggleRolesResponse> result = await service.ToggleRoles(new ToggleRolesRequest { RoleIds = [roleId] });
        Assert.Equal(ResultStatus.Success, result.Status);
        Assert.Equal(0, result.Value!.ToggledCount);
        Assert.Equal(roleId, Assert.Single(result.Value.Skipped).RoleId);
        Assert.Equal("preserved", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InactiveRoleTypeAllowsDeactivationButBlocksReactivation(bool bulk)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        RoleResponse created = (await service.CreateRole(NewRole(database, "Reports", "REPORTS"))).Value!;
        ApplicationRole role = await context.Roles.SingleAsync(x => x.Id == created.Id);
        role.RoleType = new RoleType { Code = "INACTIVE", Name = "Inactive test", Active = false };
        await context.SaveChangesAsync();

        const string conflict = "Role type 'Inactive test (INACTIVE)' is inactive.";
        if (bulk)
        {
            ToggleRolesRequest request = new() { RoleIds = [role.Id] };
            Result<ToggleRolesResponse> deactivation = await service.ToggleRoles(request);
            Assert.Equal(ResultStatus.Success, deactivation.Status);
            Assert.False(Assert.Single(deactivation.Value!.Toggled).Active);

            Result<ToggleRolesResponse> activation = await service.ToggleRoles(request);
            Assert.Equal(ResultStatus.Success, activation.Status);
            Assert.Equal(0, activation.Value!.ToggledCount);
            Assert.Equal(conflict, Assert.Single(activation.Value.Skipped).Reason);
        }
        else
        {
            RoleIdRequest request = new() { RoleId = role.Id };
            Result<bool> deactivation = await service.ToggleRole(request);
            Assert.Equal(ResultStatus.Success, deactivation.Status);
            Assert.False(deactivation.Value);

            Result<bool> activation = await service.ToggleRole(request);
            Assert.Equal(ResultStatus.Conflict, activation.Status);
            Assert.Equal(conflict, activation.Error);
        }

        Assert.False(await context.Roles.Where(x => x.Id == role.Id).Select(x => x.Active).SingleAsync());
    }


    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task ToggleFailuresPreserveStatusAndCache(bool bulk, bool concurrency)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
        {
            if (!concurrency)
            {
                services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [new RejectPermissionCommit()]));
            }
        });
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        await using NexoraDbContext reader = database.CreateContext();
        long type = await reader.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        ApplicationRole role = new() { Name = "Reports", NormalizedName = "REPORTS", Code = "REPORTS", RoleTypeId = type };
        reader.Roles.Add(role);
        await reader.SaveChangesAsync();
        if (concurrency)
        {
            NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
            await context.Roles.SingleAsync(x => x.Id == role.Id);
            role.ConcurrencyStamp = Guid.NewGuid().ToString();
            await reader.SaveChangesAsync();
        }

        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        string key = RoleCacheKeys.GetRoles(new RoleRequest());
        await cache.Set(key, "preserved", CachePolicies.Roles);
        if (!concurrency)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ToggleRoles(new ToggleRolesRequest { RoleIds = [role.Id] }));
        }
        else if (bulk)
        {
            Assert.Equal(ResultStatus.Conflict, (await service.ToggleRoles(new ToggleRolesRequest { RoleIds = [role.Id] })).Status);
        }
        else
        {
            Assert.Equal(ResultStatus.Conflict, (await service.ToggleRole(new RoleIdRequest { RoleId = role.Id })).Status);
        }

        Assert.True(await reader.Roles.Where(x => x.Id == role.Id).Select(x => x.Active).SingleAsync());
        Assert.Equal("preserved", await cache.GetOrCreate(key, _ => ValueTask.FromResult("after"), CachePolicies.Roles));
    }


    [Theory]
    [InlineData("success", ResultStatus.Success)]
    [InlineData("user missing", ResultStatus.NotFound)]
    [InlineData("role missing", ResultStatus.NotFound)]
    [InlineData("inactive role", ResultStatus.Conflict)]
    [InlineData("inactive type", ResultStatus.Conflict)]
    [InlineData("persistence failure", ResultStatus.Conflict)]
    public async Task AddUserToRoleIsIdempotentAndReportsPersistenceFailures(string scenario, ResultStatus expected)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        ApplicationUser target = await CreateUserAsync(context, users, "assign-target", SeedingConstants.UserTypes.StaffCode);
        ApplicationRole role = await context.Roles.Include(x => x.RoleType).SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
        if (scenario == "inactive role")
        {
            role.Active = false;
            await context.SaveChangesAsync();
        }
        else if (scenario == "inactive type")
        {
            role.RoleType.Active = false;
            await context.SaveChangesAsync();
        }

        AddUserToRoleRequest request = new()
        {
            UserId = scenario == "user missing" ? Guid.NewGuid().ToString() : target.Id,
            RoleId = scenario == "role missing" ? Guid.NewGuid().ToString() : role.Id
        };
        if (scenario == "persistence failure")
        {
            await context.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectAssignment BEFORE INSERT ON AspNetUserRoles BEGIN SELECT RAISE(ABORT, 'Test assignment rejected'); END;");
        }

        Result<bool> result = await service.AddUserToRole(request);
        Assert.Equal(expected, result.Status);

        if (expected == ResultStatus.Success)
        {
            Assert.True(result.Value);
            role.Active = false;
            await context.SaveChangesAsync();
            Assert.True((await service.AddUserToRole(request)).Value);
        }

        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(expected == ResultStatus.Success ? 1 : 0, await reader.UserRoles.CountAsync(x => x.UserId == target.Id && x.RoleId == role.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddUserToRoleParticipatesInCallerTransaction(bool commit)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        IUnitOfWork unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        string roleId = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.SupportCode).Select(x => x.Id).SingleAsync();
        string userId;

        await using (IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionScopeAsync(System.Data.IsolationLevel.Serializable))
        {
            Guid transactionId = context.Database.CurrentTransaction!.TransactionId;
            ApplicationUser user = await CreateUserAsync(context, users, "transaction-target", SeedingConstants.UserTypes.StaffCode);
            userId = user.Id;

            Assert.True((await service.AddUserToRole(new AddUserToRoleRequest { UserId = userId, RoleId = roleId })).Value);
            Assert.Equal(transactionId, context.Database.CurrentTransaction!.TransactionId);
            Assert.True(await context.UserRoles.AnyAsync(x => x.UserId == userId && x.RoleId == roleId));

            if (commit)
            {
                await transaction.CommitAsync();
            }
        }

        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(commit, await reader.Users.AnyAsync(x => x.Id == userId));
        Assert.Equal(commit, await reader.UserRoles.AnyAsync(x => x.UserId == userId && x.RoleId == roleId));
    }


    [Theory]
    [InlineData("success", ResultStatus.Success)]
    [InlineData("missing role", ResultStatus.NotFound)]
    [InlineData("empty", ResultStatus.ValidationError)]
    [InlineData("inactive role", ResultStatus.Conflict)]
    [InlineData("inactive type", ResultStatus.Conflict)]
    [InlineData("write failure", ResultStatus.Conflict)]
    [InlineData("rollback", ResultStatus.Success)]
    public async Task AddUsersToRoleReportsAssignmentsAndLeavesTransactionToCaller(string scenario, ResultStatus expected)
    {
        using SqliteTestDatabase database = new();
        AssignmentQueryObserver observer = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [observer])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        IUnitOfWork unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        ApplicationUser existing = await CreateUserAsync(context, users, "assign-existing", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser first = await CreateUserAsync(context, users, "assign-first", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser second = await CreateUserAsync(context, users, "assign-second", SeedingConstants.UserTypes.StaffCode);
        ApplicationRole role = await context.Roles.Include(x => x.RoleType).SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
        await AddPlatformAssignment(context, existing, role.Id);
        if (scenario == "inactive role")
        {
            role.Active = false;
        }
        else if (scenario == "inactive type")
        {
            role.RoleType.Active = false;
        }

        await context.SaveChangesAsync();
        if (scenario == "write failure")
        {
            await context.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectAssignment BEFORE INSERT ON AspNetUserRoles BEGIN SELECT RAISE(ABORT, 'Test assignment rejected'); END;");
        }

        string missingId = Guid.NewGuid().ToString();
        AddUsersToRoleRequest request = new()
        {
            RoleId = scenario == "missing role" ? Guid.NewGuid().ToString() : role.Id,
            UserIds = scenario == "empty" ? [] : [existing.Id, first.Id, first.Id.ToUpperInvariant(), missingId, second.Id]
        };

        await using (IUnitOfWorkTransaction transaction = await unitOfWork.BeginTransactionScopeAsync(System.Data.IsolationLevel.Serializable))
        {
            Guid transactionId = context.Database.CurrentTransaction!.TransactionId;
            observer.Queries.Clear();
            Result<AddUsersToRoleResponse> result = await service.AddUsersToRole(request);
            Assert.Equal(expected, result.Status);
            Assert.Equal(transactionId, context.Database.CurrentTransaction!.TransactionId);

            if (scenario is "success" or "rollback")
            {
                Assert.Equal([first.Id, second.Id], result.Value!.AddedUserIds);
                Assert.Equal([existing.Id], result.Value.AlreadyAssignedUserIds);
                Assert.Equal([first.Id.ToUpperInvariant(), missingId], result.Value.Skipped.Select(x => x.UserId));

                Assert.Equal(4, observer.Queries.Count(x => !x.Contains("AuditOutcomes", StringComparison.Ordinal)));
                Assert.Equal(2, observer.Queries.Count(x => x.Contains("AspNetUsers", StringComparison.Ordinal)));
                Assert.Single(observer.Queries, x => x.Contains("AspNetUserRoles", StringComparison.Ordinal));
                observer.Queries.Clear();

                Result<AddUsersToRoleResponse> repeated = await service.AddUsersToRole(request);
                Assert.Empty(repeated.Value!.AddedUserIds);
                Assert.Equal([existing.Id, first.Id, second.Id], repeated.Value.AlreadyAssignedUserIds);
                Assert.Equal(4, observer.Queries.Count);
                if (scenario == "success")
                {
                    await transaction.CommitAsync();
                }
            }
            else if (scenario == "write failure")
            {
                Assert.False(await context.UserRoles.AnyAsync(x => x.UserId == first.Id && x.RoleId == role.Id));
                Assert.Null(result.Value);
            }
        }

        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(scenario == "success" ? 3 : 1, await reader.UserRoles.CountAsync(x => x.RoleId == role.Id));
    }


    [Theory]
    [InlineData("replace", ResultStatus.Success)]
    [InlineData("identical", ResultStatus.Success)]
    [InlineData("identical absent", ResultStatus.Conflict)]
    [InlineData("already replaced", ResultStatus.Success)]
    [InlineData("already replaced inactive type", ResultStatus.Success)]
    [InlineData("already replaced inactive destination", ResultStatus.Success)]
    [InlineData("neither assigned", ResultStatus.Conflict)]
    [InlineData("missing user", ResultStatus.NotFound)]
    [InlineData("missing previous", ResultStatus.NotFound)]
    [InlineData("missing replacement", ResultStatus.NotFound)]
    [InlineData("inactive role", ResultStatus.Conflict)]
    [InlineData("inactive type", ResultStatus.Conflict)]
    public async Task RemoveUserFromRoleReplacesRolesAndHandlesExistingState(string scenario, ResultStatus expected)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        ApplicationUser user = await CreateUserAsync(context, users, "replacement-target", SeedingConstants.UserTypes.StaffCode);
        ApplicationRole oldRole = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
        RoleResponse created = (await service.CreateRole(NewRole(database, "Replacement", "REPLACEMENT"))).Value!;
        ApplicationRole newRole = await context.Roles.Include(x => x.RoleType).SingleAsync(x => x.Id == created.Id);
        bool assignedNew = scenario.StartsWith("already replaced", StringComparison.Ordinal);
        bool assignedOld = !assignedNew && scenario is not ("neither assigned" or "identical absent");
        if (assignedOld)
        {
            await AddPlatformAssignment(context, user, oldRole.Id);
        }

        if (assignedNew)
        {
            await AddPlatformAssignment(context, user, newRole.Id);
        }

        if (scenario is "inactive role" or "already replaced inactive destination")
        {
            newRole.Active = false;
        }
        else if (scenario is "inactive type" or "already replaced inactive type")
        {
            newRole.RoleType.Active = false;
        }

        await context.SaveChangesAsync();
        RemoveUserFromRoleRequest request = new()
        {
            UserId = scenario == "missing user" ? Guid.NewGuid().ToString() : user.Id,
            RoleId = scenario == "missing previous" ? Guid.NewGuid().ToString() : oldRole.Id,
            NewRoleId = scenario switch
            {
                "identical" or "identical absent" => oldRole.Id.ToUpperInvariant(),
                "missing replacement" => Guid.NewGuid().ToString(),
                _ => newRole.Id
            }
        };

        int auditCountBefore = await context.AuditTrails.CountAsync();
        Result<bool> result = await service.RemoveUserFromRole(request);
        Assert.Equal(expected, result.Status);
        Assert.Null(context.Database.CurrentTransaction);
        await using NexoraDbContext reader = database.CreateContext();
        List<string> roleIds = await reader.UserRoles.Where(x => x.UserId == user.Id).Select(x => x.RoleId).ToListAsync();
        if (result.IsSuccess)
        {
            Assert.True(result.Value);
            Assert.Equal(scenario == "identical" ? oldRole.Id : newRole.Id, Assert.Single(roleIds));
            Assert.True((await service.RemoveUserFromRole(request)).Value);
            Assert.Equal(1, await reader.UserRoles.CountAsync(x => x.UserId == user.Id));
        }
        else
        {
            Assert.Equal(auditCountBefore, await reader.AuditTrails.CountAsync());
            Assert.Equal(assignedOld, roleIds.Contains(oldRole.Id));
            Assert.Equal(assignedNew, roleIds.Contains(newRole.Id));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemoveUserFromRoleUpdatesOneAssignmentAndRollsBackOnFailure(bool commit)
    {
        using SqliteTestDatabase database = new();
        RemoveUserFromRoleRequest request;
        await using (ServiceProvider setup = CreateProvider(database))
        {
            await using AsyncServiceScope scope = setup.CreateAsyncScope();
            NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
            UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            ApplicationUser user = await CreateUserAsync(context, users, "replacement-rollback", SeedingConstants.UserTypes.StaffCode);
            ApplicationRole oldRole = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
            IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
            RoleResponse replacement = (await service.CreateRole(NewRole(database, "Replacement", "REPLACEMENT"))).Value!;
            await AddPlatformAssignment(context, user, oldRole.Id);
            request = new RemoveUserFromRoleRequest { UserId = user.Id, RoleId = oldRole.Id, NewRoleId = replacement.Id };
            if (!commit)
            {
                await context.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectReplacement BEFORE UPDATE OF RoleId ON AspNetUserRoles BEGIN SELECT RAISE(ABORT, 'Test replacement rejected'); END;");
            }
        }

        RoleReplacementCommitObserver observer = new();
        RoleReplacementSaveObserver saves = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
        {
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [observer, saves]));
        });
        await using AsyncServiceScope attempt = provider.CreateAsyncScope();
        IRoleClaimService roleClaims = attempt.ServiceProvider.GetRequiredService<IRoleClaimService>();

        Result<bool> result = await roleClaims.RemoveUserFromRole(request);

        Assert.Equal(commit ? ResultStatus.Success : ResultStatus.ValidationError, result.Status);
        (EntityState state, int count, Guid transactionId) = Assert.Single(saves.Writes);
        Assert.Equal((EntityState.Modified, 1), (state, count));

        Assert.Equal(commit ? 1 : 0, observer.Commits);
        Assert.Equal(commit ? transactionId : null, observer.CommittedTransactionId);
        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(commit ? request.NewRoleId : request.RoleId,
            await reader.UserRoles.Where(x => x.UserId == request.UserId).Select(x => x.RoleId).SingleAsync());
    }

    private sealed class RoleReplacementCommitObserver : DbTransactionInterceptor
    {
        public int Commits { get; private set; }
        public Guid? CommittedTransactionId { get; private set; }

        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Commits++;
            CommittedTransactionId = eventData.TransactionId;
            return Task.CompletedTask;
        }
    }



    [Theory]
    [InlineData("replace", ResultStatus.Success)]
    [InlineData("missing previous", ResultStatus.NotFound)]
    [InlineData("missing replacement", ResultStatus.NotFound)]
    [InlineData("same role", ResultStatus.ValidationError)]
    [InlineData("inactive role", ResultStatus.Conflict)]
    [InlineData("inactive type", ResultStatus.Conflict)]
    [InlineData("update failure", ResultStatus.Conflict)]
    public async Task RemoveUsersFromRoleBatchesReadsAndRollsBackFailedUpdates(string scenario, ResultStatus expected)
    {
        using SqliteTestDatabase database = new();
        AssignmentQueryObserver queries = new();
        RoleReplacementSaveObserver saves = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [queries, saves])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        ApplicationUser first = await CreateUserAsync(context, users, "replace-first", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser second = await CreateUserAsync(context, users, "replace-second", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser unassigned = await CreateUserAsync(context, users, "replace-unassigned", SeedingConstants.UserTypes.StaffCode);
        ApplicationRole oldRole = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
        RoleResponse created = (await service.CreateRole(NewRole(database, "Replacement", "REPLACEMENT"))).Value!;
        ApplicationRole newRole = await context.Roles.Include(x => x.RoleType).SingleAsync(x => x.Id == created.Id);
        await AddPlatformAssignment(context, first, oldRole.Id);
        await AddPlatformAssignment(context, second, oldRole.Id);
        if (scenario == "inactive role")
        {
            newRole.Active = false;
        }
        else if (scenario == "inactive type")
        {
            newRole.RoleType.Active = false;
        }

        await context.SaveChangesAsync();
        if (scenario == "update failure")
        {
            await context.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER RejectReplacement BEFORE UPDATE OF RoleId ON AspNetUserRoles
                WHEN OLD.UserId IN (SELECT Id FROM AspNetUsers WHERE UserName = 'replace-second')
                BEGIN SELECT RAISE(ABORT, 'Test replacement rejected'); END;
                """);
        }

        queries.Queries.Clear();
        saves.Writes.Clear();
        string missingUserId = Guid.NewGuid().ToString();
        RemoveUsersFromRoleRequest request = new()
        {
            RoleId = scenario == "missing previous" ? Guid.NewGuid().ToString() : oldRole.Id,
            NewRoleId = scenario switch
            {
                "missing replacement" => Guid.NewGuid().ToString(),
                "same role" => oldRole.Id.ToUpperInvariant(),
                _ => newRole.Id
            },
            UserIds = [first.Id, first.Id.ToUpperInvariant(), second.Id, unassigned.Id, missingUserId]
        };

        if (scenario == "update failure")
        {
            await Assert.ThrowsAsync<DbUpdateException>(() => service.RemoveUsersFromRole(request));
        }
        else
        {
            Result<RemoveUsersFromRoleResponse> result = await service.RemoveUsersFromRole(request);
            Assert.Equal(expected, result.Status);
            if (result.IsSuccess)
            {
                Assert.Equal([first.Id, second.Id], result.Value!.UpdatedUserIds);
                Assert.Equal([first.Id.ToUpperInvariant(), unassigned.Id, missingUserId], result.Value.Skipped.Select(x => x.UserId));
                Assert.Equal(2, result.Value.UpdatedCount);
                Assert.Equal(3, result.Value.SkippedCount);
            }
        }

        if (scenario is "replace" or "update failure")
        {
            Assert.Equal(4, queries.Queries.Count(x => !x.Contains("AuditOutcomes", StringComparison.Ordinal)));
            Assert.Equal(2, queries.Queries.Count(x => x.Contains("AspNetUsers", StringComparison.Ordinal)));
            Assert.Single(queries.Queries, x => x.Contains("AspNetUserRoles", StringComparison.Ordinal));
            (EntityState state, int count, _) = Assert.Single(saves.Writes);
            Assert.Equal((EntityState.Modified, 2), (state, count));
        }
        else
        {
            Assert.Empty(saves.Writes);
        }

        Assert.Null(context.Database.CurrentTransaction);
        await using NexoraDbContext reader = database.CreateContext();
        List<ApplicationUserRole> stored = await reader.UserRoles.Where(x => x.UserId == first.Id || x.UserId == second.Id).ToListAsync();
        Assert.Equal(scenario == "replace" ? 0 : 2, stored.Count(x => x.RoleId == oldRole.Id));
        Assert.Equal(scenario == "replace" ? 2 : 0, stored.Count(x => x.RoleId == newRole.Id));
    }

    private sealed class RoleReplacementSaveObserver : SaveChangesInterceptor
    {
        public List<(EntityState State, int Count, Guid TransactionId)> Writes { get; } = [];

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            DbContext context = eventData.Context!;
            EntityState[] states = context.ChangeTracker.Entries<ApplicationUserRole>().Where(x => x.State == EntityState.Modified)
                .Select(x => x.State).ToArray();
            if (states.Length > 0)
            {
                Writes.Add((Assert.Single(states.Distinct()), states.Length, context.Database.CurrentTransaction!.TransactionId));
            }

            return ValueTask.FromResult(result);
        }
    }


    [Theory]
    [InlineData(-1, ResultStatus.NotFound)]
    [InlineData(0, ResultStatus.NotFound)]
    [InlineData(1, ResultStatus.Success)]
    [InlineData(2, ResultStatus.Conflict)]
    public async Task UserRoleReadsHandleMissingSingleAndMultipleAssignments(int assignmentCount, ResultStatus singleStatus)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        bool scopedRoles = assignmentCount > 1;
        string roleType = scopedRoles ? SeedingConstants.RoleTypes.OrganisationCode : SeedingConstants.RoleTypes.PlatformCode;
        string userType = scopedRoles ? SeedingConstants.UserTypes.CustomerCode : SeedingConstants.UserTypes.StaffCode;
        ApplicationUser user = await CreateUserAsync(context, users, "role-reader", userType);
        RoleResponse inactive = (await service.CreateRole(NewRole(database, "Inactive role", "INACTIVE_ROLE", roleType))).Value!;
        RoleResponse active = (await service.CreateRole(NewRole(database, "Active role", "ACTIVE_ROLE", roleType))).Value!;
        if (assignmentCount > 0)
        {
            ApplicationRole inactiveRole = await context.Roles.SingleAsync(x => x.Id == inactive.Id);
            inactiveRole.Active = false;
            OrganisationMembership? membership = scopedRoles
                ? new OrganisationMembership { User = user, Organisation = new Organisation { Name = "First scope" } }
                : null;
            context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, RoleId = inactive.Id, Active = false, OrganisationMembership = membership });
        }

        if (assignmentCount > 1)
        {
            OrganisationMembership membership = new() { User = user, Organisation = new Organisation { Name = "Second scope" } };
            context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, RoleId = active.Id, OrganisationMembership = membership });
        }

        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        UserRequest request = new() { UserId = assignmentCount < 0 ? Guid.NewGuid().ToString() : user.Id };

        Result<RoleResponse> single = await service.GetRoleByUserId(request);
        Result<List<RoleResponse>> multiple = await service.GetUserRoles(request);

        Assert.Equal(singleStatus, single.Status);
        Assert.Equal(assignmentCount < 0 ? ResultStatus.NotFound : ResultStatus.Success, multiple.Status);
        if (assignmentCount < 0)
        {
            Assert.Null(multiple.Value);
            return;
        }

        Assert.Equal(assignmentCount, multiple.Value!.Count);
        if (assignmentCount > 0)
        {
            RoleResponse inactiveResult = Assert.Single(multiple.Value, x => x.Id == inactive.Id);
            Assert.Equal(roleType, inactiveResult.RoleTypeCode);
            Assert.False(inactiveResult.Active);
        }

        if (assignmentCount == 1)
        {
            Assert.Equal(inactive.Id, single.Value!.Id);
            Assert.Equal(SeedingConstants.RoleTypes.PlatformCode, single.Value.RoleTypeCode);
        }

        if (assignmentCount > 1)
        {
            Assert.True(Assert.Single(multiple.Value, x => x.Id == active.Id).Active);
            Assert.Null(single.Value);
        }
    }


    [Fact]
    public async Task GetRolesFiltersAndPagesProjectedRolesWithRelationshipCounts()
    {
        using SqliteTestDatabase database = new();
        AssignmentQueryObserver observer = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [observer])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        ApplicationUser user = await CreateUserAsync(context, users, "role-filter", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser secondUser = await CreateUserAsync(context, users, "role-filter-inactive", SeedingConstants.UserTypes.StaffCode);
        RoleResponse alpha = (await service.CreateRole(NewRole(database, "Test Alpha", "Z_ALPHA"))).Value!;
        RoleResponse beta = (await service.CreateRole(NewRole(database, "Test Beta", "A_BETA"))).Value!;
        ApplicationRole inactive = await context.Roles.SingleAsync(x => x.Id == beta.Id);
        inactive.Active = false;
        context.UserRoles.AddRange(new ApplicationUserRole { RoleId = alpha.Id, UserId = user.Id },
            new ApplicationUserRole { RoleId = beta.Id, UserId = secondUser.Id, Active = false });
        context.RoleClaims.AddRange(
            new ApplicationRoleClaim { RoleId = alpha.Id, ClaimType = "test", ClaimValue = "read", Active = true },
            new ApplicationRoleClaim { RoleId = alpha.Id, ClaimType = "test", ClaimValue = "edit", Active = false });
        await context.SaveChangesAsync();
        int expectedTotal = await context.Roles.CountAsync();
        context.ChangeTracker.Clear();
        observer.Queries.Clear();

        Result<PagedResponse<RoleResponse>> all = await service.GetRoles(new GetRoleRequest());

        Assert.Equal(ResultStatus.Success, all.Status);
        Assert.Equal(expectedTotal, all.Value!.MetaData!.TotalCount);
        Assert.Contains(all.Value.Items!, x => x.Id == alpha.Id);
        Assert.Contains(all.Value.Items!, x => x.Id == beta.Id);
        Assert.Equal(2, observer.Queries.Count);
        Assert.Matches("ORDER BY[^\\r\\n]*\"Name\"[^\\r\\n]*\"Id\"", observer.Queries[1]);
        Assert.Contains(observer.Queries, x => x.Contains("AspNetRoleClaims", StringComparison.Ordinal) && x.Contains("COUNT", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(context.ChangeTracker.Entries());

        GetRoleRequest request = new() { SearchTerm = " Test ", PageSize = 1 };
        PagedResponse<RoleResponse> first = (await service.GetRoles(request)).Value!;
        RoleResponse firstRole = Assert.Single(first.Items!);
        Assert.Equal(alpha.Id, firstRole.Id);
        Assert.Equal(2, firstRole.ClaimCount);
        Assert.Equal(1, firstRole.UserCount);
        Assert.Equal(SeedingConstants.RoleTypes.PlatformCode, firstRole.RoleTypeCode);
        Assert.Equal(2, first.MetaData!.TotalCount);
        Assert.Equal(2, first.MetaData.TotalPages);

        request.PageNumber = 2;
        request.OrderBy = " ";
        Assert.Equal(beta.Id, Assert.Single((await service.GetRoles(request)).Value!.Items!).Id);

        request.PageNumber = 1;
        request.OrderBy = "Code";
        RoleResponse codeFirst = Assert.Single((await service.GetRoles(request)).Value!.Items!);
        Assert.Equal(beta.Id, codeFirst.Id);
        Assert.Equal(1, codeFirst.UserCount);
        Assert.False(codeFirst.Active);

        request.Active = true;
        Assert.Equal(alpha.Id, Assert.Single((await service.GetRoles(request)).Value!.Items!).Id);
        request.Active = false;
        Assert.Equal(beta.Id, Assert.Single((await service.GetRoles(request)).Value!.Items!).Id);

        request.SearchTerm = "no matching role";
        PagedResponse<RoleResponse> empty = (await service.GetRoles(request)).Value!;
        Assert.Empty(empty.Items!);
        Assert.Equal(0, empty.MetaData!.TotalCount);
    }


    [Fact]
    public async Task GetRolesWithoutParametersReturnsAllRolesAndTheirRelationshipCounts()
    {
        using SqliteTestDatabase database = new();
        AssignmentQueryObserver observer = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [observer])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        ApplicationUser user = await CreateUserAsync(context, users, "role-catalogue", SeedingConstants.UserTypes.StaffCode);
        long roleTypeId = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        List<ApplicationRole> roles = [];
        int pageSize = new GetRoleRequest().PageSize;
        for (int index = 0; index <= pageSize; index++)
        {
            roles.Add(new ApplicationRole { Name = $"Test role {index:D2}", Code = $"TEST_ROLE_{index}", RoleTypeId = roleTypeId, Active = index != 0 });
        }

        context.Roles.AddRange(roles);
        context.UserRoles.Add(new ApplicationUserRole { RoleId = roles[0].Id, UserId = user.Id, Active = false });
        context.RoleClaims.Add(new ApplicationRoleClaim { RoleId = roles[0].Id, ClaimType = "test", ClaimValue = "read", Active = false });
        await context.SaveChangesAsync();

        List<string?> expectedNames = await context.Roles.OrderBy(x => x.Name).Select(x => x.Name).ToListAsync();
        observer.Queries.Clear();

        Result<List<RoleResponse>> result = await service.GetRoles();

        Assert.Equal(ResultStatus.Success, result.Status);
        List<RoleResponse> listedRoles = Assert.IsType<List<RoleResponse>>(result.Value);
        Assert.Equal(expectedNames, listedRoles.Select(x => x.Name));
        RoleResponse inactive = Assert.Single(listedRoles, x => x.Id == roles[0].Id);
        Assert.False(inactive.Active);
        Assert.Equal(1, inactive.UserCount);
        Assert.Equal(1, inactive.ClaimCount);
        RoleResponse active = Assert.Single(listedRoles, x => x.Id == roles[1].Id);
        Assert.True(active.Active);
        Assert.Equal(0, active.UserCount);
        Assert.Equal(0, active.ClaimCount);
        Assert.Single(observer.Queries);
    }


    [Theory]
    [InlineData("ORGANISATION", "OWNER")]
    [InlineData("PLATFORM", "SUPPORT")]
    public async Task GetRolesFiltersBySeededRoleTypeId(string roleTypeCode, string expectedRoleCode)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        long roleTypeId = await context.RoleTypes.Where(x => x.Code == roleTypeCode).Select(x => x.Id).SingleAsync();
        Result<PagedResponse<RoleResponse>> filtered = await service.GetRoles(new GetRoleRequest { RoleTypeId = roleTypeId, Active = true });
        Result<List<RoleResponse>> all = await service.GetRoles();

        Assert.Equal(ResultStatus.Success, filtered.Status);
        Assert.Contains(filtered.Value!.Items!, x => x.Code == expectedRoleCode);
        Assert.All(filtered.Value.Items!, x =>
        {
            Assert.Equal(roleTypeCode, x.RoleTypeCode);
            Assert.True(x.Active);
        });
        Assert.Contains(all.Value!, x => x.RoleTypeCode == SeedingConstants.RoleTypes.PlatformCode);
        Assert.Contains(all.Value!, x => x.RoleTypeCode == SeedingConstants.RoleTypes.OrganisationCode);

        PagedResponse<RoleResponse> codePage = (await service.GetRoles(new GetRoleRequest
        {
            RoleTypeId = roleTypeId, Active = true, OrderBy = " code ", PageSize = 1
        })).Value!;
        Assert.Equal(filtered.Value.MetaData!.TotalCount, codePage.MetaData!.TotalCount);
        Assert.Equal(filtered.Value.Items!.Select(x => x.Code).Min(), Assert.Single(codePage.Items!).Code);
        await Assert.ThrowsAsync<ArgumentException>(() => service.GetRoles(new GetRoleRequest { OrderBy = "Name DESC" }));
    }


    [Fact]
    public async Task OrganisationRoleAssignmentsPreserveMembershipsAndProtectTheLastOwner()
    {
        using SqliteTestDatabase database = new();
        AssignmentQueryObserver observer = new();
        MembershipTransactionObserver transactions = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [observer, transactions])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();

        ApplicationUser first = await CreateUserAsync(context, users, "org-first", SeedingConstants.UserTypes.CustomerCode);
        ApplicationUser second = await CreateUserAsync(context, users, "org-second", SeedingConstants.UserTypes.CustomerCode);
        ApplicationUser third = await CreateUserAsync(context, users, "org-third", SeedingConstants.UserTypes.CustomerCode);
        Organisation organisation = new() { Name = "First organisation" };
        Organisation other = new() { Name = "Other organisation" };
        context.Organisations.AddRange(organisation, other);
        await context.SaveChangesAsync();
        string ownerId = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.OwnerCode).Select(x => x.Id).SingleAsync();
        string memberId = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.MemberCode).Select(x => x.Id).SingleAsync();
        string adminId = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.AdminCode).Select(x => x.Id).SingleAsync();
        string supportId = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.SupportCode).Select(x => x.Id).SingleAsync();

        AddUserToRoleRequest single = new() { UserId = first.Id, RoleId = ownerId };
        Assert.Equal(ResultStatus.ValidationError, (await service.AddUserToRole(single)).Status);
        single.OrganisationId = Guid.NewGuid().ToString();
        Assert.Equal(ResultStatus.NotFound, (await service.AddUserToRole(single)).Status);
        single.OrganisationId = organisation.Id;
        Assert.True((await service.AddUserToRole(single)).Value);
        Assert.Equal(1, transactions.SerializableScopes);
        Assert.True((await service.AddUserToRole(single)).Value);
        Assert.Equal(1, transactions.SerializableScopes);
        string membershipId = await context.OrganisationMemberships.Where(x => x.OrganisationId == organisation.Id && x.UserId == first.Id).Select(x => x.Id).SingleAsync();
        Assert.True((await service.AddUserToRole(new AddUserToRoleRequest { UserId = first.Id, RoleId = memberId, OrganisationId = other.Id })).Value);
        Assert.Equal(ResultStatus.ValidationError, (await service.AddUserToRole(new AddUserToRoleRequest { UserId = first.Id, RoleId = supportId, OrganisationId = other.Id })).Status);

        RemoveUserFromRoleRequest replacement = new() { UserId = first.Id, RoleId = ownerId, NewRoleId = memberId, OrganisationId = organisation.Id };
        Assert.Equal(ResultStatus.Conflict, (await service.RemoveUserFromRole(replacement)).Status);
        Assert.Equal(ResultStatus.Conflict, (await service.AddUserToRole(new AddUserToRoleRequest { UserId = first.Id, RoleId = memberId, OrganisationId = organisation.Id })).Status);
        Assert.True((await service.AddUserToRole(new AddUserToRoleRequest { UserId = second.Id, RoleId = ownerId, OrganisationId = organisation.Id })).Value);

        RemoveUsersFromRoleRequest bulk = new() { RoleId = ownerId, NewRoleId = memberId, OrganisationId = organisation.Id, UserIds = [first.Id, second.Id] };
        Assert.Equal(ResultStatus.Conflict, (await service.RemoveUsersFromRole(bulk)).Status);
        bulk.UserIds = [first.Id, first.Id.ToUpperInvariant(), third.Id];
        Result<RemoveUsersFromRoleResponse> replaced = await service.RemoveUsersFromRole(bulk);
        Assert.Equal([first.Id], replaced.Value!.UpdatedUserIds);
        Assert.Equal(2, replaced.Value.SkippedCount);

        AddUsersToRoleRequest mixed = new() { RoleId = adminId, OrganisationId = organisation.Id, UserIds = [first.Id, third.Id] };
        await context.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectMembershipInsert BEFORE INSERT ON OrganisationMemberships BEGIN SELECT RAISE(ABORT, 'Test membership insert rejected'); END;");
        await Assert.ThrowsAsync<DbUpdateException>(() => service.AddUsersToRole(mixed));
        Assert.Null(context.Database.CurrentTransaction);
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Equal(0, await context.SaveChangesAsync());
        Assert.Equal(memberId, await context.UserRoles.Where(x => x.OrganisationMembershipId == membershipId).Select(x => x.RoleId).SingleAsync());
        Assert.False(await context.OrganisationMemberships.AnyAsync(x => x.OrganisationId == organisation.Id && x.UserId == third.Id));
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectMembershipInsert;");


        observer.Queries.Clear();
        Result<AddUsersToRoleResponse> assigned = await service.AddUsersToRole(new AddUsersToRoleRequest
        {
            RoleId = adminId, OrganisationId = organisation.Id, UserIds = [first.Id, third.Id, third.Id, Guid.NewGuid().ToString()]
        });
        Assert.Equal([first.Id, third.Id], assigned.Value!.AddedUserIds);
        Assert.Equal(2, assigned.Value.Skipped.Count);
        Assert.Equal(8, observer.Queries.Count(x => !x.Contains("AuditOutcomes", StringComparison.Ordinal)));
        Assert.False(await context.UserRoles.AnyAsync(x => x.OrganisationMembershipId == null && (x.UserId == first.Id || x.UserId == second.Id || x.UserId == third.Id)));

        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(adminId, await reader.UserRoles.Where(x => x.OrganisationMembershipId == membershipId).Select(x => x.RoleId).SingleAsync());
        Assert.Equal(memberId, await reader.UserRoles.Where(x => x.OrganisationMembership!.OrganisationId == other.Id && x.UserId == first.Id).Select(x => x.RoleId).SingleAsync());
        Assert.Equal(ownerId, await reader.UserRoles.Where(x => x.OrganisationMembership!.OrganisationId == organisation.Id && x.UserId == second.Id).Select(x => x.RoleId).SingleAsync());
        Assert.Equal(3, await reader.OrganisationMemberships.CountAsync(x => x.OrganisationId == organisation.Id && x.Active));
        await context.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectMembershipUpdate BEFORE UPDATE OF RoleId ON AspNetUserRoles BEGIN SELECT RAISE(ABORT, 'Test membership update rejected'); END;");
        bulk.RoleId = adminId;
        bulk.UserIds = [first.Id, third.Id];
        await Assert.ThrowsAsync<DbUpdateException>(() => service.RemoveUsersFromRole(bulk));
        Assert.Null(context.Database.CurrentTransaction);
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Equal(0, await context.SaveChangesAsync());

        await Assert.ThrowsAsync<DbUpdateException>(() => service.RemoveUserFromRole(new RemoveUserFromRoleRequest
        {
            UserId = first.Id, OrganisationId = organisation.Id, RoleId = adminId, NewRoleId = memberId
        }));
        Assert.Null(context.Database.CurrentTransaction);
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Equal(0, await context.SaveChangesAsync());
        Assert.Equal(2, await reader.UserRoles.CountAsync(x => x.OrganisationMembership!.OrganisationId == organisation.Id && x.RoleId == adminId));
    }

    [Theory]
    [InlineData(1, 0, 1, false)]
    [InlineData(1, 2, 1, false)]
    [InlineData(2, 1, 1, true)]
    [InlineData(3, 1, 2, true)]
    [InlineData(3, 1, 3, false)]
    public async Task BulkOwnerAssignmentCountsOnlyActiveOwnersInTheTargetOrganisation(int activeOwners, int inactiveOwners, int replacements, bool succeeds)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        string ownerId = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.OwnerCode).Select(x => x.Id).SingleAsync();
        string memberId = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.MemberCode).Select(x => x.Id).SingleAsync();
        long customerTypeId = await context.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.CustomerCode).Select(x => x.Id).SingleAsync();
        Organisation organisation = new() { Name = "Owner counts" };
        Organisation other = new() { Name = "Separate owners" };
        List<OrganisationMembership> memberships = [];
        for (int index = 0; index < activeOwners + inactiveOwners; index++)
        {
            ApplicationUser user = new() { UserTypeId = customerTypeId };
            OrganisationMembership membership = new() { Organisation = organisation, User = user, Active = index < activeOwners };
            memberships.Add(membership);
            context.UserRoles.Add(new ApplicationUserRole { User = user, RoleId = ownerId, OrganisationMembership = membership });
        }

        context.UserRoles.Add(new ApplicationUserRole { User = memberships[0].User, RoleId = ownerId, OrganisationMembership = new OrganisationMembership { Organisation = other, User = memberships[0].User } });
        await context.SaveChangesAsync();

        Result<AddUsersToRoleResponse> result = await service.AddUsersToRole(new AddUsersToRoleRequest
        {
            OrganisationId = organisation.Id, RoleId = memberId, UserIds = memberships.Take(replacements).Select(x => x.UserId).ToList()
        });

        Assert.Equal(succeeds ? ResultStatus.Success : ResultStatus.Conflict, result.Status);
        Assert.Null(context.Database.CurrentTransaction);
        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(succeeds ? activeOwners - replacements : activeOwners,
            await reader.UserRoles.CountAsync(x => x.OrganisationMembership!.OrganisationId == organisation.Id && x.RoleId == ownerId && x.OrganisationMembership.Active));
        Assert.Equal(inactiveOwners, await reader.UserRoles.CountAsync(x => x.OrganisationMembership!.OrganisationId == organisation.Id && x.RoleId == ownerId && !x.OrganisationMembership.Active));
        Assert.True(await reader.UserRoles.AnyAsync(x => x.OrganisationMembership!.OrganisationId == other.Id && x.RoleId == ownerId && x.OrganisationMembership.Active));
        if (succeeds)
        {
            Assert.Equal(memberships.Take(replacements).Select(x => x.UserId), result.Value!.AddedUserIds);
        }
    }


    [Fact]
    public async Task OrganisationInvitationRequiresASelectedRoleAndPersistsItsStatus()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        Organisation organisation = new() { Name = "Inviting organisation" };
        string roleId = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.MemberCode).Select(x => x.Id).SingleAsync();
        long statusId = await context.InvitationStatuses.Where(x => x.Code == AppConstants.InvitationStatuses.PendingCode).Select(x => x.Id).SingleAsync();
        OrganisationInvitation defaultInvitation = new()
        {
            OrganisationId = organisation.Id, Email = "default@example.invalid", InvitationStatusId = statusId, TokenHash = new byte[32], ExpiresAt = DateTimeOffset.UtcNow.AddDays(1)
        };
        OrganisationInvitation selectedInvitation = new()
        {
            OrganisationId = organisation.Id, Email = "selected@example.invalid", RoleId = roleId, InvitationStatusId = statusId, TokenHash = Enumerable.Repeat((byte)1, 32).ToArray(),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(1)
        };
        context.Organisations.Add(organisation);
        await context.SaveChangesAsync();
        context.OrganisationInvitations.Add(defaultInvitation);
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        context.Entry(defaultInvitation).State = EntityState.Detached;

        context.OrganisationInvitations.Add(selectedInvitation);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        Assert.False(await context.OrganisationInvitations.AnyAsync(x => x.Id == defaultInvitation.Id));
        OrganisationInvitation storedSelected = await context.OrganisationInvitations.Include(x => x.Role).Include(x => x.InvitationStatus)
            .SingleAsync(x => x.Id == selectedInvitation.Id);
        Assert.Equal(statusId, storedSelected.InvitationStatus.Id);
        Assert.Null(storedSelected.AcceptedAt);
        Assert.Equal(organisation.Id, storedSelected.OrganisationId);
        Assert.Equal(roleId, storedSelected.Role!.Id);
        Assert.Equal(32, storedSelected.TokenHash.Length);
        Assert.NotEqual(default, storedSelected.CreatedAt);
    }


    private sealed class MembershipTransactionObserver : DbTransactionInterceptor
    {
        public int SerializableScopes { get; private set; }

        public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
        {
            if (eventData.IsolationLevel == System.Data.IsolationLevel.Serializable)
            {
                SerializableScopes++;
            }
            return ValueTask.FromResult(result);
        }
    }


    [Fact]
    public async Task RoleClaimReadsUseTypedMenuAssociationsAndScopeOrganisationGrants()
    {
        using SqliteTestDatabase database = new();
        AssignmentQueryObserver observer = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
            {
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [observer]));
        });
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        ApplicationRole platform = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
        ApplicationRole owner = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        ApplicationRole member = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.MemberCode);
        Menu shared = new() { Name = "Shared", OrderId = 2 };
        Menu earlier = new() { Name = "Earlier", OrderId = 1 };
        Menu disabled = new() { Name = "Disabled", Active = false };
        Organisation first = new() { Name = "First" };
        Organisation second = new() { Name = "Second" };
        Organisation disabledOrganisation = new() { Name = "Disabled", Active = false };

        context.AddRange(first, second, disabledOrganisation,
            new MenuClaim { Menu = shared, RoleTypeId = platform.RoleTypeId, ClaimValue = "read" },
            new MenuClaim { Menu = shared, RoleTypeId = owner.RoleTypeId, ClaimValue = "read" },
            new MenuClaim { Menu = shared, RoleTypeId = owner.RoleTypeId, ClaimValue = "edit" },
            new MenuClaim { Menu = shared, RoleTypeId = owner.RoleTypeId, ClaimValue = "inactive" },
            new MenuClaim { Menu = shared, RoleTypeId = platform.RoleTypeId, ClaimValue = "unassigned" },
            new MenuClaim { Menu = shared, RoleTypeId = platform.RoleTypeId, ClaimValue = "scoped" },
            new MenuClaim { Menu = earlier, RoleTypeId = platform.RoleTypeId, ClaimValue = "scoped" },
            new MenuClaim { Menu = shared, RoleTypeId = platform.RoleTypeId, ClaimValue = "disabled", Active = false },
            new MenuClaim { Menu = disabled, RoleTypeId = platform.RoleTypeId, ClaimValue = "read" },
            new UserClaimBlacklist { Organisation = first, Role = owner, Claim = "edit" },
            new UserClaimBlacklist { Organisation = second, Role = owner, Claim = "read" });
        context.RoleClaims.AddRange(
            new ApplicationRoleClaim { RoleId = platform.Id, Menu = earlier, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "scoped", Active = true },
            new ApplicationRoleClaim { RoleId = platform.Id, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "read", Active = true },
            new ApplicationRoleClaim { RoleId = platform.Id, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "disabled", Active = true },
            new ApplicationRoleClaim { RoleId = platform.Id, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "without-menu", Active = true },
            new ApplicationRoleClaim { RoleId = owner.Id, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "edit", Active = true },
            new ApplicationRoleClaim { RoleId = owner.Id, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "read", Active = true },
            new ApplicationRoleClaim { RoleId = owner.Id, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "inactive", Active = false });
        await context.SaveChangesAsync();

        observer.Queries.Clear();
        Result<List<MenuClaimsResponse>> platformClaims = await service.GetRoleClaims(new RoleIdRequest { RoleId = platform.Id });
        Assert.Collection(platformClaims.Value!,
            menu => { Assert.Equal(earlier.Id, menu.MenuId); Assert.Equal(["scoped"], menu.Claims); },
            menu => { Assert.Equal(shared.Id, menu.MenuId); Assert.Equal(["read"], menu.Claims); });
        Assert.Equal(4, observer.Queries.Count);
        Assert.All(observer.Queries, sql => Assert.DoesNotContain("Permissions", sql, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(["read"], Assert.Single((await service.GetRoleClaims(new RoleIdRequest { RoleId = owner.Id, OrganisationId = first.Id })).Value!).Claims);
        Assert.Equal(["edit"], Assert.Single((await service.GetRoleClaims(new RoleIdRequest { RoleId = owner.Id, OrganisationId = second.Id })).Value!).Claims);
        Assert.Empty((await service.GetRoleClaims(new RoleIdRequest { RoleId = member.Id, OrganisationId = first.Id })).Value!);
        Assert.Equal(["edit", "read"], Assert.Single((await service.GetRoleClaims(new RoleIdRequest { RoleId = owner.Id })).Value!).Claims);
        Assert.Equal(ResultStatus.ValidationError, (await service.GetRoleClaims(new RoleIdRequest { RoleId = owner.Id, OrganisationId = "invalid" })).Status);
        Assert.Equal(ResultStatus.NotFound, (await service.GetRoleClaims(new RoleIdRequest { RoleId = owner.Id, OrganisationId = Guid.NewGuid().ToString() })).Status);
        Assert.Equal(ResultStatus.NotFound, (await service.GetRoleClaims(new RoleIdRequest { RoleId = owner.Id, OrganisationId = disabledOrganisation.Id })).Status);
        await context.Roles.Where(x => x.Id == platform.Id).ExecuteUpdateAsync(x => x.SetProperty(role => role.Active, false));
        Assert.Equal(ResultStatus.NotFound, (await service.GetRoleClaims(new RoleIdRequest { RoleId = platform.Id })).Status);

        context.MenuClaims.Add(new MenuClaim { MenuId = shared.Id, RoleTypeId = platform.RoleTypeId, ClaimValue = "read" });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task GetUserClaimsReturnsActivePlatformClaimValuesRegardlessOfType()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser user = await CreateUserAsync(context, users, "direct-user", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser other = await CreateUserAsync(context, users, "other-user", SeedingConstants.UserTypes.StaffCode);
        ApplicationRole platform = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
        string claimType = SeedingConstants.Administration.ClaimType;
        context.UserClaims.AddRange(
            new ApplicationUserClaim { UserId = user.Id, ClaimType = claimType, ClaimValue = "read" },
            new ApplicationUserClaim { UserId = user.Id, ClaimType = claimType, ClaimValue = "READ" },
            new ApplicationUserClaim { UserId = user.Id, ClaimType = claimType, ClaimValue = "inactive", Active = false },
            new ApplicationUserClaim { UserId = user.Id, ClaimType = "other", ClaimValue = "wrong-type" },
            new ApplicationUserClaim { UserId = other.Id, ClaimType = claimType, ClaimValue = "other-user" });
        context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, RoleId = platform.Id });
        context.RoleClaims.Add(new ApplicationRoleClaim { RoleId = platform.Id, ClaimType = claimType, ClaimValue = "inherited", Active = true });
        await context.SaveChangesAsync();

        Result<List<string>> result = await scope.ServiceProvider.GetRequiredService<IRoleClaimService>()
            .GetUserClaims(new GetUserClaimsRequest { UserId = user.Id.ToUpperInvariant(), RoleTypeId = platform.RoleTypeId });
        Assert.Equal(ResultStatus.Success, result.Status);
        Assert.Equal(new[] { "READ", "read", "wrong-type" }, result.Value!.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task GetUserClaimsUsesOnlyDirectGrantsFromTheSelectedActiveMembership()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser user = await CreateUserAsync(context, users, "member-claims", SeedingConstants.UserTypes.CustomerCode);
        ApplicationRole owner = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        Organisation first = new() { Name = "First" };
        Organisation second = new() { Name = "Second" };
        OrganisationMembership firstMembership = new() { Organisation = first, UserId = user.Id };
        OrganisationMembership previousMembership = new() { Organisation = first, UserId = user.Id, Active = false };
        OrganisationMembership secondMembership = new() { Organisation = second, UserId = user.Id };
        string claimType = SeedingConstants.Administration.ClaimType;
        context.AddRange(
            new ApplicationUserRole { UserId = user.Id, Role = owner, OrganisationMembership = firstMembership },
            new ApplicationUserRole { UserId = user.Id, Role = owner, OrganisationMembership = secondMembership },
            new ApplicationUserClaim { UserId = user.Id, OrganisationMembership = firstMembership, ClaimType = claimType, ClaimValue = "read" },
            new ApplicationUserClaim { UserId = user.Id, OrganisationMembership = secondMembership, ClaimType = claimType, ClaimValue = "write" },
            new ApplicationUserClaim { UserId = user.Id, OrganisationMembership = previousMembership, ClaimType = claimType, ClaimValue = "write" },
            new ApplicationUserClaim { UserId = user.Id, OrganisationMembership = firstMembership, ClaimType = claimType, ClaimValue = "inactive", Active = false },
            new ApplicationRoleClaim { Role = owner, ClaimType = claimType, ClaimValue = "inherited", Active = true },
            new ApplicationUserClaim { UserId = user.Id, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "identity" });
        await context.SaveChangesAsync();

        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        Result<List<string>> firstClaims = await service.GetUserClaims(new GetUserClaimsRequest { UserId = user.Id, RoleTypeId = owner.RoleTypeId, OrganisationId = first.Id });
        Result<List<string>> secondClaims = await service.GetUserClaims(new GetUserClaimsRequest { UserId = user.Id, RoleTypeId = owner.RoleTypeId, OrganisationId = second.Id });
        Assert.Equal(ResultStatus.Success, firstClaims.Status);
        Assert.Equal(["read"], firstClaims.Value);
        Assert.Equal(ResultStatus.Success, secondClaims.Status);
        Assert.Equal(["write"], secondClaims.Value);
    }

    [Theory]
    [InlineData("invalid-user", ResultStatus.ValidationError, "Provide a user ID in hyphenated GUID format.")]
    [InlineData("missing-user", ResultStatus.NotFound, "The user does not exist.")]
    [InlineData("inactive-user", ResultStatus.ValidationError, "The user is inactive.")]
    [InlineData("missing-type", ResultStatus.NotFound, "The role type does not exist.")]
    [InlineData("inactive-type", ResultStatus.ValidationError, "The role type is inactive.")]
    [InlineData("unsupported-type", ResultStatus.ValidationError, "The role type does not support direct user claims.")]
    [InlineData("platform-context", ResultStatus.ValidationError, "An organisation ID cannot be supplied for Platform users.")]
    [InlineData("missing-context", ResultStatus.ValidationError, "An organisation ID is required for Organisation users.")]
    [InlineData("invalid-context", ResultStatus.ValidationError, "Provide an organisation ID in hyphenated GUID format.")]
    [InlineData("missing-organisation", ResultStatus.NotFound, "The organisation does not exist.")]
    [InlineData("inactive-organisation", ResultStatus.ValidationError, "The organisation is inactive.")]
    [InlineData("missing-membership", ResultStatus.NotFound, "The user does not have a membership in the specified organisation.")]
    [InlineData("inactive-membership", ResultStatus.ValidationError, "The organisation membership is inactive.")]
    public async Task GetUserClaimsReturnsSpecificValidationErrors(string scenario, ResultStatus status, string message)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser user = await CreateUserAsync(context, users, "validation-user", SeedingConstants.UserTypes.CustomerCode);
        ApplicationRole owner = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        long platformId = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        RoleType unsupported = new() { Code = "CUSTOM", Name = "Custom" };
        Organisation organisation = new() { Name = "Organisation", Active = scenario != "inactive-organisation" };
        context.AddRange(organisation, unsupported);
        if (scenario == "inactive-membership")
        {
            context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, Role = owner, OrganisationMembership = new OrganisationMembership { Organisation = organisation, UserId = user.Id, Active = false } });
        }

        if (scenario == "inactive-user")
        {
            user.Active = false;
        }

        await context.SaveChangesAsync();
        if (scenario == "inactive-type")
        {
            await context.RoleTypes.Where(x => x.Id == owner.RoleTypeId).ExecuteUpdateAsync(x => x.SetProperty(type => type.Active, false));
        }

        GetUserClaimsRequest request = new()
        {
            UserId = scenario switch { "invalid-user" => "invalid", "missing-user" => Guid.NewGuid().ToString(), _ => user.Id },
            RoleTypeId = scenario switch { "missing-type" => long.MaxValue, "unsupported-type" => unsupported.Id, "platform-context" => platformId, _ => owner.RoleTypeId },
            OrganisationId = scenario switch
            {
                "missing-context" => null,
                "invalid-context" => "invalid",
                "missing-organisation" => Guid.NewGuid().ToString(),
                _ => organisation.Id
            }
        };
        Result<List<string>> result = await scope.ServiceProvider.GetRequiredService<IRoleClaimService>().GetUserClaims(request);
        Assert.Equal(status, result.Status);
        Assert.Equal(message, result.Error);
    }

    [Fact]
    public async Task ClaimCataloguesReturnActiveMenuClaimsAndApplyOptionalPermissionFilters()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        long platformId = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        long organisationId = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.OrganisationCode).Select(x => x.Id).SingleAsync();
        Menu menu = new() { Name = "Catalogue" };
        context.AddRange(
            new MenuClaim { Menu = menu, RoleTypeId = platformId, ClaimValue = "read" },
            new MenuClaim { Menu = menu, RoleTypeId = organisationId, ClaimValue = "read" },
            new MenuClaim { Menu = menu, RoleTypeId = organisationId, ClaimValue = "inactive", Active = false });
        await context.SaveChangesAsync();

        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        Assert.Equal(["read"], Assert.Single((await service.GetAllClaims()).Value!).Claims);
        Assert.Equal(3, (await service.GetPermissions(new GetPermissionRequest())).Value!.Count);
        Assert.Equal("read", Assert.Single((await service.GetPermissions(new GetPermissionRequest { RoleTypeId = checked((int)organisationId), Active = true })).Value!).ClaimValue);
        Assert.Equal("inactive", Assert.Single((await service.GetPermissions(new GetPermissionRequest { Active = false })).Value!).ClaimValue);
        Assert.Equal(ResultStatus.NotFound, (await service.GetPermissions(new GetPermissionRequest { RoleTypeId = int.MaxValue })).Status);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task UpdateRoleClaimsAddsAndReactivatesAssignmentsAtomically(bool organisationRole, bool rejectCommit)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
        {
            if (rejectCommit)
            {
                services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [new RejectPermissionCommit()]));
            }
        });
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        await using NexoraDbContext setup = database.CreateContext();
        string roleCode = organisationRole ? SeedingConstants.Roles.OwnerCode : SeedingConstants.Roles.SupportCode;
        ApplicationRole role = await setup.Roles.SingleAsync(x => x.Code == roleCode);
        Menu first = new() { Name = "First" };
        Menu second = new() { Name = "Second" };
        setup.MenuClaims.AddRange(
            new MenuClaim { Menu = first, RoleTypeId = role.RoleTypeId, ClaimValue = "read" },
            new MenuClaim { Menu = first, RoleTypeId = role.RoleTypeId, ClaimValue = "write" },
            new MenuClaim { Menu = second, RoleTypeId = role.RoleTypeId, ClaimValue = "write" });
        string claimType = SeedingConstants.Administration.ClaimType;
        setup.RoleClaims.AddRange(
                new ApplicationRoleClaim { Menu = first, RoleId = role.Id, ClaimType = claimType, ClaimValue = "read", Active = false },
                new ApplicationRoleClaim { RoleId = role.Id, ClaimType = claimType, ClaimValue = "write", Active = true },
                new ApplicationRoleClaim { RoleId = role.Id, ClaimType = claimType, ClaimValue = "omitted", Active = true });

        await setup.SaveChangesAsync();
        UpdateRoleClaimsRequest request = new()
        {
            RoleId = role.Id, RoleTypeId = role.RoleTypeId,
            Menus = [new MenuClaimsRequest { MenuId = first.Id, Claims = ["read", "read", "write"] },
                new MenuClaimsRequest { MenuId = first.Id, Claims = ["read"] },
                new MenuClaimsRequest { MenuId = second.Id, Claims = ["write"] }]
        };
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        if (rejectCommit)
        {
            InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateRoleClaims(request));
            Assert.Equal("Permission commit rejected.", error.Message);
        }
        else
        {
            Assert.True((await service.UpdateRoleClaims(request)).Value);
            Assert.True((await service.UpdateRoleClaims(request)).Value);
            Assert.True((await service.UpdateRoleClaims(new UpdateRoleClaimsRequest
                { RoleId = role.Id, RoleTypeId = role.RoleTypeId, OrganisationId = request.OrganisationId })).Value);
        }

        await using NexoraDbContext reader = database.CreateContext();
        List<ApplicationRoleClaim> claims = await reader.RoleClaims.AsNoTracking().Where(x => x.RoleId == role.Id && (x.ClaimValue == "read" || x.ClaimValue == "write" || x.ClaimValue == "omitted")).ToListAsync();
        Assert.Equal(3, claims.Count);
        Assert.Equal(!rejectCommit, Assert.Single(claims, x => x.ClaimValue == "read").Active);
        Assert.Null(Assert.Single(claims, x => x.ClaimValue == "write").MenuId);
        Assert.True(Assert.Single(claims, x => x.ClaimValue == "omitted").Active);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplaceUserClaimsKeepsRoleGrantsAndOtherScopesIntact(bool organisationScope)
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser user = await CreateUserAsync(context, users, "claim-replacement", organisationScope ? SeedingConstants.UserTypes.CustomerCode : SeedingConstants.UserTypes.StaffCode);
        string roleCode = organisationScope ? SeedingConstants.Roles.OwnerCode : SeedingConstants.Roles.SupportCode;
        ApplicationRole role = await context.Roles.SingleAsync(x => x.Code == roleCode);
        Organisation organisation = new() { Name = "Selected organisation" };
        Organisation other = new() { Name = "Other organisation" };
        Menu menu = new() { Name = "Claims" };
        string[] inherited = Enumerable.Range(1, 10).Select(x => $"claim-{x}").ToArray();
        string[] values = [.. inherited, "old", "extra", "added"];
        context.AddRange(organisation, other);
        context.MenuClaims.AddRange(values.Select(x => new MenuClaim { Menu = menu, RoleTypeId = role.RoleTypeId, ClaimValue = x }));
        if (organisationScope)
        {
            OrganisationMembership membership = new() { Organisation = organisation, UserId = user.Id };
            context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, Role = role, OrganisationMembership = membership });
            context.UserClaims.Add(new ApplicationUserClaim { UserId = user.Id, OrganisationMembership = membership, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "old" });
        }
        else
        {
            context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, RoleId = role.Id });
            context.UserClaims.Add(new ApplicationUserClaim { UserId = user.Id, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "old" });
        }
        context.RoleClaims.AddRange(inherited.Select(x => new ApplicationRoleClaim { RoleId = role.Id, Active = true,
            ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = x }));

        string? organisationId = organisationScope ? organisation.Id : null;
        context.UserClaimBlacklist.AddRange(
            new UserClaimBlacklist { UserId = user.Id, Organisation = other, Menu = menu, Claim = inherited[8] },
            new UserClaimBlacklist { UserId = user.Id, OrganisationId = organisationId, Menu = menu, Claim = inherited[8], Active = false });
        await context.SaveChangesAsync();

        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        UpdateClaimsRequest replace = new()
        {
            UserId = user.Id, OrganisationId = organisationId,
            Menus = [new MenuClaimRequest { MenuId = menu.Id, Claims = [.. inherited.Take(8), "extra"] }]
        };
        Assert.True((await service.UpdateUserClaims(replace)).IsSuccess);
        Assert.True((await service.UpdateUserClaims(replace)).IsSuccess);
        List<UserClaimBlacklist> scoped = await context.UserClaimBlacklist.AsNoTracking().Where(x => x.OrganisationId == organisationId).ToListAsync();
        Assert.Equal(2, scoped.Count);
        Assert.False(Assert.Single(scoped, x => x.Claim == inherited[8]).Active);
        Assert.True(Assert.Single(scoped, x => x.Claim == inherited[9]).Active);

        GetUserClaimsRequest direct = new() { UserId = user.Id, RoleTypeId = role.RoleTypeId, OrganisationId = organisationId };
        Assert.Equal(["extra"], (await service.GetUserClaims(direct)).Value);
        Assert.Equal(2, Assert.Single((await service.GetAllClaims(new UserRequest { UserId = user.Id, OrganisationId = organisationId })).Value!)
            .Claims.Count(x => x.BlackListed));

        replace.Menus = [new MenuClaimRequest { MenuId = menu.Id, Claims = [.. inherited] }];
        Assert.True((await service.UpdateUserClaims(replace)).IsSuccess);
        Assert.Empty((await service.GetUserClaims(direct)).Value!);
        Assert.Equal(other.Id, (await context.UserClaimBlacklist.AsNoTracking().SingleAsync()).OrganisationId);
        Assert.Equal(10, await context.RoleClaims.CountAsync(x => x.RoleId == role.Id && inherited.Contains(x.ClaimValue!)));

        UpdateClaimsRequest add = new() { UserId = user.Id, OrganisationId = organisationId,
            Menus = [new MenuClaimRequest { MenuId = menu.Id, Claims = ["extra"] }] };
        Assert.True((await service.UpdateUserClaims(add)).IsSuccess);
        add.Menus = [new MenuClaimRequest { MenuId = menu.Id, Claims = ["added"] }];
        Assert.True((await service.UpdateUserClaims(add)).IsSuccess);
        Assert.True((await service.UpdateUserClaims(add)).IsSuccess);
        Assert.Equal(["added"], (await service.GetUserClaims(direct)).Value);

        replace.Menus = [];
        await using (ServiceProvider failingProvider = CreateProvider(database,
            services => services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [new RejectPermissionCommit()]))))
        {
            await using AsyncServiceScope failingScope = failingProvider.CreateAsyncScope();
            IRoleClaimService failingService = failingScope.ServiceProvider.GetRequiredService<IRoleClaimService>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => failingService.UpdateUserClaims(replace));
        }

        Assert.Equal(["added"], (await service.GetUserClaims(direct)).Value);
        Assert.Equal(10, await context.UserClaimBlacklist.CountAsync(x => x.OrganisationId == organisationId));
        Assert.True((await service.UpdateUserClaims(replace)).IsSuccess);
        Assert.Empty((await service.GetUserClaims(direct)).Value!);
        Assert.Equal(10, await context.UserClaimBlacklist.CountAsync(x => x.OrganisationId == organisationId));
    }


    [Fact]
    public async Task UpdateRoleClaimsCreatesScopedPlatformClaimsWithoutReactivatingAGlobalGrant()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        ApplicationRole role = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.SupportCode);
        Menu menu = new() { Name = "Selected" };
        context.MenuClaims.Add(new MenuClaim { Menu = menu, RoleTypeId = role.RoleTypeId, ClaimValue = "read" });
        context.RoleClaims.Add(new ApplicationRoleClaim { RoleId = role.Id, ClaimType = SeedingConstants.Administration.ClaimType, ClaimValue = "read", Active = false });
        await context.SaveChangesAsync();

        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        UpdateRoleClaimsRequest request = new() { RoleId = role.Id, RoleTypeId = role.RoleTypeId, Menus = [SelectMenu(menu, "read")] };
        Assert.True((await service.UpdateRoleClaims(request)).Value);
        Assert.True((await service.UpdateRoleClaims(request)).Value);
        List<ApplicationRoleClaim> claims = await context.RoleClaims.AsNoTracking().Where(x => x.RoleId == role.Id).ToListAsync();
        Assert.Equal(2, claims.Count);
        Assert.False(Assert.Single(claims, x => x.MenuId == null).Active);
        Assert.True(Assert.Single(claims, x => x.MenuId == menu.Id).Active);
    }

    [Theory]
    [InlineData("missing-role", ResultStatus.NotFound, "The role does not exist.")]
    [InlineData("inactive-role", ResultStatus.ValidationError, "The role is inactive.")]
    [InlineData("inactive-type", ResultStatus.ValidationError, "The role type is inactive.")]
    [InlineData("incorrect-type", ResultStatus.ValidationError, "The specified role type does not match the role's assigned role type.")]
    [InlineData("organisation-context", ResultStatus.ValidationError, "An organisation ID cannot be supplied when updating role claims.")]
    [InlineData("missing-menu", ResultStatus.NotFound, "The menu '{menu}' does not exist.")]
    [InlineData("inactive-menu", ResultStatus.ValidationError, "The menu '{menu}' is inactive.")]
    [InlineData("missing-association", ResultStatus.ValidationError, "The claim 'missing' is not associated with menu '{menu}' for the specified role type.")]
    [InlineData("inactive-association", ResultStatus.ValidationError, "The menu claim 'read' is inactive.")]
    [InlineData("wrong-association-type", ResultStatus.ValidationError, "The claim 'read' is not associated with menu '{menu}' for the specified role type.")]
    public async Task UpdateRoleClaimsReturnsSpecificValidationErrors(string scenario, ResultStatus status, string message)
    {
        using SqliteTestDatabase database = new();
        AssignmentQueryObserver observer = new();
        await using ServiceProvider provider = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [observer])));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        ApplicationRole role = await context.Roles.SingleAsync(x => x.Code == SeedingConstants.Roles.OwnerCode);
        long platformId = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        Menu menu = new() { Name = "Menu", Active = scenario != "inactive-menu" };
        context.MenuClaims.Add(new MenuClaim
        {
            Menu = menu, RoleTypeId = scenario == "wrong-association-type" ? platformId : role.RoleTypeId,
            ClaimValue = "read", Active = scenario != "inactive-association"
        });

        await context.SaveChangesAsync();
        if (scenario == "inactive-role")
        {
            await context.Roles.Where(x => x.Id == role.Id).ExecuteUpdateAsync(x => x.SetProperty(r => r.Active, false));
        }
        if (scenario == "inactive-type")
        {
            await context.RoleTypes.Where(x => x.Id == role.RoleTypeId).ExecuteUpdateAsync(x => x.SetProperty(r => r.Active, false));
        }
        UpdateRoleClaimsRequest request = new()
        {
            RoleId = scenario == "missing-role" ? Guid.NewGuid().ToString() : role.Id,
            RoleTypeId = scenario == "incorrect-type" ? platformId : role.RoleTypeId,
            OrganisationId = scenario == "organisation-context" ? Guid.NewGuid().ToString() : null,
            Menus = [new MenuClaimsRequest { MenuId = scenario == "missing-menu" ? Guid.NewGuid().ToString() : menu.Id,
                Claims = [scenario == "missing-association" ? "missing" : "read"] }]
        };
        observer.Queries.Clear();
        Result<bool> result = await scope.ServiceProvider.GetRequiredService<IRoleClaimService>().UpdateRoleClaims(request);
        int expectedRoleQueries = scenario == "organisation-context" ? 0 : 1;
        Assert.Equal(expectedRoleQueries, observer.Queries.Count(sql => sql.Contains("FROM \"AspNetRoles\"", StringComparison.Ordinal)));
        Assert.Equal(status, result.Status);
        Assert.Equal(message.Replace("{menu}", request.Menus[0].MenuId), result.Error);
        Assert.False(await context.RoleClaims.AnyAsync(x => x.ClaimValue == "read"));
    }


    private sealed class AssignmentQueryObserver : DbCommandInterceptor
    {
        public List<string> Queries { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                Queries.Add(command.CommandText);
            }

            return ValueTask.FromResult(result);
        }
    }


    private static UpdateRoleRequest EditRole(SqliteTestDatabase database, string id, string name = "Renamed", string code = "RENAMED", string type = SeedingConstants.RoleTypes.PlatformCode) =>
        new() { RoleId = id, Name = name, Code = code, RoleTypeId = ReadRoleTypeId(database, type), Description = "Edited" };


    private sealed class RejectRoleCreation : IRoleValidator<ApplicationRole>
    {
        public Task<IdentityResult> ValidateAsync(RoleManager<ApplicationRole> manager, ApplicationRole role) =>
            Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "InvalidRoleName", Description = "The role name failed validation." }));
    }

    [Fact]
    public async Task RoleCacheRetainsHitsAfterFailedWritesAndRefreshesAfterSuccessfulWrites()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database, services => services.AddScoped<IRoleValidator<ApplicationRole>, RejectSecondUpdate>());
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        ICacheService cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        RoleResponse role = (await service.CreateRole(NewRole(database, "Cache probe", "CACHE_PROBE"))).Value!;
        string detailsKey = RoleCacheKeys.GetRole(role.Id);
        string listKey = RoleCacheKeys.GetRoles(new RoleRequest { SearchTerm = role.Name });

        async ValueTask<string> ReadDescription(CancellationToken token) => await context.Roles.Where(x => x.Id == role.Id).Select(x => x.Description).SingleAsync();
        async ValueTask<string> ReadListDescription(CancellationToken token) => Assert.Single((await service.GetRoles(new GetRoleRequest { SearchTerm = role.Name })).Value!.Items!).Description;

        Assert.Equal(string.Empty, await cache.GetOrCreate(detailsKey, ReadDescription, CachePolicies.Roles));
        Assert.Equal(string.Empty, await cache.GetOrCreate(listKey, ReadListDescription, CachePolicies.Roles));

        await context.Roles.Where(x => x.Id == role.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Description, "Changed outside the service"));
        Assert.Equal(ResultStatus.Conflict, (await service.CreateRole(NewRole(database, "Cache probe", "CACHE_PROBE"))).Status);
        Assert.Equal(string.Empty, await cache.GetOrCreate(detailsKey, ReadDescription, CachePolicies.Roles));
        Assert.Equal(string.Empty, await cache.GetOrCreate(listKey, ReadListDescription, CachePolicies.Roles));

        UpdateRoleRequest update = new()
        {
            RoleId = role.Id, Name = role.Name, Code = role.Code, RoleTypeId = role.RoleTypeId, Description = "Committed update"
        };
        Assert.Equal(ResultStatus.ValidationError, (await service.UpdateRole(update)).Status);
        Assert.Equal(string.Empty, await cache.GetOrCreate(detailsKey, ReadDescription, CachePolicies.Roles));
        Assert.Equal(string.Empty, await cache.GetOrCreate(listKey, ReadListDescription, CachePolicies.Roles));

        Assert.Equal(ResultStatus.Success, (await service.UpdateRole(update)).Status);
        Assert.Equal("Committed update", await cache.GetOrCreate(detailsKey, ReadDescription, CachePolicies.Roles));
        Assert.Equal("Committed update", await cache.GetOrCreate(listKey, ReadListDescription, CachePolicies.Roles));
    }

    [Fact]
    public async Task RoleLifecycleValidatesUniquenessAndUsesStableFilteredPagination()
    {
        using SqliteTestDatabase database = new();
        RoleClaimLog log = new();
        await using ServiceProvider provider = CreateProvider(database, services => services.AddSingleton<ILogger<RoleClaimService>>(log));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        Assert.Same(service, scope.ServiceProvider.GetRequiredService<IServiceFactory>().GetService<IRoleClaimService>());

        Assert.Equal(ResultStatus.ValidationError, (await service.CreateRole(
            NewRole(database, "Invalid", "INVALID", "UNKNOWN"))).Status);
        Result<RoleResponse> created = await service.CreateRole(NewRole(database, " Test Alpha ", "test_alpha"));
        Assert.Equal(ResultStatus.Created, created.Status);
        RoleResponse alpha = Assert.IsType<RoleResponse>(created.Value);
        Assert.Equal("TEST_ALPHA", alpha.Code);
        Assert.False(alpha.IsSystemDefined);
        Assert.Equal("Test Alpha", Assert.Single((await service.GetRoles()).Value!, x => x.Id == alpha.Id).Name);
        Assert.Equal(ResultStatus.Conflict, (await service.CreateRole(NewRole(database, "TEST ALPHA", "OTHER"))).Status);
        Assert.Equal(ResultStatus.Conflict, (await service.CreateRole(NewRole(database, "Other", "test_alpha"))).Status);

        RoleResponse beta = (await service.CreateRole(NewRole(database, "Test Beta", "TEST_BETA"))).Value!;
        await service.CreateRole(NewRole(database, "Test Organisation", "TEST_ORG", SeedingConstants.RoleTypes.OrganisationCode));
        Assert.Equal(ResultStatus.Success, (await service.ToggleRole(new RoleIdRequest { RoleId = beta.Id })).Status);

        GetRoleRequest filter = new() { SearchTerm = " Test ", Active = true, RoleTypeId = ReadRoleTypeId(database, SeedingConstants.RoleTypes.PlatformCode), PageSize = 1 };
        Assert.Equal(nameof(ApplicationRole.Name), filter.OrderBy);
        PagedResponse<RoleResponse> first = (await service.GetRoles(filter)).Value!;
        Assert.Equal(alpha.Id, Assert.Single(first.Items!).Id);
        Assert.Equal(1, first.MetaData!.TotalCount);
        Assert.Equal(1, first.MetaData.CurrentPage);
        Assert.Equal(1, first.MetaData.PageSize);
        Assert.Equal(1, first.MetaData.TotalPages);

        filter.Active = null;
        PagedResponse<RoleResponse> all = (await service.GetRoles(filter)).Value!;
        Assert.Equal(2, all.MetaData!.TotalCount);
        filter.Active = false;
        PagedResponse<RoleResponse> deactivated = (await service.GetRoles(filter)).Value!;
        RoleResponse inactive = Assert.Single(deactivated.Items!);
        Assert.Equal(beta.Id, inactive.Id);
        Assert.False(inactive.Active);
        Assert.Equal(SeedingConstants.RoleTypes.PlatformCode, inactive.RoleTypeCode);

        Assert.Equal(ResultStatus.Success, (await service.ToggleRole(new RoleIdRequest { RoleId = beta.Id })).Status);
        filter.Active = true;
        filter.PageNumber = 2;
        PagedResponse<RoleResponse> second = (await service.GetRoles(filter)).Value!;
        Assert.Equal(beta.Id, Assert.Single(second.Items!).Id);
        Assert.Equal(2, second.MetaData!.CurrentPage);
        Assert.Equal(2, second.MetaData.TotalCount);
        Assert.Equal(2, second.MetaData.TotalPages);

        PagedResponse<RoleResponse> empty = (await service.GetRoles(new GetRoleRequest { SearchTerm = "no matching role" })).Value!;
        Assert.Empty(empty.Items!);
        Assert.Equal(0, empty.MetaData!.TotalCount);
        Assert.Equal(0, empty.MetaData.TotalPages);

        Result<RoleResponse> updated = await service.UpdateRole(new UpdateRoleRequest
        {
            RoleId = alpha.Id, Name = "Renamed", Code = "test_renamed", Description = "Updated", RoleTypeId = ReadRoleTypeId(database, SeedingConstants.RoleTypes.PlatformCode)
        });
        Assert.Equal("TEST_RENAMED", updated.Value!.Code);
        Assert.Equal(alpha.Id, updated.Value.Id);
        Assert.Equal("Updated", updated.Value.Description);
        Assert.True(updated.Value.Active);
        scope.ServiceProvider.GetRequiredService<IMapper>().ConfigurationProvider.AssertConfigurationIsValid();
        Assert.Equal(ResultStatus.Success, (await service.DeleteRole(new RoleIdRequest { RoleId = alpha.Id })).Status);
        Assert.DoesNotContain((await service.GetRoles()).Value!, x => x.Id == alpha.Id);

        Assert.Contains(log.Events, x => x.Level == LogLevel.Information && x.Message.StartsWith("Role creation requested", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EqualDisplayNamesUseRoleIdToStabilisePageBoundaries()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        long typeId = await context.RoleTypes.Where(type => type.Code == SeedingConstants.RoleTypes.PlatformCode)
            .Select(type => type.Id).SingleAsync();
        const string firstId = "00000000-0000-0000-0000-000000000001";
        const string secondId = "00000000-0000-0000-0000-000000000002";
        context.Roles.AddRange(
            new ApplicationRole { Id = secondId, Name = "Equal display name", NormalizedName = "EQUAL DISPLAY NAME A", Code = "SORT_A", RoleTypeId = typeId },
            new ApplicationRole { Id = firstId, Name = "Equal display name", NormalizedName = "EQUAL DISPLAY NAME B", Code = "SORT_B", RoleTypeId = typeId });
        await context.SaveChangesAsync();

        GetRoleRequest request = new() { SearchTerm = "Equal display name", PageSize = 1 };
        Assert.Equal(firstId, Assert.Single((await service.GetRoles(request)).Value!.Items!).Id);
        request.PageNumber = 2;
        Assert.Equal(secondId, Assert.Single((await service.GetRoles(request)).Value!.Items!).Id);
        request.PageNumber = 1;
        request.OrderBy = " code ";
        Assert.Equal(secondId, Assert.Single((await service.GetRoles(request)).Value!.Items!).Id);
    }

    [Fact]
    public async Task RoleReplacementProtectsFoundationRolesAndRejectsInconsistentAssignments()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser staff = await CreateUserAsync(context, users, "staff-test", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser admin = await CreateUserAsync(context, users, "admin-test", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser customer = await CreateUserAsync(context, users, "customer-test", SeedingConstants.UserTypes.CustomerCode);
        string superAdmin = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.SuperAdminCode).Select(x => x.Id).SingleAsync();
        string support = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.SupportCode).Select(x => x.Id).SingleAsync();
        string owner = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.OwnerCode).Select(x => x.Id).SingleAsync();
        string member = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.MemberCode).Select(x => x.Id).SingleAsync();
        RoleResponse custom = (await service.CreateRole(NewRole(database, "Platform reader", "READER"))).Value!;

        Assert.Equal(ResultStatus.Conflict, (await service.RemoveUserFromRole(Replacement(staff.Id, support, custom.Id))).Status);
        Assert.False(await context.UserRoles.AnyAsync(x => x.UserId == staff.Id));
        await AddPlatformAssignment(context, staff, support);
        await AddPlatformAssignment(context, admin, superAdmin);

        RoleIdRequest protectedRole = new() { RoleId = superAdmin };
        Assert.Equal(ResultStatus.Forbidden, (await service.UpdateRole(new UpdateRoleRequest
        {
            RoleId = superAdmin, Name = "Renamed", Code = SeedingConstants.Roles.SuperAdminCode, RoleTypeId = ReadRoleTypeId(database, SeedingConstants.RoleTypes.PlatformCode)
        })).Status);
        Assert.Equal(ResultStatus.Forbidden, (await service.ToggleRole(protectedRole)).Status);
        Assert.Equal(ResultStatus.Forbidden, (await service.DeleteRole(protectedRole)).Status);
        Assert.True((await service.RemoveUserFromRole(Replacement(admin.Id, superAdmin, superAdmin))).Value);
        Assert.Equal(ResultStatus.ValidationError, (await service.RemoveUserFromRole(Replacement(staff.Id, support, owner))).Status);
        Assert.Equal(ResultStatus.NotFound, (await service.RemoveUserFromRole(Replacement(staff.Id, support, Guid.NewGuid().ToString()))).Status);
        Assert.Equal(ResultStatus.Conflict, (await service.RemoveUserFromRole(Replacement(customer.Id, support, custom.Id))).Status);
        Assert.False(await context.UserRoles.AnyAsync(x => x.UserId == customer.Id));

        Organisation organisation = new() { Name = "Protected ownership" };
        OrganisationMembership membership = new() { UserId = customer.Id, Organisation = organisation };
        context.UserRoles.Add(new ApplicationUserRole { UserId = customer.Id, RoleId = owner, OrganisationMembership = membership });
        await context.SaveChangesAsync();
        RemoveUserFromRoleRequest ownerReplacement = Replacement(customer.Id, owner, member);
        ownerReplacement.OrganisationId = organisation.Id;
        Assert.Equal(ResultStatus.Conflict, (await service.RemoveUserFromRole(ownerReplacement)).Status);
        Assert.Equal(owner, await context.UserRoles.Where(x => x.OrganisationMembershipId == membership.Id).Select(x => x.RoleId).SingleAsync());

        RoleIdRequest customRole = new() { RoleId = custom.Id };
        Assert.True((await service.ToggleRole(customRole)).IsSuccess);
        Assert.Equal(ResultStatus.Conflict, (await service.RemoveUserFromRole(Replacement(staff.Id, support, custom.Id))).Status);
        Assert.True((await service.ToggleRole(customRole)).IsSuccess);
        Assert.True((await service.RemoveUserFromRole(Replacement(staff.Id, support, custom.Id))).Value);
        Assert.True((await service.RemoveUserFromRole(Replacement(staff.Id, support, custom.Id))).Value);
        Assert.Equal(custom.Id, (await service.GetRoleByUserId(new UserRequest { UserId = staff.Id })).Value!.Id);
        Assert.Equal(custom.Id, await context.UserRoles.Where(x => x.UserId == staff.Id).Select(x => x.RoleId).SingleAsync());
        Assert.Equal(ResultStatus.Conflict, (await service.ToggleRole(customRole)).Status);
        Assert.Equal(ResultStatus.Conflict, (await service.DeleteRole(customRole)).Status);

        await Assert.ThrowsAsync<DbUpdateException>(() => AddPlatformAssignment(context, staff, support));
        context.ChangeTracker.Clear();
        Assert.Equal(custom.Id, (await service.GetRoleByUserId(new UserRequest { UserId = staff.Id })).Value!.Id);
        Assert.Equal(1, await context.UserRoles.CountAsync(x => x.UserId == staff.Id));
    }

    [Fact]
    public async Task FailedRoleReplacementRollsBackTheRemovalAndAudit()
    {
        using SqliteTestDatabase database = new();
        string userId;
        string originalRoleId;
        string newRoleId;
        int auditCount;
        await using (ServiceProvider provider = CreateProvider(database))
        {
            await using AsyncServiceScope scope = provider.CreateAsyncScope();
            NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
            UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            ApplicationUser user = await CreateUserAsync(context, users, "rollback-user", SeedingConstants.UserTypes.StaffCode);
            string supportId = await context.Roles.Where(x => x.Code == SeedingConstants.Roles.SupportCode).Select(x => x.Id).SingleAsync();
            await AddPlatformAssignment(context, user, supportId);
            userId = user.Id;
            originalRoleId = await context.UserRoles.Where(link => link.UserId == userId).Select(link => link.RoleId).SingleAsync();
            IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
            newRoleId = (await service.CreateRole(NewRole(database, "Alternate", "ALTERNATE"))).Value!.Id;
            auditCount = await context.AuditTrails.CountAsync();
            await context.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectReplacementAudit BEFORE UPDATE OF RoleId ON AspNetUserRoles BEGIN SELECT RAISE(ABORT, 'Test replacement rejected'); END;");
        }

        await using ServiceProvider rejecting = CreateProvider(database);
        await using AsyncServiceScope rejectedScope = rejecting.CreateAsyncScope();
        IRoleClaimService roleClaims = rejectedScope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        Result<bool> failure = await roleClaims.RemoveUserFromRole(Replacement(userId, originalRoleId, newRoleId));

        Assert.Equal(ResultStatus.ValidationError, failure.Status);
        Assert.Equal("Role replacement failed.", failure.Error);
        NexoraDbContext reader = rejectedScope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        Assert.Equal(originalRoleId, await reader.UserRoles.Where(link => link.UserId == userId).Select(link => link.RoleId).SingleAsync());
        Assert.Equal(auditCount, await reader.AuditTrails.CountAsync());
    }

    [Fact]
    public async Task BulkClaimsRejectSelectionsMissingFromTheRequestedMenu()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        RoleResponse role = (await service.CreateRole(NewRole(database, "Catalogue reader", "CATALOGUE_READER"))).Value!;
        (Menu alpha, _) = await AddPermissionMenus(context);
        string reserved = SeedingConstants.Administration.PermissionCodes[0];
        string[] disallowed = ["public", "unsecured", "unmarked", "retired"];
        await AddPermissionsAsync(context, [.. disallowed, reserved]);
        context.MenuClaims.Add(new MenuClaim { MenuId = alpha.Id, RoleTypeId = role.RoleTypeId, ClaimValue = reserved });
        await context.SaveChangesAsync();

        List<PermissionResponse> catalogue = (await service.GetPermissions(new GetPermissionRequest())).Value!;
        Assert.Contains(catalogue, x => x.ClaimValue == reserved);
        Assert.All(disallowed, code => Assert.Contains(catalogue, x => x.ClaimValue == code));
        UpdateRoleClaimsRequest request = new() { RoleId = role.Id, RoleTypeId = role.RoleTypeId, Menus = [SelectMenu(alpha, "reports-read", reserved)] };
        foreach (string code in disallowed)
        {
            request.Menus = [SelectMenu(alpha, "reports-read", code)];
            Result<bool> unsupported = await service.UpdateRoleClaims(request);
            Assert.Equal(ResultStatus.ValidationError, unsupported.Status);
            Assert.Equal($"The claim '{code}' is not associated with menu '{alpha.Id}' for the specified role type.", unsupported.Error);
        }

        Assert.Empty(await context.RoleClaims.Where(x => x.RoleId == role.Id).ToListAsync());

        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser user = await CreateUserAsync(context, users, "restricted-claims", SeedingConstants.UserTypes.StaffCode);
        await AddPlatformAssignment(context, user, role.Id);
        MenuClaimRequest unsupportedSelection = SelectUserMenu(alpha, disallowed[0]);
        Assert.Equal(ResultStatus.ValidationError, (await service.UpdateUserClaims(new UpdateClaimsRequest { UserId = user.Id, Menus = [unsupportedSelection] })).Status);
        Assert.Empty(await context.UserClaims.Where(x => x.UserId == user.Id).ToListAsync());
    }

    [Fact]
    public async Task MenuSelectionsAndExclusionsApplyOnlyToTheRequestedUserAndMenu()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        RoleResponse role = (await service.CreateRole(NewRole(database, "Menu reader", "MENU_READER"))).Value!;
        ApplicationUser first = await CreateUserAsync(context, users, "menu-first", SeedingConstants.UserTypes.StaffCode);
        ApplicationUser second = await CreateUserAsync(context, users, "menu-second", SeedingConstants.UserTypes.StaffCode);
        await AddPlatformAssignment(context, first, role.Id);
        await AddPlatformAssignment(context, second, role.Id);
        (Menu alpha, Menu beta) = await AddPermissionMenus(context);

        UpdateRoleClaimsRequest roleSelection = new() { RoleId = role.Id, RoleTypeId = role.RoleTypeId, Menus = [SelectMenu(alpha, "reports-read"), SelectMenu(beta, "reports-read")] };
        Assert.True((await service.UpdateRoleClaims(roleSelection)).Value);
        Assert.Equal(2, (await service.GetRoleClaims(new RoleIdRequest { RoleId = role.Id })).Value!.Count);
        Assert.Equal(2, await context.RoleClaims.CountAsync(x => x.RoleId == role.Id));

        UserRequest firstRequest = new() { UserId = first.Id };
        UserRequest secondRequest = new() { UserId = second.Id };
        string? userStamp = first.ConcurrencyStamp;
        UpdateClaimsRequest selection = new() { UserId = first.Id, Menus = [SelectUserMenu(alpha, "reports-export"), SelectUserMenu(beta, "reports-read")] };
        Assert.True((await service.UpdateUserClaims(selection)).IsSuccess);
        Assert.True((await service.UpdateUserClaims(selection)).IsSuccess);
        Assert.Equal(userStamp, await context.Users.Where(x => x.Id == first.Id).Select(x => x.ConcurrencyStamp).SingleAsync());

        ApplicationUserClaim direct = await context.UserClaims.SingleAsync(x => x.UserId == first.Id);
        Assert.Equal((alpha.Id, "reports-export"), (direct.MenuId, direct.ClaimValue));
        Assert.False(await context.UserClaimBlacklist.AnyAsync(x => x.UserId == first.Id));

        List<AllUserMenuClaimsResponse> firstMenus = (await service.GetAllClaims(firstRequest)).Value!;
        Assert.False(Assert.Single(firstMenus.Single(x => x.MenuId == alpha.Id).Claims, x => x.Claim == "reports-read").BlackListed);
        Assert.False(Assert.Single(firstMenus.Single(x => x.MenuId == beta.Id).Claims).BlackListed);
        List<AllUserMenuClaimsResponse> otherMenus = (await service.GetAllClaims(secondRequest)).Value!;
        Assert.Equal(2, otherMenus.Count);
        Assert.All(otherMenus, x => Assert.All(x.Claims, claim => Assert.False(claim.BlackListed)));
        Assert.Empty(await context.UserClaims.Where(x => x.UserId == second.Id).ToListAsync());

        UserClaimBlacklist global = new() { UserId = first.Id, Claim = "REPORTS-READ" };
        context.UserClaimBlacklist.Add(global);
        await context.SaveChangesAsync();
        firstMenus = (await service.GetAllClaims(firstRequest)).Value!;
        Assert.All(firstMenus.SelectMany(x => x.Claims).Where(x => x.Claim == "reports-read"), x => Assert.True(x.BlackListed));
        context.UserClaimBlacklist.Remove(global);
        await context.SaveChangesAsync();

        selection.Menus = [SelectUserMenu(beta, "reports-export")];
        Assert.Equal(ResultStatus.ValidationError, (await service.UpdateUserClaims(selection)).Status);
        Assert.Equal(direct.Id, await context.UserClaims.Where(x => x.UserId == first.Id).Select(x => x.Id).SingleAsync());
        selection.Menus = [SelectUserMenu(alpha, "reports-read"), SelectUserMenu(beta, "reports-read")];
        Assert.True((await service.UpdateUserClaims(selection)).IsSuccess);
        Assert.Empty(await context.UserClaims.Where(x => x.UserId == first.Id).ToListAsync());
        Assert.Empty(await context.UserClaimBlacklist.Where(x => x.UserId == first.Id).ToListAsync());
        Assert.Equal(2, await context.RoleClaims.CountAsync(x => x.RoleId == role.Id));

        await context.Menus.Where(x => x.Id == alpha.Id || x.Id == beta.Id).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Active, false));
        Assert.Empty((await service.GetAllClaims(firstRequest)).Value!);
    }

    [Fact]
    public async Task BulkPermissionWritesRollBackClaimsAndExclusionsWhenCommitFails()
    {
        using SqliteTestDatabase database = new();
        RoleResponse role;
        string userId;
        Menu alpha;
        Menu beta;
        await using (ServiceProvider provider = CreateProvider(database))
        {
            await using AsyncServiceScope scope = provider.CreateAsyncScope();
            NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
            IRoleClaimService service = scope.ServiceProvider.GetRequiredService<IRoleClaimService>();
            UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            role = (await service.CreateRole(NewRole(database, "Rollback menus", "ROLLBACK_MENUS"))).Value!;
            ApplicationUser user = await CreateUserAsync(context, users, "menu-rollback", SeedingConstants.UserTypes.StaffCode);
            await AddPlatformAssignment(context, user, role.Id);
            userId = user.Id;
            (alpha, beta) = await AddPermissionMenus(context);
            Assert.True((await service.UpdateRoleClaims(new UpdateRoleClaimsRequest
            {
                RoleId = role.Id, RoleTypeId = role.RoleTypeId, Menus = [SelectMenu(alpha, "reports-read"), SelectMenu(beta, "reports-read")]
            })).Value);
        }

        await using ServiceProvider failing = CreateProvider(database, services =>
            services.AddScoped<NexoraDbContext>(_ => database.CreateContext(interceptors: [new RejectPermissionCommit()])));
        await using AsyncServiceScope failingScope = failing.CreateAsyncScope();
        IRoleClaimService failingService = failingScope.ServiceProvider.GetRequiredService<IRoleClaimService>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => failingService.UpdateRoleClaims(new UpdateRoleClaimsRequest
        {
            RoleId = role.Id, RoleTypeId = role.RoleTypeId, Menus = [SelectMenu(alpha, "reports-export")]
        }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failingService.UpdateUserClaims(new UpdateClaimsRequest
        {
            UserId = userId, Menus = [SelectUserMenu(alpha, "reports-export")]
        }));

        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(new[] { alpha.Id, beta.Id }.Order(), (await reader.RoleClaims.Where(x => x.RoleId == role.Id && x.ClaimValue == "reports-read").Select(x => x.MenuId).ToListAsync()).Order());
        Assert.Equal(2, await reader.RoleClaims.CountAsync(x => x.RoleId == role.Id));
        Assert.Empty(await reader.UserClaims.Where(x => x.UserId == userId).ToListAsync());
        Assert.Empty(await reader.UserClaimBlacklist.Where(x => x.UserId == userId).ToListAsync());
    }


    [Fact]
    public async Task BlacklistScopeRequiresAnOrganisationOrAnIndividualUser()
    {
        using SqliteTestDatabase database = new();
        await using ServiceProvider provider = CreateProvider(database);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        (Menu alpha, _) = await AddPermissionMenus(context);

        foreach (string? menuId in new string?[] { null, alpha.Id })
        {
            await using NexoraDbContext invalidScope = database.CreateContext();
            invalidScope.UserClaimBlacklist.Add(new UserClaimBlacklist { Claim = "reports-read", MenuId = menuId });
            await Assert.ThrowsAsync<DbUpdateException>(() => invalidScope.SaveChangesAsync());
        }
        Assert.False(await context.UserClaimBlacklist.AnyAsync());
    }

    [Fact]
    public async Task RoleClaimValidatorAcceptsRepeatedSelectionsAndBlacklistValidatorRejectsInvalidInput()
    {
        UpdateRoleClaimsRequestValidator roles = new();
        string menuId = Guid.NewGuid().ToString();
        Assert.True((await roles.ValidateAsync(new UpdateRoleClaimsRequest
        {
            RoleId = Guid.NewGuid().ToString(),
            RoleTypeId = 1,
            Menus = [new MenuClaimsRequest { MenuId = menuId, Claims = ["reports-read", " REPORTS-READ "] }, new MenuClaimsRequest { MenuId = menuId }]
        })).IsValid);

        UpdateUserClaimsRequestValidator users = new();
        Assert.False((await users.ValidateAsync(new UpdateUserClaimsRequest
        {
            UserId = Guid.NewGuid().ToString(), Menus = [new UserMenuClaims { MenuId = menuId }, new UserMenuClaims { MenuId = menuId }]
        })).IsValid);

        Assert.False((await users.ValidateAsync(new UpdateUserClaimsRequest
        {
            UserId = Guid.NewGuid().ToString(), Menus = [new UserMenuClaims { MenuId = menuId, Claims = [new UserMenuClaim { Claim = "reports-read" }] }]
        })).IsValid);

        Assert.False((await users.ValidateAsync(new UpdateUserClaimsRequest
        {
            UserId = Guid.NewGuid().ToString(), Menus = [new UserMenuClaims { MenuId = menuId }]
        })).IsValid);
        Assert.True((await users.ValidateAsync(new UpdateUserClaimsRequest
        {
            UserId = Guid.NewGuid().ToString(), Menus = [new UserMenuClaims { MenuId = menuId, Claims = [] }]
        })).IsValid);

    }

    private static async Task<(Menu Alpha, Menu Beta)> AddPermissionMenus(NexoraDbContext context)
    {
        long platformId = await context.RoleTypes.Where(x => x.Code == SeedingConstants.RoleTypes.PlatformCode).Select(x => x.Id).SingleAsync();
        Menu alpha = new() { Name = "Alpha" };
        Menu beta = new() { Name = "Beta" };
        context.Menus.AddRange(alpha, beta);
        context.MenuClaims.AddRange(
            new MenuClaim { MenuId = alpha.Id, RoleTypeId = platformId, ClaimValue = "reports-read" },
            new MenuClaim { MenuId = beta.Id, RoleTypeId = platformId, ClaimValue = "reports-read" },
            new MenuClaim { MenuId = alpha.Id, RoleTypeId = platformId, ClaimValue = "reports-export" });
        await context.SaveChangesAsync();
        return (alpha, beta);
    }

    private static MenuClaimsRequest SelectMenu(Menu menu, params string[] claims) => new() { MenuId = menu.Id, Claims = [.. claims] };

    private static MenuClaimRequest SelectUserMenu(Menu menu, params string[] claims) => new() { MenuId = menu.Id, Claims = [.. claims] };

    private sealed class RejectPermissionCommit : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
            => ValueTask.FromException<InterceptionResult>(new InvalidOperationException("Permission commit rejected."));
    }

    private static ServiceProvider CreateProvider(SqliteTestDatabase database, Action<IServiceCollection>? configure = null)
    {
        using NexoraDbContext setup = database.CreateContext();
        const string callerName = "role-service-test-caller";
        ApplicationUser? caller = setup.Users.SingleOrDefault(x => x.UserName == callerName);
        if (caller is null)
        {
            long staffTypeId = setup.UserTypes.Where(x => x.Code == SeedingConstants.UserTypes.StaffCode).Select(x => x.Id).Single();
            caller = new ApplicationUser { UserName = callerName, UserTypeId = staffTypeId };
            setup.Users.Add(caller);
            setup.SaveChanges();
        }

        IConfiguration configuration = new ConfigurationBuilder().Build();
        IServiceCollection services = new ServiceCollection().AddSingleton(configuration).AddLogging().AddNexoraData()
            .AddSharedServices(configuration).AddApplicationCaching(configuration).AddScoped<NexoraDbContext>(_ => database.CreateContext())
            .AddSingleton<IHttpContextAccessor>(new AuthenticatedTestRequest(caller));
        configure?.Invoke(services);
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static CreateRoleRequest NewRole(SqliteTestDatabase database, string name, string code, string roleType = SeedingConstants.RoleTypes.PlatformCode) =>
        NewRole(name, code, ReadRoleTypeId(database, roleType));

    private static CreateRoleRequest NewRole(string name, string code, long roleTypeId = 42) =>
        new() { Name = name, Code = code, RoleTypeId = roleTypeId };

    private static long ReadRoleTypeId(SqliteTestDatabase database, string code)
    {
        using NexoraDbContext reader = database.CreateContext();
        return reader.RoleTypes.Where(x => x.Code == code.Trim().ToUpperInvariant()).Select(x => (long?)x.Id).SingleOrDefault() ?? long.MaxValue;
    }


    private static RemoveUserFromRoleRequest Replacement(string userId, string roleId, string newRoleId) => new() { UserId = userId, RoleId = roleId, NewRoleId = newRoleId };

    private static async Task AddPlatformAssignment(NexoraDbContext context, ApplicationUser user, string roleId)
    {
        context.UserRoles.Add(new ApplicationUserRole { UserId = user.Id, RoleId = roleId });
        await context.SaveChangesAsync();
    }

    private static async Task<ApplicationUser> CreateUserAsync(NexoraDbContext context, UserManager<ApplicationUser> users, string name, string type)
    {
        ApplicationUser user = new()
        {
            UserName = name, Email = name + "@example.invalid",
            UserTypeId = await context.UserTypes.Where(value => value.Code == type).Select(value => value.Id).SingleAsync()
        };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        return user;
    }

    private static async Task AddPermissionsAsync(NexoraDbContext context, params string[] codes)
    {
        long platformId = await context.RoleTypes.Where(type => type.Code == SeedingConstants.RoleTypes.PlatformCode)
            .Select(type => type.Id).SingleAsync();
        Menu catalogue = new() { Name = "Permission catalogue" };
        context.MenuClaims.AddRange(codes.Select(code => new MenuClaim { Menu = catalogue, ClaimValue = code, RoleTypeId = platformId }));
        await context.SaveChangesAsync();
    }

    private sealed class RoleClaimLog : ILogger<RoleClaimService>
    {
        internal List<(LogLevel Level, string Message)> Events { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Assert.Null(exception);
            Events.Add((logLevel, formatter(state, exception)));
        }
    }

    private sealed class RejectSecondUpdate : IRoleValidator<ApplicationRole>
    {
        private int _calls;

        public Task<IdentityResult> ValidateAsync(RoleManager<ApplicationRole> manager, ApplicationRole role) =>
            Task.FromResult(++_calls == 2 ? IdentityResult.Failed(
                new IdentityError { Code = nameof(IdentityErrorDescriber.InvalidRoleName), Description = "raw validator text" })
                : IdentityResult.Success);
    }
}
