using Microsoft.EntityFrameworkCore;
using Nexora.Data.Context;
using Nexora.Data.Pagination;
using Nexora.Data.Interfaces;
using Nexora.Data.Repository;
using Nexora.IntegrationTests.Data.Context;
using Nexora.Models.Entities.SubscriptionManagement;
using Nexora.Models.Pagination;
using Xunit;

namespace Nexora.IntegrationTests.Data.Pagination;

public class PaginationExtensionsTests
{
    [Fact]
    public async Task RequestedPageFiltersBeforeCountingAndUsesApprovedSortWithStableTies()
    {
        using SqliteTestDatabase database = new();
        ReadCommandObserver observer = new();
        await using NexoraDbContext context = database.CreateContext(interceptors: [observer]);
        IRepository<Organisation> repository = new Repository<Organisation>(context);
        repository.AddRange([
            new Organisation { Id = "b", Name = "Same" },
            new Organisation { Id = "a", Name = "Same" },
            new Organisation { Id = "c", Name = "Later" },
            new Organisation { Id = "d", Name = "Excluded", Active = false }
        ]);
        context.SaveChanges();
        context.ChangeTracker.Clear();
        TestParameters parameters = new() { PageNumber = 2, PageSize = 1, OrderBy = "name-desc", SearchTerm = "ignored" };
        using CancellationTokenSource cancellation = new();

        PagedList<Organisation> page = await repository.GetQueryable().AsNoTracking().Where(entity => entity.Active)
            .GetPagedItems(parameters, x => x.Id, x => x.OrderByDescending(entity => entity.Name), cancellation.Token);

        Assert.Equal("b", Assert.Single(page).Id);
        Assert.Equal(3, page.MetaData.TotalCount);
        Assert.Equal(3, page.MetaData.TotalPages);
        Assert.Equal(2, observer.Reads);
        Assert.Equal(cancellation.Token, observer.Token);
        Assert.Empty(context.ChangeTracker.Entries());

        PagedList<Organisation> empty = await repository.GetQueryable().Where(entity => entity.Name == "Missing").GetPagedItems(new TestParameters(), x => x.Id);
        Assert.Empty(empty);
        Assert.Equal(0, empty.MetaData.TotalCount);
        Assert.Equal(0, empty.MetaData.TotalPages);

        PagedList<Organisation> byId = await repository.GetQueryable().Where(x => x.Active)
            .GetPagedItems(new TestParameters { PageNumber = 2, PageSize = 1 }, x => x.Id);
        Assert.Equal("b", Assert.Single(byId).Id);

        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.GetQueryable().GetPagedItems(parameters, x => x.Id, x => x.OrderByDescending(entity => entity.Name), cancellation.Token));
    }

    [Fact]
    public async Task RequestedPageRejectsUnapprovedSortBeforeExecutingQueries()
    {
        using SqliteTestDatabase database = new();
        ReadCommandObserver observer = new();
        await using NexoraDbContext context = database.CreateContext(interceptors: [observer]);
        IRepository<Organisation> repository = new Repository<Organisation>(context);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.GetPagedItemsAsync(new TestParameters { OrderBy = "Name DESC" }));
        Assert.Equal(0, observer.Reads);
    }

    private sealed class TestParameters : RequestParameters
    {
    }
}