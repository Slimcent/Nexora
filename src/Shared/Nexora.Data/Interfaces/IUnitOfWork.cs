using System.Data;

namespace Nexora.Data.Interfaces;

public interface IUnitOfWork : IDisposable, IAsyncDisposable
{
    IRepository<TEntity> GetRepository<TEntity>() where TEntity : class;
    int SaveChanges();
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    void DiscardChanges();
    bool UsesSqlServer { get; }
    Task AcquireRoleWriteLockAsync(string roleId, CancellationToken cancellationToken);
    Task AcquireRefreshTokenWriteLockAsync(string userId, CancellationToken cancellationToken);
    bool HasActiveTransaction { get; }
    bool HasSerializableTransaction { get; }
    Task<TResult> ExecuteWithStrategyAsync<TResult>(Func<Task<TResult>> action);
    Task BeginTransactionAsync(CancellationToken cancellationToken = default);
    Task BeginTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken);
    Task<IUnitOfWorkTransaction> BeginTransactionScopeAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken = default);
    Task CommitTransactionAsync(CancellationToken cancellationToken = default);
    Task RollbackTransactionAsync(CancellationToken cancellationToken = default);
}