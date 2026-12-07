using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Nexora.Models.Pagination;

namespace Nexora.Data.Extensions;

public static class PaginationExtensions
{
    public static Task<PagedList<TEntity>> GetPagedItems<TEntity>(this IQueryable<TEntity> query, RequestParameters parameters, IReadOnlyDictionary<string, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>>? approvedSorts = null, CancellationToken cancellationToken = default)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(parameters);
        string? sortKey = parameters.OrderBy?.Trim();
        Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null;
        if (!string.IsNullOrEmpty(sortKey) && (approvedSorts is null || !approvedSorts.TryGetValue(sortKey, out orderBy) || orderBy is null))
        {
            throw new ArgumentException("OrderBy must identify an approved sort.", nameof(parameters));
        }

        return query.GetPagedItems(parameters.PageNumber, parameters.PageSize, orderBy, cancellationToken);
    }

    internal static async Task<PagedList<TEntity>> GetPagedItems<TEntity>(this IQueryable<TEntity> query, int pageNumber, int pageSize, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy, CancellationToken cancellationToken)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(query);
        int offset = PagedList<TEntity>.GetOffset(pageNumber, pageSize);
        IQueryable<TEntity> ordered = ApplyStableOrdering(orderBy is null ? query : orderBy(query));

        long totalCount = await query.LongCountAsync(cancellationToken);
        List<TEntity> items = await ordered.Skip(offset).Take(pageSize).ToListAsync(cancellationToken);
        return new PagedList<TEntity>(items, totalCount, pageNumber, pageSize);
    }

    internal static IQueryable<TEntity> ApplyStableOrdering<TEntity>(this IQueryable<TEntity> query) where TEntity : class
    {
        Expression source = query.Expression;
        while (source is MethodCallExpression call && call.Arguments.Count > 0)
        {
            source = call.Arguments[0];
        }

        IKey primaryKey = source is EntityQueryRootExpression root && root.EntityType.ClrType.IsAssignableFrom(typeof(TEntity))
            ? root.EntityType.FindPrimaryKey() ?? throw MissingKey<TEntity>()
            : throw MissingKey<TEntity>();

        Stack<MethodCallExpression> wrappers = new();
        Expression ordering = query.Expression;
        while (ordering is MethodCallExpression wrapper && PreservesOrdering(wrapper.Method))
        {
            wrappers.Push(wrapper);
            ordering = wrapper.Arguments[0];
        }

        bool ordered = ordering is MethodCallExpression orderedCall && IsOrdering(orderedCall.Method);
        if (!ordered)
        {
            ordering = query.Expression;
            wrappers.Clear();
        }

        ParameterExpression entity = Expression.Parameter(typeof(TEntity), "entity");
        foreach (IProperty property in primaryKey.Properties)
        {
            MethodCallExpression key = Expression.Call(typeof(EF), nameof(EF.Property), [property.ClrType], entity, Expression.Constant(property.Name));
            LambdaExpression selector = Expression.Lambda(key, entity);
            string method = ordered ? nameof(Queryable.ThenBy) : nameof(Queryable.OrderBy);
            ordering = Expression.Call(typeof(Queryable), method, [typeof(TEntity), property.ClrType], ordering, Expression.Quote(selector));
            ordered = true;
        }

        // Keep ThenBy directly above the existing order, with filters and includes still outside it.
        foreach (MethodCallExpression wrapper in wrappers)
        {
            Expression[] arguments = wrapper.Arguments.ToArray();
            arguments[0] = ordering;
            ordering = wrapper.Update(wrapper.Object, arguments);
        }

        return query.Provider.CreateQuery<TEntity>(ordering);
    }

    private static bool IsOrdering(System.Reflection.MethodInfo method) =>
        method.DeclaringType == typeof(Queryable) &&
        method.Name is nameof(Queryable.OrderBy) or nameof(Queryable.OrderByDescending) or nameof(Queryable.ThenBy) or nameof(Queryable.ThenByDescending);

    private static bool PreservesOrdering(System.Reflection.MethodInfo method) =>
        method.DeclaringType == typeof(EntityFrameworkQueryableExtensions) ||
        method.DeclaringType == typeof(RelationalQueryableExtensions) ||
        method.DeclaringType == typeof(Queryable) &&
        method.Name is nameof(Queryable.Where) or nameof(Queryable.AsQueryable) or nameof(Queryable.Skip) or nameof(Queryable.Take);

    private static InvalidOperationException MissingKey<TEntity>() =>
        new($"Stable pagination requires an EF Core entity query with a primary key for {typeof(TEntity).Name}.");
}
