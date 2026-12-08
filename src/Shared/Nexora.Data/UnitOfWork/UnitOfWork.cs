using Microsoft.EntityFrameworkCore.Storage;
using Nexora.Data.Context;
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

    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_transaction is not null || _context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("A transaction is already active.");
        }

        _transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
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
}