using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nexora.Data.Context;
using Nexora.Data.Extensions;
using Nexora.Data.Interfaces;
using Nexora.Data.Repository;

namespace Nexora.Data.UnitOfWork;

public sealed class UnitOfWork : IUnitOfWork
{
    private readonly NexoraDbContext _context;
    private readonly Dictionary<Type, object> _repositories = new();
    private IDbContextTransaction? _transaction;
    private bool _disposed;

    public UnitOfWork(NexoraDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    public bool UsesSqlServer => _context.Database.IsSqlServer();

    public Task AcquireRoleWriteLockAsync(string roleId, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _context.AcquireApplicationLockAsync($"Nexora:RoleWrite:{roleId.ToLowerInvariant()}", cancellationToken);
    }

    public Task AcquireRefreshTokenWriteLockAsync(string userId, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _context.AcquireApplicationLockAsync($"Nexora:RefreshTokenWrite:{userId.ToLowerInvariant()}", cancellationToken);
    }

    public bool HasActiveTransaction => _context.Database.CurrentTransaction is not null;

    public bool HasSerializableTransaction => _context.Database.CurrentTransaction?.GetDbTransaction().IsolationLevel == IsolationLevel.Serializable;

    public IRepository<TEntity> GetRepository<TEntity>() where TEntity : class
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Type type = typeof(TEntity);
        if (!_repositories.TryGetValue(type, out object? repository))
        {
            repository = new Repository<TEntity>(_context);
            _repositories.Add(type, repository);
        }

        return (IRepository<TEntity>)repository;
    }

    public int SaveChanges()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _context.SaveChanges();
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _context.SaveChangesAsync(cancellationToken);
    }

    public void DiscardChanges()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _context.ChangeTracker.Clear();
        _context.InvalidateAuditOriginalValues();
    }

    public Task<TResult> ExecuteWithStrategyAsync<TResult>(Func<Task<TResult>> action)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _context.Database.CreateExecutionStrategy().ExecuteAsync(action);
    }

    public Task BeginTransactionAsync(CancellationToken cancellationToken = default) =>
        BeginTransactionAsync(IsolationLevel.Unspecified, cancellationToken);

    public async Task BeginTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_transaction is not null || _context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("A transaction is already active.");
        }

        _transaction = await _context.Database.BeginTransactionAsync(isolationLevel, cancellationToken);
    }

    public async Task<IUnitOfWorkTransaction> BeginTransactionScopeAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken = default)
    {
        await BeginTransactionAsync(isolationLevel, cancellationToken);
        return new TransactionScope(this, _transaction!);
    }

    public Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        IDbContextTransaction transaction = _transaction
            ?? throw new InvalidOperationException("There is no active transaction to commit.");
        return CompleteTransactionAsync(transaction, commit: true, cancellationToken);
    }

    public Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _transaction is null ? Task.CompletedTask : CompleteTransactionAsync(_transaction, commit: false, cancellationToken);
    }

    public void Dispose()
    {
        RemoveOwnedTransaction()?.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        IDbContextTransaction? transaction = RemoveOwnedTransaction();
        if (transaction is not null)
        {
            await transaction.DisposeAsync();
        }
    }

    private IDbContextTransaction? RemoveOwnedTransaction()
    {
        _disposed = true;
        _repositories.Clear();
        IDbContextTransaction? transaction = _transaction;
        _transaction = null;
        if (transaction is not null)
        {
            _context.InvalidateAuditOriginalValues();
        }

        return transaction;
    }

    private async Task CompleteTransactionAsync(IDbContextTransaction transaction, bool commit, CancellationToken cancellationToken)
    {
        // Release ownership even if completion or provider cleanup fails.
        _transaction = null;
        try
        {
            if (commit)
            {
                _context.EnsureTransactionCanCommit(transaction);
                if (!ReferenceEquals(transaction, _context.Database.CurrentTransaction))
                {
                    throw new InvalidOperationException("The owned transaction is no longer active on the context.");
                }

                await transaction.CommitAsync(cancellationToken);
            }
            else
            {
                await transaction.RollbackAsync(cancellationToken);
                _context.InvalidateAuditOriginalValues();
            }
        }
        catch (Exception completionError)
        {
            _context.InvalidateAuditOriginalValues();
            try
            {
                await transaction.DisposeAsync();
            }
            catch (Exception cleanupError)
            {
                throw new AggregateException(completionError, cleanupError);
            }

            throw;
        }

        await transaction.DisposeAsync();
    }

    private sealed class TransactionScope : IUnitOfWorkTransaction
    {
        private readonly UnitOfWork _owner;
        private readonly IDbContextTransaction _transaction;
        private bool _completed;

        public TransactionScope(UnitOfWork owner, IDbContextTransaction transaction)
        {
            _owner = owner;
            _transaction = transaction;
        }

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            if (_completed || !ReferenceEquals(_owner._transaction, _transaction))
            {
                throw new InvalidOperationException("The transaction scope is no longer active.");
            }

            await _owner.CommitTransactionAsync(cancellationToken);
            _completed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (_completed)
            {
                return;
            }

            _completed = true;
            try
            {
                if (ReferenceEquals(_owner._transaction, _transaction))
                {
                    await _owner.RollbackTransactionAsync();
                }
            }
            finally
            {
                _owner.DiscardChanges();
            }
        }
    }
}