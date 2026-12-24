using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Nexora.Data.Context;
using Nexora.Data.Extensions;
using Nexora.Data.Interfaces;

namespace Nexora.Data.Infrastructure.Auditing;

internal sealed class AuditSaveCoordinator
{
    private static readonly object Snapshot = new();
    private readonly NexoraDbContext _context;
    private readonly DbContextOptions<NexoraDbContext> _options;
    private readonly IAuditMetadataProvider _metadataProvider;
    private readonly ILogger<NexoraDbContext>? _logger;
    private readonly ConditionalWeakTable<object, object> _originalValues = new();
    private Guid? _unsafeTransactionId;

    internal AuditSaveCoordinator(NexoraDbContext context, DbContextOptions<NexoraDbContext> options, IAuditMetadataProvider metadataProvider, ILogger<NexoraDbContext>? logger)
    {
        _context = context;
        _options = options;
        _metadataProvider = metadataProvider;
        _logger = logger;
        context.ChangeTracker.Tracked += TrackOriginalValues;
    }

    internal int SaveChanges(bool acceptAllChangesOnSuccess, DateTime utcNow)
    {
        EntityEntry[] changes = _context.ChangeTracker.GetAuditableChanges();
        if (changes.Length == 0)
        {
            return _context.SaveWithoutAudit(acceptAllChangesOnSuccess);
        }

        IDbContextTransaction? existing = GetExistingTransaction();
        AuditTransaction transaction = new(existing ?? _context.Database.BeginTransaction(), ownsTransaction: existing is null);
        int count;
        try
        {
            transaction.CreateSavepoint();
            List<PendingAuditEntry> entries = changes.PrepareAuditEntries(HasOriginalValues);
            count = _context.SaveWithoutAudit(acceptAllChangesOnSuccess: false);
            if (entries.Count > 0)
            {
                transaction.WritingAudit = true;
                WriteAuditRows(transaction, entries, utcNow);
                transaction.WritingAudit = false;
            }

            transaction.Complete();
        }
        catch (Exception failure)
        {
            Exception? rollbackError = EndedByDeadlock(transaction, failure) ? null : CaptureCleanupError(transaction.Rollback);
            Exception? closeError = rollbackError is null ? null : CaptureCleanupError(() => MarkUnsafeAndGetConnection(transaction).Close());
            Exception? disposeError = CaptureCleanupError(transaction.Dispose);
            HandleFailedSave(transaction, failure, rollbackError, closeError, disposeError);
            throw;
        }

        transaction.Dispose();
        CompleteTracking(changes, acceptAllChangesOnSuccess);
        return count;
    }

