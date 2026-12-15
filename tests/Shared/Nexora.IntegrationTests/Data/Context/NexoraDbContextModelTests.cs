using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Interfaces;
using Xunit;

namespace Nexora.IntegrationTests.Data.Context;

public class NexoraDbContextModelTests
{
    private const string ConnectionString = "Server=localhost;Database=NexoraModelTest;Integrated Security=true";

    [Fact]
    public void RegistrationResolvesScopedSqlServerContextWithoutAnHttpRequest()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:Nexora"] = ConnectionString }).Build();
        using ServiceProvider provider = new ServiceCollection()
            .AddSingleton(configuration)
            .AddNexoraData()
            .BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        using IServiceScope otherScope = provider.CreateScope();

        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();

        Assert.True(context.Database.IsSqlServer());
        Assert.Equal("localhost", context.Database.GetDbConnection().DataSource);
        Assert.Equal("NexoraModelTest", context.Database.GetDbConnection().Database);
        Assert.Same(context, scope.ServiceProvider.GetRequiredService<NexoraDbContext>());
        Assert.NotSame(context, otherScope.ServiceProvider.GetRequiredService<NexoraDbContext>());
    }

    [Fact]
    public void SqlServerModelDiscoversEveryConfigurationAndGeneratesDdl()
    {
        using NexoraDbContext context = CreateContext();
        IModel model = context.GetService<IDesignTimeModel>().Model;
        Type[] configuredTypes = typeof(ApplicationUser).Assembly.GetTypes()
            .SelectMany(type => type.GetInterfaces())
            .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>))
            .Select(type => type.GenericTypeArguments[0])
            .ToArray();

        Assert.Equal(42, configuredTypes.Length);
        Assert.Equal(configuredTypes.Select(type => type.FullName).Order(),
            model.GetEntityTypes().Select(entity => entity.ClrType.FullName).Order());

        IEntityType[] lookups = model.GetEntityTypes()
            .Where(entity => typeof(ISystemLookup).IsAssignableFrom(entity.ClrType)).ToArray();
        Assert.Equal(9, lookups.Length);
        Assert.All(lookups, lookup =>
        {
            Assert.True(typeof(ITracker).IsAssignableFrom(lookup.ClrType));
            Assert.Equal(lookup.ClrType == typeof(ApplicationRole), typeof(IAuditable).IsAssignableFrom(lookup.ClrType));
            Assert.False(lookup.FindProperty(nameof(ITracker.Active))!.IsNullable);
            Assert.Equal(36, lookup.FindProperty(nameof(ITracker.CreatedBy))!.GetMaxLength());
            Assert.Equal(36, lookup.FindProperty(nameof(ITracker.UpdatedBy))!.GetMaxLength());
            Assert.Equal("datetime2", lookup.FindProperty(nameof(ITracker.CreatedAt))!.GetColumnType());
            Assert.Equal("datetime2", lookup.FindProperty(nameof(ITracker.UpdatedAt))!.GetColumnType());
        });

        IEntityType organisationGrant = model.FindEntityType(typeof(OrganisationRoleClaim))!;
        Assert.Equal(nameof(OrganisationRoleClaim.Id), Assert.Single(organisationGrant.FindPrimaryKey()!.Properties).Name);
        Assert.Contains(organisationGrant.GetIndexes(), x => x.IsUnique
            && x.Properties.Select(property => property.Name).SequenceEqual(["OrganisationId", "RoleId", "PermissionId"]));
        Assert.Equal(3, organisationGrant.GetForeignKeys().Count());
        Assert.All(organisationGrant.GetForeignKeys(), x => Assert.Equal(DeleteBehavior.Restrict, x.DeleteBehavior));

        Assert.Equal("OrganisationRoleClaims", organisationGrant.GetTableName());
        IEntityType directClaim = model.FindEntityType(typeof(OrganisationUserClaim))!;
        Assert.Equal("OrganisationUserClaims", directClaim.GetTableName());
        Assert.Equal(nameof(OrganisationUserClaim.Id), Assert.Single(directClaim.FindPrimaryKey()!.Properties).Name);
        Assert.Contains(directClaim.GetIndexes(), x => x.IsUnique
            && x.Properties.Select(property => property.Name).SequenceEqual(["OrganisationMembershipId", "PermissionId"]));
        Assert.Collection(directClaim.GetForeignKeys().OrderBy(x => x.Properties[0].Name),
            x => Assert.Equal((typeof(OrganisationMembership), DeleteBehavior.Cascade), (x.PrincipalEntityType.ClrType, x.DeleteBehavior)),
            x => Assert.Equal((typeof(Permission), DeleteBehavior.Restrict), (x.PrincipalEntityType.ClrType, x.DeleteBehavior)));

        IEntityType invitation = model.FindEntityType(typeof(OrganisationInvitation))!;
        Assert.Equal("binary(32)", invitation.FindProperty(nameof(OrganisationInvitation.TokenHash))!.GetColumnType());
        Assert.Equal(256, invitation.FindProperty(nameof(OrganisationInvitation.Email))!.GetMaxLength());
        Assert.True(invitation.FindProperty(nameof(OrganisationInvitation.RoleId))!.IsNullable);
        Assert.True(invitation.GetIndexes().Single(x => x.Properties.Count == 1 && x.Properties[0].Name == nameof(OrganisationInvitation.TokenHash)).IsUnique);
        Assert.All(invitation.GetForeignKeys(), x => Assert.Equal(DeleteBehavior.Restrict, x.DeleteBehavior));


        string script = context.Database.GenerateCreateScript();
        foreach (IEntityType entity in model.GetEntityTypes())
        {
            Assert.Contains($"CREATE TABLE [{entity.GetTableName()}]", script);
        }
    }

    [Fact]
    public void InitialMigrationMatchesSqlServerModelAndPreservesConstraints()
    {
        using NexoraDbContext context = CreateContext();
        string[] migrations = context.Database.GetMigrations().ToArray();
        Assert.Collection(migrations,
            migration => Assert.EndsWith("_InitialCreate", migration, StringComparison.Ordinal),
            migration => Assert.EndsWith("_AddLookupCodesAndGender", migration, StringComparison.Ordinal),
            migration => Assert.EndsWith("_AddSeedHistory", migration, StringComparison.Ordinal),
            migration => Assert.EndsWith("_UseGeneratedLookupIdentifiers", migration, StringComparison.Ordinal),
            migration => Assert.EndsWith("_ProtectSystemLookups", migration, StringComparison.Ordinal),
            migration => Assert.EndsWith("_TrackAuditOutcomes", migration, StringComparison.Ordinal),
            migration => Assert.EndsWith("_AddUserClaimBlacklist", migration, StringComparison.Ordinal),
            migration => Assert.EndsWith("_ScopeUserClaimsToMenus", migration, StringComparison.Ordinal),
            migration => Assert.EndsWith("_ScopeRoleClaimsToMenus", migration, StringComparison.Ordinal),
            migration => Assert.EndsWith("_AddOrganisationInvitations", migration, StringComparison.Ordinal),
            migration => Assert.Equal("20261211012350_AddOrganisationRolePermissions", migration),
            migration => Assert.Equal("20261211123732_DecoupleMenuClaimAssociations", migration),
            migration => Assert.Equal("20261211135026_RenamePermissionClaimValueAndKeyOrganisationRolePermissions", migration),
            migration => Assert.Equal("20261213004052_ScopeUserClaimBlacklistAndKeyDirectPermissions", migration),
            migration => Assert.EndsWith("_AddPlanEntitlementId", migration, StringComparison.Ordinal),
            migration => Assert.EndsWith("_RenameOrganisationPermissionTables", migration, StringComparison.Ordinal),
            migration => Assert.Equal("20261215010246_AddOrganisationMembershipIsCurrent", migration));
        Assert.False(context.Database.HasPendingModelChanges());

        string script = context.GetService<IMigrator>().GenerateScript();
        Assert.Contains("CREATE TABLE [AspNetUsers]", script);
        Assert.Contains("CREATE TABLE [OrganisationInvitations]", script);
        Assert.Contains("CREATE UNIQUE INDEX [IX_OrganisationInvitations_TokenHash]", script);
        Assert.Contains("CREATE UNIQUE INDEX [RoleNameIndex]", script);
        Assert.Contains("CREATE UNIQUE INDEX [IX_AspNetRoles_Code]", script);
        Assert.Contains("CREATE UNIQUE INDEX [IX_Genders_Code]", script);
        Assert.Contains("CREATE UNIQUE INDEX [IX_SeedHistory_Code_Version]", script);
        Assert.Contains("FK_AspNetUsers_Genders_GenderId", script);
        IModel model = context.GetService<IDesignTimeModel>().Model;
        IForeignKey genderRelationship = Assert.Single(model.GetEntityTypes().SelectMany(entity => entity.GetForeignKeys()),
            foreignKey => foreignKey.PrincipalEntityType.ClrType == typeof(Gender));
        Assert.Equal(typeof(ApplicationUser), genderRelationship.DeclaringEntityType.ClrType);
        Assert.False(genderRelationship.IsRequired);
        Assert.Equal(DeleteBehavior.Restrict, genderRelationship.DeleteBehavior);
        Assert.Contains("FK_AuditLocations_AuditTrails_AuditTrailId", script);
        Assert.Contains("CK_QrCodes_PublicCode", script);
        Assert.Contains("CK_IdempotencyRecords_Completion", script);
        Assert.Contains("WHERE [IsCurrent] = 1", script);
        Assert.Contains("decimal(19,4)", script);
        Assert.Contains("CREATE UNIQUE INDEX [IX_UserClaimBlacklist_UserId_Claim] ON [UserClaimBlacklist] ([UserId], [Claim]) WHERE [MenuId] IS NULL", script);
        Assert.Contains("CREATE UNIQUE INDEX [IX_UserClaimBlacklist_UserId_Claim_MenuId] ON [UserClaimBlacklist] ([UserId], [Claim], [MenuId]) WHERE [MenuId] IS NOT NULL", script);
        Assert.Contains("CREATE UNIQUE INDEX [IX_UserClaimBlacklist_OrganisationId_UserId_Claim_MenuId]", script);
        Assert.Contains("FK_UserClaimBlacklist_Organisations_OrganisationId", script);
        Assert.Contains("SET [Id] = CONVERT(varchar(36), NEWID())", script);
        Assert.Contains("CREATE UNIQUE INDEX [IX_OrganisationUserPermissions_OrganisationMembershipId_PermissionId]", script);
        Assert.Contains("ALTER TABLE [AspNetUserClaims] ADD [MenuId] varchar(36) NULL", script);
        Assert.Contains("FK_AspNetUserClaims_Menus_MenuId", script);
        Assert.DoesNotContain("PendingAuditEntry", script);

        string menuMigration = context.GetService<IMigrator>().GenerateScript("20261211012350_AddOrganisationRolePermissions");
        int backfill = menuMigration.IndexOf("claim.ClaimValue = permission.Code", StringComparison.Ordinal);
        Assert.True(backfill >= 0);
        Assert.Contains("claim.RoleTypeId = permission.RoleTypeId", menuMigration);
        Assert.Contains("HAVING COUNT(*) > 1", menuMigration);
        Assert.True(menuMigration.IndexOf("DROP COLUMN [PermissionId]", StringComparison.Ordinal) > backfill);
        Assert.Contains("CREATE UNIQUE INDEX [IX_MenuClaims_MenuId_RoleTypeId_ClaimValue]", menuMigration);

        string permissionMigration = context.GetService<IMigrator>().GenerateScript("20261211123732_DecoupleMenuClaimAssociations");
        Assert.Contains("sp_rename", permissionMigration);
        Assert.Contains("[Permissions].[Code]", permissionMigration);
        Assert.Contains("IX_Permissions_ClaimValue", permissionMigration);
        int idBackfill = permissionMigration.IndexOf("NEWID()", StringComparison.Ordinal);
        Assert.True(idBackfill >= 0);
        Assert.True(permissionMigration.IndexOf("PRIMARY KEY ([Id])", StringComparison.Ordinal) > idBackfill);
        Assert.Contains("CREATE UNIQUE INDEX [IX_OrganisationRolePermissions_OrganisationId_RoleId_PermissionId]", permissionMigration);
    }

    [Fact]
    public void RoleClaimKeepsIdentityKeyAndOptionalMenu()
    {
        using NexoraDbContext context = CreateContext();
        IEntityType claim = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(ApplicationRoleClaim))!;
        Assert.Equal(typeof(int), Assert.Single(claim.FindPrimaryKey()!.Properties).ClrType);
        Assert.Equal(256, claim.FindProperty(nameof(ApplicationRoleClaim.ClaimType))!.GetMaxLength());
        Assert.Equal(2048, claim.FindProperty(nameof(ApplicationRoleClaim.ClaimValue))!.GetMaxLength());
        Assert.Equal("varchar(36)", claim.FindProperty(nameof(ApplicationRoleClaim.MenuId))!.GetColumnType());

        Assert.Collection(claim.GetForeignKeys().OrderBy(x => x.IsRequired),
            menu => { Assert.Equal(typeof(Menu), menu.PrincipalEntityType.ClrType); Assert.False(menu.IsRequired); Assert.Equal(DeleteBehavior.Restrict, menu.DeleteBehavior); },
            role => { Assert.Equal(typeof(ApplicationRole), role.PrincipalEntityType.ClrType); Assert.True(role.IsRequired); Assert.Equal(DeleteBehavior.Cascade, role.DeleteBehavior); });
        Assert.Contains(claim.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual(["RoleId", "MenuId"]));
        Assert.Contains(claim.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual(["MenuId"]));
    }

    [Fact]
    public async Task RoleClaimReceivesTrackingStampsAndAnAuditRecord()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        ApplicationRole role = await context.Roles.OrderBy(x => x.Id).FirstAsync();
        Menu menu = new() { Name = "Role claim audit" };
        ApplicationRoleClaim claim = new() { Role = role, Menu = menu, ClaimType = "permission", ClaimValue = "example", Active = true };
        context.RoleClaims.Add(claim);
        await context.SaveChangesAsync();

        Assert.True(claim.Id > 0);
        Assert.NotEqual(default, claim.CreatedAt);
        Assert.Equal(claim.CreatedAt, claim.UpdatedAt);
        Assert.Equal(menu.Id, claim.MenuId);
        Assert.True(await context.AuditTrails.AnyAsync(x => x.EntityType == nameof(ApplicationRoleClaim) && x.EntityId == claim.Id.ToString()));
    }

    [Fact]
    public void SqlServerRelationshipsPreserveExistingKeysAndAvoidShadowForeignKeys()
    {
        using NexoraDbContext context = CreateContext();
        IModel model = context.GetService<IDesignTimeModel>().Model;
        Assert.DoesNotContain(model.GetEntityTypes().SelectMany(entity => entity.GetForeignKeys()),
            key => key.Properties.Any(property => property.IsShadowProperty()));

        IEntityType address = model.FindEntityType(typeof(Address))!;
        IForeignKey addressUser = Assert.Single(address.GetForeignKeys());
        Assert.True(addressUser.IsUnique);
        Assert.True(addressUser.IsRequired);
        Assert.False(addressUser.IsRequiredDependent);
        Assert.Equal(nameof(ApplicationUser.Address), addressUser.PrincipalToDependent?.Name);
        Assert.Equal("varchar(20)", address.FindProperty(nameof(Address.HouseNumber))!.GetColumnType());

        IEntityType menuClaim = model.FindEntityType(typeof(MenuClaim))!;
        Assert.Equal(nameof(MenuClaim.Id), Assert.Single(menuClaim.FindPrimaryKey()!.Properties).Name);
        Assert.Contains(menuClaim.GetIndexes(), index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual([nameof(MenuClaim.MenuId), nameof(MenuClaim.RoleTypeId), nameof(MenuClaim.ClaimValue)]));

        IEntityType usage = model.FindEntityType(typeof(OrganisationQrUsage))!;
        Assert.Equal(nameof(OrganisationQrUsage.Id), Assert.Single(usage.FindPrimaryKey()!.Properties).Name);
        Assert.True(Assert.Single(usage.GetForeignKeys()).IsUnique);

        IEntityType membership = model.FindEntityType(typeof(OrganisationMembership))!;
        Assert.Contains(membership.GetIndexes(), index => index.IsUnique && index.GetFilter() == "[Active] = 1");
    }

    private static NexoraDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(ConnectionString).Options);
}