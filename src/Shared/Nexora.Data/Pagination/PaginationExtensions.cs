using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Nexora.Models.Pagination;

namespace Nexora.Data.Pagination;

public static class PaginationExtensions
{
    public static Task<PagedList<TEntity>> GetPagedItems<TEntity, TKey>(this IQueryable<TEntity> query, RequestParameters request,
        Expression<Func<TEntity, TKey>> stableKey, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null,
        CancellationToken cancellationToken = default) where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(stableKey);

        IOrderedQueryable<TEntity> ordered = orderBy is null ? query.OrderBy(stableKey) : orderBy(query).ThenBy(stableKey);
        return ReadPageAsync(query, ordered, request.PageNumber, request.PageSize, cancellationToken);
    }

    internal static async Task<PagedList<TEntity>> ReadPageAsync<TEntity>(IQueryable<TEntity> query, IOrderedQueryable<TEntity> ordered,
        int pageNumber, int pageSize, CancellationToken cancellationToken) where TEntity : class
    {
        int offset = PagedList<TEntity>.GetOffset(pageNumber, pageSize);
        long totalCount = await query.LongCountAsync(cancellationToken);
        List<TEntity> items = await ordered.Skip(offset).Take(pageSize).ToListAsync(cancellationToken);
        return new PagedList<TEntity>(items, totalCount, pageNumber, pageSize);
    }
}