    internal async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, DateTime utcNow, CancellationToken cancellationToken)
    {
        EntityEntry[] changes = _context.ChangeTracker.GetAuditableChanges();
        if (changes.Length == 0)
        {
            return await _context.SaveWithoutAuditAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        IDbContextTransaction? existing = GetExistingTransaction();
        AuditTransaction transaction = new(existing ?? await _context.Database.BeginTransactionAsync(cancellationToken), ownsTransaction: existing is null);
        int count;
        try
        {
            await transaction.CreateSavepointAsync(cancellationToken);
            List<PendingAuditEntry> entries = await changes.PrepareAuditEntriesAsync(HasOriginalValues, cancellationToken);
            count = await _context.SaveWithoutAuditAsync(acceptAllChangesOnSuccess: false, cancellationToken);
            if (entries.Count > 0)
            {
                transaction.WritingAudit = true;
                await WriteAuditRowsAsync(transaction, entries, utcNow, cancellationToken);
                transaction.WritingAudit = false;
            }

            await transaction.CompleteAsync(cancellationToken);
        }
        catch (Exception failure)
        {
            Exception? rollbackError = EndedByDeadlock(transaction, failure) ? null : await CaptureCleanupErrorAsync(transaction.RollbackAsync);
            Exception? closeError = rollbackError is null
                ? null : await CaptureCleanupErrorAsync(() => new ValueTask(MarkUnsafeAndGetConnection(transaction).CloseAsync()));
            Exception? disposeError = await CaptureCleanupErrorAsync(transaction.DisposeAsync);
            HandleFailedSave(transaction, failure, rollbackError, closeError, disposeError);
            throw;
        }

        await transaction.DisposeAsync();
        CompleteTracking(changes, acceptAllChangesOnSuccess);
        return count;
    }

    internal void EnsureActiveTransactionIsUsable()
    {
        if (_context.Database.CurrentTransaction is IDbContextTransaction transaction)
        {
            EnsureTransactionCanCommit(transaction);
        }
    }

    internal void EnsureTransactionCanCommit(IDbContextTransaction transaction)
    {
        if (_unsafeTransactionId == transaction.TransactionId)
        {
            throw new InvalidOperationException("The transaction cannot continue after audit rollback failed.");
        }
    }

    private IDbContextTransaction? GetExistingTransaction()
    {
        IDbContextTransaction? transaction = _context.Database.CurrentTransaction;
        if (transaction is null && (Transaction.Current is not null || _context.Database.GetEnlistedTransaction() is not null))
        {
            throw new InvalidOperationException("Audited saves require an EF Core transaction that can be shared with the audit writer.");
        }

        return transaction;
    }

    private void WriteAuditRows(AuditTransaction transaction, List<PendingAuditEntry> entries, DateTime utcNow)
    {
        using NexoraDbContext writer = new(_options);
        writer.Database.SetDbConnection(_context.Database.GetDbConnection(), contextOwnsConnection: false);
        writer.Database.UseTransaction(transaction.Transaction.GetDbTransaction());

        int outcomeId = writer.AuditOutcomes.GetSuccessAuditOutcomeId();
        writer.AuditTrails.AddRange(entries.CreateAuditTrails(_metadataProvider.GetMetadata(), outcomeId, utcNow));
        writer.SaveWithoutAudit(acceptAllChangesOnSuccess: true);
    }

    private async Task WriteAuditRowsAsync(AuditTransaction transaction, List<PendingAuditEntry> entries, DateTime utcNow, CancellationToken cancellationToken)
    {
        await using NexoraDbContext writer = new(_options);
        writer.Database.SetDbConnection(_context.Database.GetDbConnection(), contextOwnsConnection: false);
        await writer.Database.UseTransactionAsync(transaction.Transaction.GetDbTransaction(), cancellationToken);

        int outcomeId = await writer.AuditOutcomes.GetSuccessAuditOutcomeIdAsync(cancellationToken);
        writer.AuditTrails.AddRange(entries.CreateAuditTrails(_metadataProvider.GetMetadata(), outcomeId, utcNow));
        await writer.SaveWithoutAuditAsync(acceptAllChangesOnSuccess: true, cancellationToken);
    }

    private void TrackOriginalValues(object? sender, EntityTrackedEventArgs args)
    {
        _originalValues.Remove(args.Entry.Entity);
        if (args.FromQuery)
        {
            _originalValues.AddOrUpdate(args.Entry.Entity, Snapshot);
        }
    }

    internal void InvalidateOriginalValues() => _originalValues.Clear();

    private bool HasOriginalValues(object entity) => _originalValues.TryGetValue(entity, out _);

    private void CompleteTracking(EntityEntry[] changes, bool acceptAllChangesOnSuccess)
    {
        foreach (EntityEntry entry in changes)
        {
            if (entry.State == EntityState.Added)
            {
                _originalValues.AddOrUpdate(entry.Entity, Snapshot);
            }
        }

        if (acceptAllChangesOnSuccess)
        {
            _context.ChangeTracker.AcceptAllChanges();
        }
    }

    private bool EndedByDeadlock(AuditTransaction transaction, Exception failure)
    {
        if (!failure.ContainsSqlServerError(1205))
        {
            return false;
        }

        // SQL Server already rolled back the victim transaction and discarded its savepoints.
        _unsafeTransactionId = transaction.Transaction.TransactionId;
        return true;
    }

    private DbConnection MarkUnsafeAndGetConnection(AuditTransaction transaction)
    {
        _unsafeTransactionId = transaction.Transaction.TransactionId;
        return _context.Database.GetDbConnection();
    }

    private void HandleFailedSave(AuditTransaction transaction, Exception failure, Exception? rollbackError, Exception? closeError, Exception? disposeError)
    {
        _context.ChangeTracker.Clear();
        Exception[] cleanupErrors = new[] { rollbackError, closeError, disposeError }.OfType<Exception>().ToArray();
        if (cleanupErrors.Length > 0)
        {
            throw new AggregateException(new[] { failure }.Concat(cleanupErrors));
        }

        if (transaction.WritingAudit && failure is not OperationCanceledException)
        {
            _logger?.LogWarning("Audited save rolled back because mandatory audit history could not be persisted ({ExceptionType}).",
                failure.GetType().Name);
        }
    }

    private static Exception? CaptureCleanupError(Action cleanup)
    {
        try
        {
            cleanup();
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }

    private static async ValueTask<Exception?> CaptureCleanupErrorAsync(Func<ValueTask> cleanup)
    {
        try
        {
            await cleanup();
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }

    private sealed class AuditTransaction
    {
        private readonly bool _ownsTransaction;
        private string? _savepoint;

        internal AuditTransaction(IDbContextTransaction transaction, bool ownsTransaction)
        {
            Transaction = transaction;
            _ownsTransaction = ownsTransaction;
        }

        internal IDbContextTransaction Transaction { get; }
        internal bool WritingAudit { get; set; }

        internal void CreateSavepoint()
        {
            if (!_ownsTransaction && Transaction.SupportsSavepoints)
            {
                string name = CreateSavepointName();
                Transaction.CreateSavepoint(name);
                _savepoint = name;
            }
        }

        internal async Task CreateSavepointAsync(CancellationToken cancellationToken)
        {
            if (!_ownsTransaction && Transaction.SupportsSavepoints)
            {
                string name = CreateSavepointName();
                await Transaction.CreateSavepointAsync(name, cancellationToken);
                _savepoint = name;
            }
        }

        internal void Complete()
        {
            if (_ownsTransaction)
            {
                Transaction.Commit();
            }
            else if (_savepoint is not null)
            {
                Transaction.ReleaseSavepoint(_savepoint);
            }
        }

        internal Task CompleteAsync(CancellationToken cancellationToken) =>
            _ownsTransaction ? Transaction.CommitAsync(cancellationToken)
                : _savepoint is null ? Task.CompletedTask : Transaction.ReleaseSavepointAsync(_savepoint, cancellationToken);

        internal void Rollback()
        {
            if (_savepoint is null)
            {
                Transaction.Rollback();
            }
            else
            {
                Transaction.RollbackToSavepoint(_savepoint);
                Transaction.ReleaseSavepoint(_savepoint);
            }
        }

        internal async ValueTask RollbackAsync()
        {
            if (_savepoint is null)
            {
                await Transaction.RollbackAsync(CancellationToken.None);
            }
            else
            {
                await Transaction.RollbackToSavepointAsync(_savepoint, CancellationToken.None);
                await Transaction.ReleaseSavepointAsync(_savepoint, CancellationToken.None);
            }
        }

        internal void Dispose()
        {
            if (_ownsTransaction)
            {
                Transaction.Dispose();
            }
        }

        internal ValueTask DisposeAsync() => _ownsTransaction ? Transaction.DisposeAsync() : ValueTask.CompletedTask;

        private static string CreateSavepointName() => "Audit" + Guid.NewGuid().ToString("N")[..24];
    }
}