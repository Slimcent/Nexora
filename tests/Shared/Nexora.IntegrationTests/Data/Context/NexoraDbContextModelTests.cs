using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.Menus;
using Nexora.Models.Entities.QRManager;
using Nexora.Models.Entities.SubscriptionManagement;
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

        Assert.Equal(37, configuredTypes.Length);
        Assert.Equal(configuredTypes.Select(type => type.FullName).Order(),
            model.GetEntityTypes().Select(entity => entity.ClrType.FullName).Order());

        string script = context.Database.GenerateCreateScript();
        foreach (IEntityType entity in model.GetEntityTypes())
        {
            Assert.Contains($"CREATE TABLE [{entity.GetTableName()}]", script);
        }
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
