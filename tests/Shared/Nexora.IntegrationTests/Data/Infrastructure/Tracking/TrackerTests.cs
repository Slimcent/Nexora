using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexora.Data.Context;
using Nexora.Data.Interfaces;
using Nexora.Models.Entities.Auditing;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Exceptions;
using Nexora.IntegrationTests.Data.Context;
using Xunit;

namespace Nexora.IntegrationTests.Data.Infrastructure.Tracking;

public class TrackerTests
{
    private static readonly DateTimeOffset Created = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Updated = Created.AddMinutes(1);

    [Fact]
    public async Task AuditOutcomeTracksChangesWithoutAuditingAndRemainsProtectedWhenInactive()
    {
        using SqliteTestDatabase database = new();
        TestClock clock = new() { UtcNow = Created };
        TestCurrentUser currentUser = new() { UserId = "creator" };
        await using NexoraDbContext context = database.CreateContext(currentUser, clock);
        AuditOutcome outcome = new() { Code = "TEST_OUTCOME", Name = "Test outcome", IsSystemDefined = true };
        context.AuditOutcomes.Add(outcome);
        context.SaveChanges();

        clock.UtcNow = Updated;
        currentUser.UserId = "editor";
        outcome.Active = false;
        await context.SaveChangesAsync();

        context.ChangeTracker.Clear();
        AuditOutcome stored = await context.AuditOutcomes.SingleAsync(entry => entry.Id == outcome.Id);
        Assert.Equal(Created.UtcDateTime, stored.CreatedAt);
        Assert.Equal("creator", stored.CreatedBy);
        Assert.Equal(Updated.UtcDateTime, stored.UpdatedAt);
        Assert.Equal(DateTimeKind.Utc, stored.UpdatedAt.Kind);
        Assert.Equal("editor", stored.UpdatedBy);
        Assert.False(stored.Active);
        Assert.True(stored.IsSystemDefined);
        Assert.Empty(await context.AuditTrails.ToListAsync());

        stored.Code = "RENAMED";
        await Assert.ThrowsAsync<ConflictException>(() => context.SaveChangesAsync());
    }


    [Fact]
    public void SynchronousInsertionUsesOneUtcInstantAndPreservesActive()
    {
        using SqliteTestDatabase database = new();
        TestClock clock = new() { UtcNow = Created };
        using NexoraDbContext context = database.CreateContext(new TestCurrentUser { UserId = "creator" }, clock);
        Organisation first = new() { Name = "First", Active = false };
        Organisation second = new() { Name = "Second" };
        context.AddRange(first, second);

        Assert.Equal(2, context.SaveChanges());

        Assert.Equal(1, clock.Reads);
        context.ChangeTracker.Clear();
        Organisation[] stored = context.Organisations.OrderBy(entity => entity.Name).ToArray();
        Assert.All(stored, entity =>
        {
            Assert.Equal(Created.UtcDateTime, entity.CreatedAt);
            Assert.Equal(DateTimeKind.Utc, entity.CreatedAt.Kind);
            Assert.Equal(entity.CreatedAt, entity.UpdatedAt);
            Assert.Equal("creator", entity.CreatedBy);
            Assert.Equal("creator", entity.UpdatedBy);
        });
        Assert.False(stored[0].Active);
        Assert.True(stored[1].Active);
    }

    [Fact]
    public async Task AsynchronousModificationPreservesCreatorAndForwardsCancellation()
    {
        using SqliteTestDatabase database = new();
        TestClock clock = new() { UtcNow = Created };
        TestCurrentUser currentUser = new() { UserId = "creator" };
        SaveObserver observer = new();
        await using NexoraDbContext context = database.CreateContext(currentUser, clock, observer);
        Organisation changed = new() { Name = "Before", Active = false };
        Organisation unchanged = new() { Name = "Untouched" };
        context.AddRange(changed, unchanged);
        await context.SaveChangesAsync();

        currentUser.UserId = "editor";
        clock.UtcNow = Updated;
        changed.Name = "After";
        changed.CreatedAt = Updated.UtcDateTime;
        changed.CreatedBy = "replacement";
        using CancellationTokenSource cancellation = new();

        Assert.Equal(1, await context.SaveChangesAsync(true, cancellation.Token));

        Assert.Equal(cancellation.Token, observer.Token);
        Assert.Equal(2, clock.Reads);
        context.ChangeTracker.Clear();
        Organisation stored = await context.Organisations.SingleAsync(entity => entity.Id == changed.Id);
        Assert.Equal(Created.UtcDateTime, stored.CreatedAt);
        Assert.Equal("creator", stored.CreatedBy);
        Assert.Equal(Updated.UtcDateTime, stored.UpdatedAt);
        Assert.Equal("editor", stored.UpdatedBy);
        Assert.False(stored.Active);
        Organisation untouched = await context.Organisations.SingleAsync(entity => entity.Id == unchanged.Id);
        Assert.Equal(Created.UtcDateTime, untouched.UpdatedAt);
        Assert.Equal("creator", untouched.UpdatedBy);
    }

    [Fact]
    public async Task UnauthenticatedWritesRetainExistingAttribution()
    {
        using SqliteTestDatabase database = new();
        TestClock clock = new() { UtcNow = Created };
        TestCurrentUser currentUser = new() { UserId = "untrusted", IsAuthenticated = false };
        await using NexoraDbContext context = database.CreateContext(currentUser, clock);
        Organisation imported = new() { Name = "Import", CreatedBy = "original" };
        Organisation system = new() { Name = "System" };
        context.AddRange(imported, system);
        await context.SaveChangesAsync();
        Assert.Null(system.CreatedBy);
        Assert.Null(system.UpdatedBy);
        Assert.Equal("original", imported.UpdatedBy);

        clock.UtcNow = Updated;
        imported.Name = "Updated";
        context.SaveChanges(true);
        context.ChangeTracker.Clear();
        Organisation stored = await context.Organisations.SingleAsync(entity => entity.Id == imported.Id);
        Assert.Equal("original", stored.CreatedBy);
        Assert.Equal("original", stored.UpdatedBy);
        Assert.Equal(Created.UtcDateTime, stored.CreatedAt);
        Assert.Equal(Updated.UtcDateTime, stored.UpdatedAt);
    }

    [Fact]
    public async Task CancelledSaveLeavesEntryUnstampedAndDeleteRemovesRow()
    {
        using SqliteTestDatabase database = new();
        TestClock clock = new() { UtcNow = Created };
        await using NexoraDbContext context = database.CreateContext(clock: clock);
        Organisation organisation = new() { Name = "Delete me", CreatedAt = DateTime.UnixEpoch };
        context.Add(organisation);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.SaveChangesAsync(cancellation.Token));
        Assert.Equal(0, clock.Reads);
        Assert.Equal(DateTime.UnixEpoch, organisation.CreatedAt);
        await context.SaveChangesAsync();

        context.Remove(organisation);
        Assert.Equal(1, context.SaveChanges());
        Assert.Empty(context.Organisations);
        Assert.True(organisation.Active);
    }

    private sealed class TestCurrentUser : ICurrentUser
    {
        public string? UserId { get; set; }
        public string? Username => null;
        public bool IsAuthenticated { get; init; } = true;
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; }
        public int Reads { get; private set; }

        public override DateTimeOffset GetUtcNow()
        {
            Reads++;
            return UtcNow;
        }
    }

    private sealed class SaveObserver : SaveChangesInterceptor
    {
        public CancellationToken Token { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Token = cancellationToken;
            return ValueTask.FromResult(result);
        }
    }
}