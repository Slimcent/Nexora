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

        Assert.Equal(39, configuredTypes.Length);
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
            migration => Assert.EndsWith("_TrackAuditOutcomes", migration, StringComparison.Ordinal));
        Assert.False(context.Database.HasPendingModelChanges());

        string script = context.GetService<IMigrator>().GenerateScript();
        Assert.Contains("CREATE TABLE [AspNetUsers]", script);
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
        Assert.DoesNotContain("PendingAuditEntry", script);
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
            index.Properties.Select(property => property.Name).SequenceEqual([nameof(MenuClaim.MenuId), nameof(MenuClaim.PermissionId)]));

        IEntityType usage = model.FindEntityType(typeof(OrganisationQrUsage))!;
        Assert.Equal(nameof(OrganisationQrUsage.Id), Assert.Single(usage.FindPrimaryKey()!.Properties).Name);
        Assert.True(Assert.Single(usage.GetForeignKeys()).IsUnique);

        IEntityType membership = model.FindEntityType(typeof(OrganisationMembership))!;
        Assert.Contains(membership.GetIndexes(), index => index.IsUnique && index.GetFilter() == "[Active] = 1");
    }

    private static NexoraDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<NexoraDbContext>().UseSqlServer(ConnectionString).Options);
}