using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexora.Data.Context;
using Nexora.Data.DependencyInjection;
using Nexora.Data.Interfaces;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.IntegrationTests.Data.Context;
using Xunit;
using DataUnitOfWork = Nexora.Data.UnitOfWork.UnitOfWork;

namespace Nexora.IntegrationTests.Data.UnitOfWork;

public class UnitOfWorkTests
{
    [Fact]
    public void RegistrationSharesScopeAndContextAcrossRepositories()
    {
        using ServiceProvider provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:Nexora"] = "Server=localhost;Database=NexoraModelTest;Integrated Security=true" }).Build())
            .AddNexoraData().BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        using IServiceScope anotherScope = provider.CreateScope();

        IUnitOfWork unit = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        Assert.Same(unit, scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
        Assert.NotSame(unit, anotherScope.ServiceProvider.GetRequiredService<IUnitOfWork>());
        IRepository<Organisation> organisations = unit.GetRepository<Organisation>();
        Assert.Same(organisations, unit.GetRepository<Organisation>());

        Organisation organisation = organisations.Add(new Organisation { Name = "Tenant" });
        Plan plan = unit.GetRepository<Plan>().Add(new Plan { Code = "test", Name = "Test" });
        NexoraDbContext context = scope.ServiceProvider.GetRequiredService<NexoraDbContext>();
        Assert.Equal(EntityState.Added, context.Entry(organisation).State);
        Assert.Equal(EntityState.Added, context.Entry(plan).State);
    }

    [Fact]
    public async Task SaveAndCommitAreSeparateOperations()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await using DataUnitOfWork unit = new(context);
        await unit.BeginTransactionAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => unit.BeginTransactionAsync());

        unit.GetRepository<Organisation>().Add(new Organisation { Name = "Commit" });
        unit.GetRepository<Plan>().Add(new Plan { Code = "test", Name = "Test" });
        Assert.Equal(2, await unit.SaveChangesAsync());
        Assert.NotNull(context.Database.CurrentTransaction);
        await unit.CommitTransactionAsync();

        Assert.Null(context.Database.CurrentTransaction);
        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal("Commit", (await reader.Organisations.SingleAsync()).Name);
        Assert.Equal("test", (await reader.Plans.SingleAsync()).Code);
        await Assert.ThrowsAsync<InvalidOperationException>(() => unit.CommitTransactionAsync());
    }

    [Fact]
    public async Task RollbackDiscardsDatabaseWritesAndAllowsAnotherTransaction()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await using DataUnitOfWork unit = new(context);
        await unit.RollbackTransactionAsync();
        await unit.BeginTransactionAsync();
        unit.GetRepository<Organisation>().Add(new Organisation { Name = "Rollback" });
        Assert.Equal(1, unit.SaveChanges());

        await unit.RollbackTransactionAsync();
        Assert.Null(context.Database.CurrentTransaction);
        Assert.Empty(context.Organisations.AsNoTracking());
        await unit.BeginTransactionAsync();
        await unit.RollbackTransactionAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisposingAUnitRollsBackItsTransactionAndPreservesScopeContext(bool asynchronous)
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await using DataUnitOfWork unit = new(context);
        await unit.BeginTransactionAsync();
        unit.GetRepository<Organisation>().Add(new Organisation { Name = "Dispose" });
        await unit.SaveChangesAsync();

        if (asynchronous)
        {
            await unit.DisposeAsync();
        }
        else
        {
            unit.Dispose();
        }

        Assert.Null(context.Database.CurrentTransaction);
        Assert.Empty(context.Organisations.AsNoTracking());
        Assert.Throws<ObjectDisposedException>(() => unit.GetRepository<Organisation>());
    }

    [Fact]
    public async Task FailedCommitReleasesTransactionAndPropagatesTheFailure()
    {
        using SqliteTestDatabase database = new();
        FailingCommit interceptor = new();
        await using NexoraDbContext context = database.CreateContext(interceptors: [interceptor]);
        await using DataUnitOfWork unit = new(context);
        await unit.BeginTransactionAsync();
        unit.GetRepository<Organisation>().Add(new Organisation { Name = "Failed commit" });
        await unit.SaveChangesAsync();
        interceptor.Fail = true;

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => unit.CommitTransactionAsync());
        Assert.Equal("Commit rejected by test interceptor.", error.Message);
        Assert.Null(context.Database.CurrentTransaction);
        Assert.Empty(context.Organisations.AsNoTracking());
        await unit.BeginTransactionAsync();
        await unit.RollbackTransactionAsync();
    }

    private sealed class FailingCommit : DbTransactionInterceptor
    {
        public bool Fail { get; set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            Fail ? ValueTask.FromException<InterceptionResult>(new InvalidOperationException("Commit rejected by test interceptor.")) : ValueTask.FromResult(result);
    }
}
