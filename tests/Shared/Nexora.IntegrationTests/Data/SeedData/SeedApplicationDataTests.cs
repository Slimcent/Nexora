using Microsoft.EntityFrameworkCore;
using Nexora.Data.Context;
using Nexora.Data.SeedData;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Configurations;
using Nexora.Models.Constants;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Extensions;
using Xunit;

namespace Nexora.IntegrationTests.Data.SeedData;

public class SeedApplicationDataTests
{
    [Fact]
    public void ValidationReportsMissingDefinitionsDuplicatesAndInvalidRoleScopesTogether()
    {
        Seed definitions = new()
        {
            AuditOutcomes = [],
            Genders = [(SeedingConstants.Genders.MaleCode, ""), ("male", "Male")],
            RoleTypes = [("PLATFORM", "Platform"), ("PLATFORM", "Platform")],
            Roles = [(SeedingConstants.Roles.SuperAdminCode, "super-admin", "Platform administrator", "UNKNOWN"),
                ("super_admin", "super-admin", "", "UNKNOWN")]
        };

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
            definitions.Validate());

        Assert.Contains("AuditOutcomes must include Success", error.Message);
        Assert.Contains("RoleTypes codes must be nonempty, unique", error.Message);
        Assert.Contains("Role names must be nonempty, unique", error.Message);
        Assert.Contains("Role codes must be nonempty, globally unique", error.Message);
        Assert.Contains("Gender codes must be nonempty, unique", error.Message);
        Assert.Contains("Gender names must contain", error.Message);
        Assert.Contains("Genders must include Female", error.Message);
        Assert.Contains("Each role must reference a defined role type", error.Message);
        Assert.Contains("Roles must include member", error.Message);
    }

    [Fact]
    public async Task RoleTypeCacheResolvesGeneratedKeysAndRejectsConflictingTrackedCodes()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        SeedBatch batch = new(context);
        await batch.ReadRoleTypes(CancellationToken.None);

        RoleType type = new() { Code = "TEST_BATCH_TYPE", Name = "Batch type" };
        context.RoleTypes.Add(type);
        (long? id, RoleType? tracked) = (await batch.ReadRoleTypes(CancellationToken.None))[type.Code];
        Assert.Null(id);
        Assert.Same(type, tracked);

        await batch.SaveChangesAsync(CancellationToken.None);
        context.Entry(type).State = EntityState.Detached;
        (id, tracked) = (await batch.ReadRoleTypes(CancellationToken.None))[type.Code];
        Assert.True(type.Id > 0);
        Assert.Equal(type.Id, id);
        Assert.Null(tracked);

        context.RoleTypes.Add(new RoleType { Code = "test_batch_type", Name = "Conflicting type" });
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => batch.ReadRoleTypes(CancellationToken.None));
        Assert.Contains("Conflicting RoleType records use the lookup code 'test_batch_type'", error.Message);
    }


    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepairsEmptyAndPartialCataloguesAndCanRunTwice(bool empty)
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();

        if (empty)
        {
            await context.Roles.ExecuteDeleteAsync();
            await context.UserTypes.ExecuteDeleteAsync();
            await context.RoleTypes.ExecuteDeleteAsync();
            await context.AuditOutcomes.ExecuteDeleteAsync();
            await context.QrCodeTypes.ExecuteDeleteAsync();
            await context.SubscriptionStatuses.ExecuteDeleteAsync();
            await context.InvoiceStatuses.ExecuteDeleteAsync();
            await context.PaymentStatuses.ExecuteDeleteAsync();
        }
        else
        {
            await context.Roles.Where(role => role.Code == SeedingConstants.Roles.MemberCode).ExecuteDeleteAsync();
            await context.Roles.Where(role => role.Code == SeedingConstants.Roles.SupportCode)
                .ExecuteUpdateAsync(setters => setters.SetProperty(role => role.Description, "Existing description"));
            await context.AuditOutcomes.Where(outcome => outcome.Code == SeedingConstants.AuditOutcomes.SuccessCode).ExecuteDeleteAsync();
            await context.QrCodeTypes.Where(type => type.Code == SeedingConstants.QrCodeTypes.DynamicCode).ExecuteDeleteAsync();
        }

        await SeedApplicationData.EnsurePopulated(context);
        await SeedApplicationData.EnsurePopulated(context);

        Seed expected = Seed.Foundation;
        Assert.Equal(SeedApplicationData.Operations.Count, await context.SeedHistory.CountAsync());
        Assert.Equal(expected.UserTypes.Count, await context.UserTypes.CountAsync());
        Assert.Equal(expected.RoleTypes.Count, await context.RoleTypes.CountAsync());
        Assert.Equal(expected.Roles.Count, await context.Roles.CountAsync());
        Assert.Equal(expected.Genders.Count, await context.Genders.CountAsync());
        Assert.Equal(expected.AuditOutcomes.Count, await context.AuditOutcomes.CountAsync());
        Assert.Equal(expected.QrCodeTypes.Count, await context.QrCodeTypes.CountAsync());
        Assert.Equal(expected.SubscriptionStatuses.Count, await context.SubscriptionStatuses.CountAsync());
        Assert.Equal(expected.InvoiceStatuses.Count, await context.InvoiceStatuses.CountAsync());
        Assert.Equal(expected.PaymentStatuses.Count, await context.PaymentStatuses.CountAsync());
        Assert.False(await context.Users.AnyAsync());
        Assert.Equal(empty ? expected.Roles.Count : 1,
            await context.AuditTrails.CountAsync(audit => audit.EntityType == nameof(ApplicationRole)));
        ApplicationRole member = await context.Roles.Include(role => role.RoleType).SingleAsync(role => role.Code == SeedingConstants.Roles.MemberCode);
        Assert.Equal("MEMBER", member.NormalizedName);
        Assert.Equal("Organisation", member.RoleType.Name);
        Assert.True(await context.AuditOutcomes.AnyAsync(outcome => outcome.Name == AppConstants.Auditing.SuccessOutcome));
        if (!empty)
        {
            Assert.Equal("Existing description", await context.Roles.Where(role => role.Code == SeedingConstants.Roles.SupportCode)
                .Select(role => role.Description).SingleAsync());
        }
    }

    [Fact]
    public async Task RepeatedSeedingPreservesExistingRoleAndGenderIdsByCode()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await context.Roles.ExecuteDeleteAsync();
        await context.RoleTypes.ExecuteDeleteAsync();
        RoleType organisation = new() { Id = 84, Code = SeedingConstants.RoleTypes.OrganisationCode, Name = "Existing role type" };
        ApplicationRole role = new()
        {
            Code = SeedingConstants.Roles.MemberCode,
            Name = "Existing member",
            NormalizedName = "EXISTING MEMBER",
            Description = "Existing description",
            IsSystemDefined = true,
            RoleType = organisation
        };
        Gender gender = new() { Id = 42, Code = SeedingConstants.Genders.MaleCode, Name = "Existing display name" };
        context.AddRange(role, gender);
        await context.SaveChangesAsync();

        await SeedApplicationData.EnsurePopulated(context);
        await SeedApplicationData.EnsurePopulated(context);

        Assert.Equal(Seed.Foundation.Roles.Count, await context.Roles.CountAsync());
        Assert.Equal(Seed.Foundation.Genders.Count, await context.Genders.CountAsync());
        Assert.Equal(role.Id, await context.Roles.Where(entry => entry.Code == role.Code).Select(entry => entry.Id).SingleAsync());
        Assert.Equal(organisation.Id, await context.Roles.Where(entry => entry.Code == SeedingConstants.Roles.OwnerCode)
            .Select(entry => entry.RoleTypeId).SingleAsync());
        Assert.Equal(gender.Id, await context.Genders.Where(entry => entry.Code == gender.Code).Select(entry => entry.Id).SingleAsync());
        Gender female = await context.Genders.SingleAsync(entry => entry.Code == SeedingConstants.Genders.FemaleCode);
        Assert.True(female.Id > gender.Id);
    }

    [Fact]
    public async Task RunsOnlyPendingOperationsAndVersions()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        SeedOperation gender = SeedApplicationData.Operations.Single(operation => operation.Key == SeedingConstants.Operations.GenderV1);
        SeedOperation roleType = SeedApplicationData.Operations.Single(operation => operation.Key == SeedingConstants.Operations.RoleTypeV1);
        (string Code, int Version) genderV2 = (gender.Key.Code, 2);
        SeedOperation payment = new(SeedingConstants.Operations.PaymentStatusV1, SeedPaymentStatusData.SeedPaymentStatuses);
        await SeedApplicationData.EnsurePopulated(context, Seed.Foundation, [gender, roleType, payment], CancellationToken.None);
        await context.PaymentStatuses.Where(status => status.Code == SeedingConstants.PaymentStatuses.FailedCode).ExecuteDeleteAsync();

        SeedOperation additionalPayment = new((payment.Key.Code, 2), SeedPaymentStatusData.SeedPaymentStatuses, payment.Key);
        SeedOperation additionalGender = new(genderV2, (db, _, token) =>
            SeedGenderData.SeedGenders(db, new Seed { Genders = [("TEST_ADDITIONAL", "Additional test value")] }, token), gender.Key);
        SeedOperation[] updated =
        [
            new(gender.Key, UnexpectedExecution),
            new(roleType.Key, UnexpectedExecution),
            new(payment.Key, UnexpectedExecution),
            additionalPayment,
            additionalGender
        ];

        await SeedApplicationData.EnsurePopulated(context, Seed.Foundation, updated, CancellationToken.None);

        ReadCommandObserver observer = new();
        await using NexoraDbContext restarted = database.CreateContext(interceptors: [observer]);
        await SeedApplicationData.EnsurePopulated(restarted, Seed.Foundation, updated, CancellationToken.None);
        Assert.Equal(1, observer.Reads);
        Assert.Equal(5, await restarted.SeedHistory.CountAsync());
        Assert.True(await restarted.PaymentStatuses.AnyAsync(status => status.Code == SeedingConstants.PaymentStatuses.FailedCode));
        Assert.Equal(3, await restarted.Genders.CountAsync());
    }

    [Theory]
    [InlineData(0, "Duplicate seed operation")]
    [InlineData(1, "missing or out-of-order dependency")]
    [InlineData(2, "duplicate dependencies")]
    public async Task RejectsInvalidRegistriesBeforeWrites(int scenario, string error)
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        SeedOperation gender = new(SeedingConstants.Operations.GenderV1, UnexpectedExecution);
        SeedOperation second = scenario switch
        {
            0 => gender,
            1 => new SeedOperation(SeedingConstants.Operations.RoleV1, UnexpectedExecution, SeedingConstants.Operations.RoleTypeV1),
            _ => new SeedOperation(SeedingConstants.Operations.RoleV1, UnexpectedExecution, gender.Key, gender.Key)
        };

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SeedApplicationData.EnsurePopulated(context, Seed.Foundation, [gender, second], CancellationToken.None));

        Assert.Contains(error, exception.Message);
        Assert.Empty(await context.SeedHistory.ToListAsync());
    }

    [Fact]
    public void SeedOperationTakesAnImmutableSnapshotOfItsDependencies()
    {
        (string Code, int Version)[] dependencies = [SeedingConstants.Operations.RoleTypeV1];
        SeedOperation operation = new(SeedingConstants.Operations.RoleV1, UnexpectedExecution, dependencies);
        dependencies[0] = SeedingConstants.Operations.GenderV1;

        Assert.Equal(SeedingConstants.Operations.RoleTypeV1, Assert.Single(operation.Dependencies));
        IList<(string Code, int Version)> view = Assert.IsAssignableFrom<IList<(string Code, int Version)>>(operation.Dependencies);
        Assert.Throws<NotSupportedException>(() => view[0] = SeedingConstants.Operations.GenderV1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfiguredDuplicatesAreRejectedEvenWhenTheirCodeAlreadyExists(bool duplicate)
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        context.Genders.Add(new Gender { Code = "MALE", Name = "Existing value" });
        await context.SaveChangesAsync();
        List<(string Code, string Name)> definitions = [("NEW_TEST_VALUE", "New value"), ("male", "Preserve existing")];
        if (duplicate)
        {
            definitions.Add(("MALE", "Duplicate definition"));
        }

        SeedOperation operation = new(SeedingConstants.Operations.GenderV1, (batch, _, token) =>
            SeedGenderData.SeedGenders(batch, new Seed { Genders = definitions }, token));

        if (duplicate)
        {
            InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                SeedApplicationData.EnsurePopulated(context, Seed.Foundation, [operation], CancellationToken.None));
            Assert.Contains("duplicate code", error.Message);
        }
        else
        {
            await SeedApplicationData.EnsurePopulated(context, Seed.Foundation, [operation], CancellationToken.None);
        }

        Assert.Equal(!duplicate, await context.Genders.AnyAsync(gender => gender.Code == "NEW_TEST_VALUE"));
        Assert.Equal("Existing value", await context.Genders.Where(gender => gender.Code == "MALE").Select(gender => gender.Name).SingleAsync());
        Assert.Equal(duplicate ? 0 : 1, await context.SeedHistory.CountAsync());
    }

    [Fact]
    public async Task RoleFailureRollsBackThePendingBatchAndCanBeRetried()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await context.Roles.Where(role => role.Code == SeedingConstants.Roles.MemberCode).ExecuteDeleteAsync();
        await context.AuditOutcomes.Where(outcome => outcome.Code == SeedingConstants.AuditOutcomes.SuccessCode).ExecuteDeleteAsync();
        await context.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_member BEFORE INSERT ON AspNetRoles
            WHEN NEW.NormalizedName = 'MEMBER'
            BEGIN SELECT RAISE(ABORT, 'Role rejected.'); END;
            """);

        await Assert.ThrowsAsync<DbUpdateException>(() => SeedApplicationData.EnsurePopulated(context));

        Assert.False(await context.AuditOutcomes.AnyAsync(outcome => outcome.Name == AppConstants.Auditing.SuccessOutcome));
        Assert.False(await context.Roles.AnyAsync(role => role.Code == SeedingConstants.Roles.MemberCode));
        Assert.Empty(await context.Genders.ToListAsync());
        Assert.False(await context.AuditTrails.AnyAsync());
        Assert.Empty(await context.SeedHistory.ToListAsync());
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_member");

        await SeedApplicationData.EnsurePopulated(context);

        Assert.True(await context.Roles.AnyAsync(role => role.Code == SeedingConstants.Roles.MemberCode));
        Assert.Equal(SeedApplicationData.Operations.Count, await context.SeedHistory.CountAsync());
    }

    private static Task UnexpectedExecution(SeedBatch batch, Seed seed, CancellationToken token) =>
        throw new InvalidOperationException("The seed operation should have been skipped.");

    [Fact]
    public async Task StaffAndUserManagementPermissionsAreSeededOnceForPlatformSuperAdmin()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        string[] names = ["create-staffs", "get-staffs", "get-staff-statistics", "get-users", "get-user", "get-user-statistics", "toggle-user-status", "toggle-users-status", "unlock-user", "unlock-users"];
        await SeedApplicationData.EnsurePopulated(context);
        await SeedApplicationData.EnsurePopulated(context);

        List<ApplicationRoleClaim> grants = await context.RoleClaims.Include(x => x.Role)
            .Where(x => names.Contains(x.ClaimValue!)).ToListAsync();
        Assert.Equal(names.Order(), grants.Select(x => x.ClaimValue).Order());
        Assert.All(grants, x =>
        {
            Assert.True(x.Active);
            Assert.Equal(SeedingConstants.Administration.ClaimType, x.ClaimType);
            Assert.Equal(SeedingConstants.Roles.SuperAdminCode, x.Role!.Code);
        });
        List<Nexora.Models.Entities.Menus.MenuClaim> menuClaims = await context.MenuClaims.Include(x => x.RoleType).Include(x => x.Menu)
            .Where(x => names.Contains(x.ClaimValue)).ToListAsync();
        Assert.Equal(names.Order(), menuClaims.Select(x => x.ClaimValue).Order());
        Assert.All(menuClaims, x =>
        {
            Assert.Equal(SeedingConstants.RoleTypes.PlatformCode, x.RoleType.Code);
            Assert.Equal(SeedingConstants.Administration.MenuName, x.Menu.Name);
        });
        Assert.Equal(1, await context.SeedHistory.CountAsync(x => x.Code == SeedingConstants.Operations.StaffAndUserManagementPermissionsV1.Code && x.Version == 1));
    }
}