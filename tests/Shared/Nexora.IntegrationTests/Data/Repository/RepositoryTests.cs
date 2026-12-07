using Microsoft.EntityFrameworkCore;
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
    public async Task WritesStageChangesUntilContextSaves()
    {
        using SqliteTestDatabase database = new();
        await using NexoraDbContext context = database.CreateContext();
        IRepository<Organisation> repository = new Repository<Organisation>(context);
        Organisation first = new() { Name = "First" };
        Organisation second = new() { Name = "Second" };
        Organisation third = new() { Name = "Third" };
        Assert.Same(first, await repository.AddAsync(first));
        await repository.AddRangeAsync([second, third]);
        repository.AddRange([new Organisation { Name = "Fourth" }]);
        Assert.Equal(EntityState.Added, context.Entry(first).State);
        Assert.Equal(0, await repository.CountAsync());
        Assert.Equal(4, await context.SaveChangesAsync());

        Assert.Same(first, await repository.UpdateAsync(first.Id, entity => entity.Name = "Edited"));
        Assert.Equal(1, await repository.UpdateRangeAsync(entity => entity.Id == second.Id, entity => entity.Name = "Batch"));
        Assert.True(await repository.DeleteByIdAsync(third.Id));
        Assert.False(await repository.DeleteAsync(entity => entity.Name == "Missing"));
        Assert.Equal(4, await repository.CountAsync());
        Assert.Equal(3, await context.SaveChangesAsync());
        Assert.Equal("Edited", repository.GetSingleBy(entity => entity.Id == first.Id)!.Name);
        Assert.Equal("Batch", (await repository.GetByIdAsync(second.Id))!.Name);
        Assert.Null(repository.GetById(third.Id));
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
        ApplicationRole role = context.Roles.Single(entity => entity.Name == "Owner");
        Organisation organisation = new() { Name = "Tenant" };
        organisation.Memberships.Add(new OrganisationMembership { User = user, Role = role });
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
        ApplicationUserRole assignment = assignments.Add(new ApplicationUserRole { UserId = membership.UserId, RoleId = membership.RoleId });
        context.SaveChanges();
        Assert.Same(assignment, await assignments.GetByIdAsync([membership.UserId, membership.RoleId]));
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
