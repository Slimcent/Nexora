using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexora.Models.Constants;
using Nexora.Data.Context;
using Nexora.Data.Interfaces;
using Nexora.Data.Repository;
using Nexora.Models.Entities.Identity;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.IntegrationTests.Data.Context;
using Xunit;

namespace Nexora.IntegrationTests.Data.Repository;

public class RepositoryTests
{
    [Fact]
    public async Task EntityWritesSaveTrackedAndDetachedChangesAndDeleteCollectionsOnce()
    {
        using SqliteTestDatabase database = new();
        OrganisationSaveObserver observer = new();
        await using NexoraDbContext context = database.CreateContext(interceptors: [observer]);
        await using NexoraDbContext reader = database.CreateContext();
        IRepository<Organisation> repository = new Repository<Organisation>(context);
        Organisation first = new() { Name = "First", Description = "Keep" };
        Organisation second = new() { Name = "Second" };
        Organisation third = new() { Name = "Third" };
        await repository.AddRangeAsync([first, second, third]);

        DateTime createdAt = first.CreatedAt;
        first.Name = "Edited";
        Assert.Same(first, await repository.UpdateAsync(first));
        Assert.False(observer.DescriptionModified);
        context.Entry(third).State = EntityState.Detached;
        second.Name = "Tracked update";
        third.Name = "Detached update";
        int savesBeforeBatch = observer.Count;
        await repository.UpdateRangeAsync([second, third]);

        Assert.Equal(savesBeforeBatch + 1, observer.Count);
        Assert.Equal(["Detached update", "Edited", "Tracked update"], (await repository.SelectAsync(x => x.Name)).Order());
        Organisation stored = await reader.Organisations.AsNoTracking().SingleAsync(x => x.Id == first.Id);
        Assert.Equal("Keep", stored.Description);
        Assert.Equal(createdAt, stored.CreatedAt);

        Assert.True(await repository.DeleteAsync(first));
        savesBeforeBatch = observer.Count;
        await repository.DeleteRangeAsync([second, third]);
        Assert.Equal(savesBeforeBatch + 1, observer.Count);
        Assert.False(await reader.Organisations.AnyAsync());
    }

    [Fact]
    public async Task DetachedCollectionUpdateHonoursOriginalConcurrencyStampAndPreservesRoleType()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await using NexoraDbContext competingContext = database.CreateContext();
        IRepository<ApplicationRole> repository = new Repository<ApplicationRole>(context);
        ApplicationRole detached = (await repository.GetSingleByAsync(x => x.Code == SeedingConstants.Roles.SupportCode))!;
        ApplicationRole competingRole = await competingContext.Roles.SingleAsync(x => x.Id == detached.Id);
        competingRole.Description = "Competing update";
        competingRole.ConcurrencyStamp = Guid.NewGuid().ToString();
        await competingContext.SaveChangesAsync();

