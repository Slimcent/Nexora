using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Nexora.Data.Context;
using Nexora.Data.Pagination;
using Nexora.Data.Interfaces;
using Nexora.Models.Pagination;

namespace Nexora.Data.Repository;

public sealed class Repository<TEntity> : IRepository<TEntity> where TEntity : class
{
    private readonly NexoraDbContext _context;
    private readonly DbSet<TEntity> _entities;

    public Repository(NexoraDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _entities = context.Set<TEntity>();
    }

    public TEntity Add(TEntity entity) => _entities.Add(entity).Entity;

    public async Task<TEntity> AddAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TEntity added = (await _entities.AddAsync(entity, cancellationToken)).Entity;
        await _context.SaveChangesAsync(cancellationToken);
        return added;
    }

    public void AddRange(IEnumerable<TEntity> entities) => _entities.AddRange(entities);

    public async Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _entities.AddRangeAsync(entities, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public TEntity Update(TEntity entity)
    {
        EntityEntry<TEntity> entry = _entities.Entry(entity);
        if (entry.State == EntityState.Detached)
        {
            entry.State = EntityState.Modified;
        }

        return entity;
    }

    public async Task<TEntity> UpdateAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Update(entity);
        await _context.SaveChangesAsync(cancellationToken);
        return entity;
    }

    public Task<TEntity?> UpdateAsync(object id, Action<TEntity> update, CancellationToken cancellationToken = default) =>
        UpdateAsync([id], update, cancellationToken);

    public async Task<TEntity?> UpdateAsync(object?[] keyValues, Action<TEntity> update, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        TEntity? entity = await GetByIdAsync(keyValues, cancellationToken);
        if (entity is not null)
        {
            update(entity);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return entity;
    }

    public void UpdateRange(IEnumerable<TEntity> entities)
    {
        foreach (TEntity entity in entities)
        {
            Update(entity);
        }
    }

    public async Task UpdateRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        UpdateRange(entities);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> UpdateRangeAsync(Expression<Func<TEntity, bool>> predicate, Action<TEntity> update, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        List<TEntity> entities = await GetByAsync(predicate, tracking: true, cancellationToken: cancellationToken);
        if (entities.Count > 0)
        {
            entities.ForEach(update);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return entities.Count;
    }

    public bool Delete(TEntity entity)
    {
        _entities.Remove(entity);
        return true;
    }

    public Task<bool> DeleteAsync(TEntity entity, CancellationToken cancellationToken = default) =>
        DeleteAndSaveAsync(entity, cancellationToken);

    public bool Delete(Expression<Func<TEntity, bool>> predicate) =>
        GetSingleBy(predicate, tracking: true) is TEntity entity && Delete(entity);

    public async Task<bool> DeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
    {
        TEntity? entity = await GetSingleByAsync(predicate, tracking: true, cancellationToken: cancellationToken);
        return await DeleteAndSaveAsync(entity, cancellationToken);
    }

    public bool DeleteById(object id) => DeleteById([id]);

    public bool DeleteById(object?[] keyValues) => GetById(keyValues) is TEntity entity && Delete(entity);

    public Task<bool> DeleteByIdAsync(object id, CancellationToken cancellationToken = default) => DeleteByIdAsync([id], cancellationToken);

    public async Task<bool> DeleteByIdAsync(object?[] keyValues, CancellationToken cancellationToken = default) =>
        await DeleteAndSaveAsync(await GetByIdAsync(keyValues, cancellationToken), cancellationToken);

    public void DeleteRange(IEnumerable<TEntity> entities) => _entities.RemoveRange(entities);

    public async Task DeleteRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DeleteRange(entities);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public int DeleteRange(Expression<Func<TEntity, bool>> predicate)
    {
        IReadOnlyList<TEntity> entities = GetBy(predicate, tracking: true);
        DeleteRange(entities);
        return entities.Count;
    }

    public async Task<int> DeleteRangeAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
    {
        List<TEntity> entities = await GetByAsync(predicate, tracking: true, cancellationToken: cancellationToken);
        if (entities.Count > 0)
        {
            DeleteRange(entities);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return entities.Count;
    }

    public IReadOnlyList<TEntity> GetAll(Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false) =>
        GetBy(orderBy: orderBy, include: include, tracking: tracking);

    public Task<List<TEntity>> GetAllAsync(Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default) =>
        GetByAsync(orderBy: orderBy, include: include, tracking: tracking, cancellationToken: cancellationToken);

    public IReadOnlyList<TEntity> GetBy(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false) =>
        GetQueryable(predicate, orderBy, skip, take, include, tracking).ToList();

    public Task<List<TEntity>> GetByAsync(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default) =>
        GetQueryable(predicate, orderBy, skip, take, include, tracking).ToListAsync(cancellationToken);

    public TEntity? GetById(object id) => GetById([id]);

    public TEntity? GetById(object?[] keyValues) => _entities.Find(keyValues);

    public Task<TEntity?> GetByIdAsync(object id, CancellationToken cancellationToken = default) => GetByIdAsync([id], cancellationToken);

    public Task<TEntity?> GetByIdAsync(object?[] keyValues, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _entities.FindAsync(keyValues, cancellationToken).AsTask();
    }

    public TEntity? GetSingleBy(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false) =>
        GetQueryable(predicate, orderBy, skip, take, include, tracking).FirstOrDefault();

    public Task<TEntity?> GetSingleByAsync(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default) =>
        GetQueryable(predicate, orderBy, skip, take, include, tracking).FirstOrDefaultAsync(cancellationToken);

    public TEntity? Last(Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>> orderBy, Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false)
    {
        ArgumentNullException.ThrowIfNull(orderBy);
        return ApplyOrdering(GetQueryable(predicate, include: include, tracking: tracking), orderBy, stabilise: true).LastOrDefault();
    }

    public Task<TEntity?> LastAsync(Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>> orderBy, Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderBy);
        return ApplyOrdering(GetQueryable(predicate, include: include, tracking: tracking), orderBy, stabilise: true).LastOrDefaultAsync(cancellationToken);
    }

    public IQueryable<TEntity> GetQueryable(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, bool splitQuery = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skip.GetValueOrDefault());
        ArgumentOutOfRangeException.ThrowIfNegative(take.GetValueOrDefault());

        IQueryable<TEntity> query = Filter(predicate);
        query = include is null ? query : include(query);
        query = tracking ? query.AsTracking() : query.AsNoTracking();
        query = splitQuery ? query.AsSplitQuery() : query;
        query = ApplyOrdering(query, orderBy, stabilise: skip.HasValue || take.HasValue);
        query = skip.HasValue ? query.Skip(skip.Value) : query;
        return take.HasValue ? query.Take(take.Value) : query;
    }

    public Task<List<TEntity>> GetByAsSplitQueryAsync(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default) =>
        GetQueryable(predicate, orderBy, skip, take, include, tracking, splitQuery: true).ToListAsync(cancellationToken);

    public Task<TEntity?> GetSingleByAsSplitQueryAsync(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default) =>
        GetQueryable(predicate, orderBy, skip, take, include, tracking, splitQuery: true).FirstOrDefaultAsync(cancellationToken);

    public async Task<(IReadOnlyList<TEntity> Items, long TotalCount)> GetPagedItemsAsync(int pageNumber, int pageSize, Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default)
    {
        IQueryable<TEntity> query = GetQueryable(predicate, include: include, tracking: tracking);
        PagedList<TEntity> page = await PaginationExtensions.ReadPageAsync(query, OrderByPrimaryKey(query, orderBy), pageNumber, pageSize, cancellationToken);
        return (page, page.MetaData.TotalCount);
    }

    public Task<PagedList<TEntity>> GetPagedItemsAsync(RequestParameters parameters, Expression<Func<TEntity, bool>>? predicate = null, IReadOnlyDictionary<string, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>>? approvedSorts = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null;
        if (!string.IsNullOrWhiteSpace(parameters.OrderBy)
            && (approvedSorts is null || !approvedSorts.TryGetValue(parameters.OrderBy.Trim(), out orderBy) || orderBy is null))
        {
            throw new ArgumentException("OrderBy must identify an approved sort.", nameof(parameters));
        }

        IQueryable<TEntity> query = GetQueryable(predicate, include: include, tracking: tracking);
        return PaginationExtensions.ReadPageAsync(query, OrderByPrimaryKey(query, orderBy), parameters.PageNumber, parameters.PageSize, cancellationToken);
    }

    public bool Any(Expression<Func<TEntity, bool>>? predicate = null) => Filter(predicate).Any();

    public Task<bool> AnyAsync(Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default) =>
        Filter(predicate).AnyAsync(cancellationToken);

    public long Count(Expression<Func<TEntity, bool>>? predicate = null) => Filter(predicate).LongCount();

    public Task<long> CountAsync(Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default) =>
        Filter(predicate).LongCountAsync(cancellationToken);

    public Task<decimal> SumAsync(Expression<Func<TEntity, decimal>> selector, Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default) =>
        Filter(predicate).SumAsync(selector, cancellationToken);

    public Task<int> SumAsync(Expression<Func<TEntity, int>> selector, Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default) =>
        Filter(predicate).SumAsync(selector, cancellationToken);

    public Task<long> SumAsync(Expression<Func<TEntity, long>> selector, Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default) =>
        Filter(predicate).SumAsync(selector, cancellationToken);

    public Task<List<TResult>> SelectAsync<TResult>(Expression<Func<TEntity, TResult>> selector, CancellationToken cancellationToken = default) =>
        GetQueryable().Select(selector).ToListAsync(cancellationToken);

    public Task<List<TResult>> SelectAsync<TResult>(Expression<Func<TEntity, bool>> predicate, Expression<Func<TEntity, TResult>> selector, CancellationToken cancellationToken = default) =>
        GetQueryable(predicate).Select(selector).ToListAsync(cancellationToken);

    private async Task<bool> DeleteAndSaveAsync(TEntity? entity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (entity is null)
        {
            return false;
        }

        Delete(entity);
        await _context.SaveChangesAsync(cancellationToken);
        return true;
    }

    private IQueryable<TEntity> Filter(Expression<Func<TEntity, bool>>? predicate) =>
        predicate is null ? _entities : _entities.Where(predicate);

    private IQueryable<TEntity> ApplyOrdering(IQueryable<TEntity> query, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy, bool stabilise) =>
        stabilise ? OrderByPrimaryKey(query, orderBy) : orderBy is null ? query : orderBy(query);

    private IOrderedQueryable<TEntity> OrderByPrimaryKey(IQueryable<TEntity> query, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy)
    {
        IKey primaryKey = _context.Model.FindEntityType(typeof(TEntity))?.FindPrimaryKey()
            ?? throw new InvalidOperationException($"Stable ordering requires a primary key for {typeof(TEntity).Name}.");
        IOrderedQueryable<TEntity>? ordered = orderBy?.Invoke(query);
        foreach (IProperty property in primaryKey.Properties)
        {
            string key = property.Name;
            ordered = ordered is null ? query.OrderBy(x => EF.Property<object>(x, key)) : ordered.ThenBy(x => EF.Property<object>(x, key));
        }

        return ordered!;
    }
}