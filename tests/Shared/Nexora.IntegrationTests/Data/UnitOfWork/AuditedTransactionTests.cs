using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexora.Data.Context;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Entities.Auditing;
using Nexora.Models.Entities.SubscriptionManagement;
using Xunit;
using Work = Nexora.Data.UnitOfWork.UnitOfWork;

namespace Nexora.IntegrationTests.Data.UnitOfWork;

public class AuditedTransactionTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CallerCompletesBusinessAndAuditWritesTogether(bool commit)
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await using Work unit = new(context);
        await unit.BeginTransactionAsync();
        Organisation organisation = unit.GetRepository<Organisation>().Add(new Organisation { Name = "Organisation" });
        unit.GetRepository<Plan>().Add(new Plan { Name = "Plan", Code = "plan" });

        Assert.Equal(2, await unit.SaveChangesAsync());
        organisation.Name = "Updated organisation";
        Assert.Equal(1, unit.SaveChanges());
        Assert.Equal(3, await context.AuditTrails.CountAsync());

        if (commit)
        {
            await unit.CommitTransactionAsync();
        }
        else
        {
            await unit.RollbackTransactionAsync();
        }

        await using NexoraDbContext reader = database.CreateContext();
        Assert.Equal(commit ? 1 : 0, await reader.Organisations.CountAsync());
        Assert.Equal(commit, await reader.Plans.AnyAsync(x => x.Code == "plan"));
        Assert.Equal(commit ? 3 : 0, await reader.AuditTrails.CountAsync());
        if (commit)
        {
            Assert.Equal("Updated organisation", (await reader.Organisations.SingleAsync()).Name);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AuditInsertFailureCannotCommitTheCurrentBusinessWrite(bool callerTransaction)
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await using Work unit = new(context);
        await context.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_organisation_audit BEFORE INSERT ON AuditTrails
            WHEN NEW.EntityType = 'Organisation'
            BEGIN
                SELECT RAISE(ABORT, 'Audit insert rejected.');
            END;
            """);

        if (callerTransaction)
        {
            await unit.BeginTransactionAsync();
            unit.GetRepository<Plan>().Add(new Plan { Name = "Earlier", Code = "earlier" });
            await unit.SaveChangesAsync();
        }

        unit.GetRepository<Organisation>().Add(new Organisation { Name = "Must roll back" });
        if (callerTransaction)
        {
            await Assert.ThrowsAsync<DbUpdateException>(() => unit.SaveChangesAsync());
            await unit.CommitTransactionAsync();
        }
        else
        {
            Assert.Throws<DbUpdateException>(() => unit.SaveChanges());
        }

        Assert.Empty(context.ChangeTracker.Entries());
        await using NexoraDbContext reader = database.CreateContext();
        Assert.False(await reader.Organisations.AnyAsync());
        Assert.Equal(callerTransaction, await reader.Plans.AnyAsync(x => x.Code == "earlier"));
        Assert.Equal(callerTransaction ? 1 : 0, await reader.AuditTrails.CountAsync());
    }

    [Fact]
    public async Task SaveAfterExplicitRollbackReadsThePersistedAuditBaseline()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await using Work unit = new(context);
        Organisation organisation = unit.GetRepository<Organisation>().Add(new Organisation { Name = "Persisted" });
        await unit.SaveChangesAsync();

        await unit.BeginTransactionAsync();
        organisation.Name = "Rolled back";
        await unit.SaveChangesAsync();
        await unit.RollbackTransactionAsync();

        organisation.Name = "Committed";
        await unit.SaveChangesAsync();

        AuditTrail update = await context.AuditTrails.SingleAsync(audit => audit.EventName == "Updated");
        using JsonDocument original = JsonDocument.Parse(update.OldValues!);
        Assert.Equal("Persisted", original.RootElement.GetProperty("Name").GetString());
    }

    [Fact]
    public async Task MissingSuccessOutcomeRollsBackTheBusinessWrite()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await context.AuditOutcomes.Where(outcome => outcome.Name == "Success").ExecuteDeleteAsync();
        context.Add(new Organisation { Name = "Must roll back" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync());

        Assert.False(await context.Organisations.AnyAsync());
        Assert.False(await context.AuditTrails.AnyAsync());
    }

    [Fact]
    public async Task CommitRejectsAnOwnedTransactionAlreadyRolledBackThroughTheContext()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await using Work unit = new(context);
        await unit.BeginTransactionAsync();
        unit.GetRepository<Organisation>().Add(new Organisation { Name = "Rolled back" });
        await unit.SaveChangesAsync();
        await context.Database.CurrentTransaction!.RollbackAsync();

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => unit.CommitTransactionAsync());

        Assert.Equal("The owned transaction is no longer active on the context.", error.Message);
        Assert.False(await context.Organisations.AnyAsync());
        Assert.False(await context.AuditTrails.AnyAsync());
    }

    [Fact]
    public async Task SavepointRollbackFailureBlocksCommit()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext(interceptors: [new FailedAuditRollback()]);
        await using Work unit = new(context);
        await context.AuditOutcomes.Where(outcome => outcome.Name == "Success").ExecuteDeleteAsync();
        await unit.BeginTransactionAsync();
        unit.GetRepository<Organisation>().Add(new Organisation { Name = "Cannot commit" });

        AggregateException exception = await Assert.ThrowsAsync<AggregateException>(() => unit.SaveChangesAsync());
        Assert.Contains(exception.InnerExceptions, error => error.Message == "Audit savepoint rollback rejected.");
        InvalidOperationException commitError = await Assert.ThrowsAsync<InvalidOperationException>(() => unit.CommitTransactionAsync());
        Assert.Equal("The transaction cannot continue after audit rollback failed.", commitError.Message);
    }

    private sealed class FailedAuditRollback : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> RollingBackToSavepointAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<InterceptionResult>(new InvalidOperationException("Audit savepoint rollback rejected."));
    }
}