        detached.Description = "Stale update";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repository.UpdateRangeAsync([detached]));

        ApplicationRole stored = await competingContext.Roles.AsNoTracking().Include(x => x.RoleType).SingleAsync(x => x.Id == detached.Id);
        Assert.Equal("Competing update", stored.Description);
        Assert.Equal(competingRole.ConcurrencyStamp, stored.ConcurrencyStamp);
        Assert.Equal(detached.RoleTypeId, stored.RoleType.Id);
    }

    private sealed class OrganisationSaveObserver : SaveChangesInterceptor
    {
        public int Count { get; private set; }
        public bool DescriptionModified { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<Organisation>[] changes = eventData.Context!.ChangeTracker.Entries<Organisation>()
                .Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
            if (changes.Length > 0)
            {
                Count++;
                DescriptionModified = changes.Any(x => x.Property(x => x.Description).IsModified);
            }

            return ValueTask.FromResult(result);
        }
    }


    [Fact]
    public async Task AsynchronousWritesPersistEachOperation()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        await using NexoraDbContext reader = database.CreateContext();
        IRepository<Organisation> repository = new Repository<Organisation>(context);
        Organisation first = new() { Name = "First" };
        Organisation second = new() { Name = "Second" };
        Organisation third = new() { Name = "Third" };

        Assert.Same(first, await repository.AddAsync(first));
        Assert.Equal("First", (await reader.Organisations.AsNoTracking().SingleAsync()).Name);
        await repository.AddRangeAsync([second, third]);
        Assert.Equal(3, await reader.Organisations.CountAsync());

        Assert.Same(first, await repository.UpdateAsync(first.Id, entity => entity.Name = "Edited"));
        Assert.Equal("Edited", (await reader.Organisations.AsNoTracking().SingleAsync(x => x.Id == first.Id)).Name);
        Assert.Equal(2, await repository.UpdateRangeAsync(x => x.Id != first.Id, x => x.Name = "Batch"));
        Assert.Equal(2, await reader.Organisations.CountAsync(x => x.Name == "Batch"));

        Assert.True(await repository.DeleteAsync(x => x.Id == first.Id));
        Assert.False(await repository.DeleteAsync(x => x.Id == first.Id));
        Assert.False(await reader.Organisations.AnyAsync(x => x.Id == first.Id));
        Assert.True(await repository.DeleteByIdAsync(second.Id));
        Assert.False(await reader.Organisations.AnyAsync(x => x.Id == second.Id));
        Assert.Equal(1, await repository.DeleteRangeAsync(x => x.Name == "Batch"));
        Assert.False(await reader.Organisations.AnyAsync());
    }

    [Fact]
    public async Task SynchronousWritesAndAsynchronousReadsLeaveChangesStaged()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        IRepository<Organisation> repository = new Repository<Organisation>(context);
        Organisation existing = repository.Add(new Organisation { Name = "Original" });
        Organisation removed = repository.Add(new Organisation { Name = "Remove" });
        await context.SaveChangesAsync();

        Organisation added = repository.Add(new Organisation { Name = "Added" });
        Organisation ranged = new() { Name = "Ranged" };
        repository.AddRange([ranged]);
        existing.Name = "Edited";
        repository.UpdateRange([existing]);
        repository.Delete(removed);

        Assert.Equal("Original", (await repository.GetSingleByAsync(x => x.Id == existing.Id))!.Name);
        Assert.Equal(2, (await repository.GetByAsync()).Count);
        Assert.True(await repository.AnyAsync(x => x.Id == removed.Id));
        Assert.Equal(2, await repository.CountAsync());
        Assert.Equal(EntityState.Added, context.Entry(added).State);
        Assert.Equal(EntityState.Added, context.Entry(ranged).State);
        Assert.Equal(EntityState.Modified, context.Entry(existing).State);
        Assert.Equal(EntityState.Deleted, context.Entry(removed).State);

        await context.SaveChangesAsync();
        Assert.Equal(3, await repository.CountAsync());
    }


    [Fact]
    public async Task PaginationAndLastUseStableOrderingAndValidateBounds()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        IRepository<Organisation> repository = new Repository<Organisation>(context);
        repository.AddRange([
            new Organisation { Id = "b", Name = "Same" },
            new Organisation { Id = "a", Name = "Same" },
            new Organisation { Id = "c", Name = "First" }
        ]);
        context.SaveChanges();

        (IReadOnlyList<Organisation> items, long totalCount) = await repository.GetPagedItemsAsync(2, 1, orderBy: query => query.OrderBy(entity => entity.Name));
        Assert.Equal("a", Assert.Single(items).Id);
        Assert.Equal(3, totalCount);
        Assert.Equal("b", (await repository.LastAsync(query => query.OrderBy(entity => entity.Name)))!.Id);
        Assert.Equal(["a", "b"], repository.GetBy(entity => entity.Name == "Same", take: 2).Select(entity => entity.Id));
        Assert.Equal(2, repository.GetBy(skip: 1).Count);
        Assert.Empty((await repository.GetPagedItemsAsync(4, 1)).Items);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.GetPagedItemsAsync(0, 1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.GetPagedItemsAsync(int.MaxValue, 2));
    }

    [Fact]
    public async Task IncludesLoadRelatedEntitiesAndSplitQueriesIssueSeparateCommands()
    {
        using SqliteTestDatabase database = new();
        ReadCommandObserver observer = new();
        await using NexoraDbContext context = database.CreateContext(interceptors: [observer]);
        IRepository<Organisation> repository = new Repository<Organisation>(context);
        ApplicationUser user = new() { FirstName = "Test", LastName = "User", UserTypeId = 2 };
        ApplicationRole role = context.Roles.Single(entity => entity.Name == SeedingConstants.Roles.OwnerName);
        Organisation organisation = new() { Name = "Tenant" };
        organisation.Memberships.Add(new OrganisationMembership { User = user });
        repository.Add(organisation);
        context.SaveChanges();
        context.ChangeTracker.Clear();

        Organisation loaded = Assert.Single(await repository.GetByAsSplitQueryAsync(
            entity => entity.Id == organisation.Id, include: query => query.Include(entity => entity.Memberships)));
        Assert.Single(loaded.Memberships);
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Equal(2, observer.Reads);

        Organisation tracked = repository.GetSingleBy(entity => entity.Id == organisation.Id,
            include: query => query.Include(nameof(Organisation.Memberships)), tracking: true)!;
        OrganisationMembership membership = Assert.Single(tracked.Memberships);
        Assert.Same(tracked, repository.GetById(organisation.Id));
        Assert.NotEmpty(context.ChangeTracker.Entries());

        IRepository<ApplicationUserRole> assignments = new Repository<ApplicationUserRole>(context);
        ApplicationUserRole assignment = assignments.Add(new ApplicationUserRole { UserId = membership.UserId, RoleId = role.Id, OrganisationMembershipId = membership.Id });
        context.SaveChanges();
        Assert.Same(assignment, await assignments.GetByIdAsync(assignment.Id));
    }

    [Fact]
    public async Task ProjectionAggregatesAndQueryCancellationUseTheProvider()
    {
        using SqliteTestDatabase database = new();
        ReadCommandObserver observer = new();
        await using NexoraDbContext context = database.CreateContext(interceptors: [observer]);
        IRepository<Organisation> repository = new Repository<Organisation>(context);
        repository.AddRange([new Organisation { Name = "One" }, new Organisation { Name = "Two", Active = false }]);
        context.SaveChanges();
        Assert.True(repository.Any(entity => !entity.Active));
        Assert.Equal(1, repository.Count(entity => entity.Active));
        Assert.Equal("One", Assert.Single(await repository.SelectAsync(entity => entity.Active, entity => entity.Name)));
        Assert.Equal(2, await repository.SumAsync(entity => entity.Name.Length - 1, entity => entity.Active));

        using CancellationTokenSource cancellation = new();
        Assert.True(await repository.AnyAsync(cancellationToken: cancellation.Token));
        Assert.Equal(cancellation.Token, observer.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.GetAllAsync(cancellationToken: cancellation.Token));
    }
}