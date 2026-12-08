using System.Data;
using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexora.Data.Context;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Entities.Auditing;
using Nexora.Models.Entities.SubscriptionManagement;
using Xunit;

namespace Nexora.IntegrationTests.Data.Infrastructure.Auditing;

public class AuditSaveCoordinatorTests
{
    [Fact]
    public void SynchronousSaveDisposesItsAuditWriterAndLeavesTheContextAndConnectionUsable()
    {
        using SqliteTestDatabase database = new();
        SaveObserver observer = new();
        using NexoraDbContext context = database.CreateContext(interceptors: [observer]);
        Organisation organisation = new() { Name = "Created" };
        context.Add(organisation);
        DbConnection connection = context.Database.GetDbConnection();

        Assert.Equal(1, context.SaveChanges(acceptAllChangesOnSuccess: false));

        Assert.Equal(2, observer.Saves.Count);
        Assert.Same(context, observer.Saves[0].Context);
        DbContext writer = observer.Saves[1].Context;
        Assert.NotSame(context, writer);
        Assert.All(observer.Saves, save =>
        {
            Assert.Same(connection, save.Connection);
            Assert.False(save.IsAsync);
        });
        Assert.Throws<ObjectDisposedException>(() => writer.Entry(new AuditTrail()));
        Assert.Equal(ConnectionState.Open, connection.State);
        Assert.Null(context.Database.CurrentTransaction);
        Assert.Equal(EntityState.Added, context.Entry(organisation).State);
        Assert.Equal(organisation.Id, Assert.Single(context.AuditTrails).EntityId);
    }

    [Fact]
    public async Task CancellationDuringAuditWriteRollsBackAndAllowsAnotherSave()
    {
        using SqliteTestDatabase database = new();
        using CancellationTokenSource cancellation = new();
        SaveObserver observer = new() { CancelDuringAudit = cancellation };
        await using NexoraDbContext context = database.CreateContext(interceptors: [observer]);
        context.Add(new Organisation { Name = "Cancelled" });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.SaveChangesAsync(cancellation.Token));

        Assert.Equal(2, observer.Saves.Count);
        Assert.All(observer.Saves, save =>
        {
            Assert.Equal(cancellation.Token, save.Token);
            Assert.True(save.IsAsync);
        });
        Assert.Throws<ObjectDisposedException>(() => observer.Saves[1].Context.Entry(new AuditTrail()));
        Assert.Null(context.Database.CurrentTransaction);
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.False(await context.Organisations.AnyAsync());
        Assert.False(await context.AuditTrails.AnyAsync());

        observer.CancelDuringAudit = null;
        context.Add(new Organisation { Name = "Next save" });
        Assert.Equal(1, await context.SaveChangesAsync());
        Assert.Equal("Next save", (await context.Organisations.SingleAsync()).Name);
        Assert.Equal(1, await context.AuditTrails.CountAsync());
    }

    [Fact]
    public async Task OriginalSnapshotTrackingIsIsolatedBetweenContexts()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext first = database.CreateContext();
        Organisation organisation = new() { Name = "Original" };
        first.Add(organisation);
        await first.SaveChangesAsync();

        await using (NexoraDbContext second = database.CreateContext())
        {
            Organisation current = await second.Organisations.SingleAsync();
            current.Name = "Intermediate";
            await second.SaveChangesAsync();
        }

        await using NexoraDbContext third = database.CreateContext();
        organisation.Name = "Final";
        third.Update(organisation);
        await third.SaveChangesAsync();

        AuditTrail audit = await third.AuditTrails.SingleAsync(row =>
            row.EventName == "Updated" && row.NewValues!.Contains("Final"));
        using JsonDocument original = JsonDocument.Parse(audit.OldValues!);
        Assert.Equal("Intermediate", original.RootElement.GetProperty("Name").GetString());
    }

    private sealed class SaveObserver : SaveChangesInterceptor
    {
        public CancellationTokenSource? CancelDuringAudit { get; set; }
        public List<(DbContext Context, DbConnection Connection, CancellationToken Token, bool IsAsync)> Saves { get; } = new();

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            DbContext context = eventData.Context!;
            Saves.Add((context, context.Database.GetDbConnection(), CancellationToken.None, false));
            return result;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            DbContext context = eventData.Context!;
            Saves.Add((context, context.Database.GetDbConnection(), cancellationToken, true));
            if (CancelDuringAudit is not null && context.ChangeTracker.Entries<AuditTrail>().Any())
            {
                CancelDuringAudit.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return ValueTask.FromResult(result);
        }
    }
}