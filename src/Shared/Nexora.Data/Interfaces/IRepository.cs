using System.Linq.Expressions;
using Nexora.Models.Pagination;

namespace Nexora.Data.Interfaces;

public interface IRepository<TEntity> where TEntity : class
{
    TEntity Add(TEntity entity);

    Task<TEntity> AddAsync(TEntity entity, CancellationToken cancellationToken = default);

    void AddRange(IEnumerable<TEntity> entities);

    Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);

    TEntity Update(TEntity entity);

    Task<TEntity> UpdateAsync(TEntity entity, CancellationToken cancellationToken = default);

    Task<TEntity?> UpdateAsync(object id, Action<TEntity> update, CancellationToken cancellationToken = default);

    Task<TEntity?> UpdateAsync(object?[] keyValues, Action<TEntity> update, CancellationToken cancellationToken = default);

    void UpdateRange(IEnumerable<TEntity> entities);

    Task UpdateRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);

    Task<int> UpdateRangeAsync(Expression<Func<TEntity, bool>> predicate, Action<TEntity> update, CancellationToken cancellationToken = default);

    bool Delete(TEntity entity);

    Task<bool> DeleteAsync(TEntity entity, CancellationToken cancellationToken = default);

    bool Delete(Expression<Func<TEntity, bool>> predicate);

    Task<bool> DeleteAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);

    bool DeleteById(object id);

    bool DeleteById(object?[] keyValues);

    Task<bool> DeleteByIdAsync(object id, CancellationToken cancellationToken = default);

    Task<bool> DeleteByIdAsync(object?[] keyValues, CancellationToken cancellationToken = default);

    void DeleteRange(IEnumerable<TEntity> entities);

    Task DeleteRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);

    int DeleteRange(Expression<Func<TEntity, bool>> predicate);

    Task<int> DeleteRangeAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);

    IReadOnlyList<TEntity> GetAll(Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false);

    Task<List<TEntity>> GetAllAsync(Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default);

    IReadOnlyList<TEntity> GetBy(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false);

    Task<List<TEntity>> GetByAsync(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default);

    TEntity? GetById(object id);

    TEntity? GetById(object?[] keyValues);

    Task<TEntity?> GetByIdAsync(object id, CancellationToken cancellationToken = default);

    Task<TEntity?> GetByIdAsync(object?[] keyValues, CancellationToken cancellationToken = default);

    TEntity? GetSingleBy(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false);

    Task<TEntity?> GetSingleByAsync(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default);

    TEntity? Last(Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>> orderBy, Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false);

    Task<TEntity?> LastAsync(Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>> orderBy, Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default);

    IQueryable<TEntity> GetQueryable(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, bool splitQuery = false);

    Task<List<TEntity>> GetByAsSplitQueryAsync(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default);

    Task<TEntity?> GetSingleByAsSplitQueryAsync(Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, int? skip = null, int? take = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<TEntity> Items, long TotalCount)> GetPagedItemsAsync(int pageNumber, int pageSize, Expression<Func<TEntity, bool>>? predicate = null, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>? orderBy = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default);

    Task<PagedList<TEntity>> GetPagedItemsAsync(RequestParameters parameters, Expression<Func<TEntity, bool>>? predicate = null, IReadOnlyDictionary<string, Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>>? approvedSorts = null, Func<IQueryable<TEntity>, IQueryable<TEntity>>? include = null, bool tracking = false, CancellationToken cancellationToken = default);

    bool Any(Expression<Func<TEntity, bool>>? predicate = null);

    Task<bool> AnyAsync(Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default);

    long Count(Expression<Func<TEntity, bool>>? predicate = null);

    Task<long> CountAsync(Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default);

    Task<decimal> SumAsync(Expression<Func<TEntity, decimal>> selector, Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default);

    Task<int> SumAsync(Expression<Func<TEntity, int>> selector, Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default);

    Task<long> SumAsync(Expression<Func<TEntity, long>> selector, Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default);

    Task<List<TResult>> SelectAsync<TResult>(Expression<Func<TEntity, TResult>> selector, CancellationToken cancellationToken = default);

    Task<List<TResult>> SelectAsync<TResult>(Expression<Func<TEntity, bool>> predicate, Expression<Func<TEntity, TResult>> selector, CancellationToken cancellationToken = default);
}