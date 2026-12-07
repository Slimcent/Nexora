# Transactions

## Lifecycle

An explicit transaction belongs to one `UnitOfWork`. Beginning a transaction requires the context to have no active transaction. A second begin request fails. Save operations execute within the active transaction and leave it open. Commit requires an active transaction. Rollback without one is a no-op.

```mermaid
sequenceDiagram
    participant Caller
    participant Unit as UnitOfWork
    participant Context as NexoraDbContext
    participant DB as SQL Server
    Caller->>Unit: BeginTransactionAsync
    Unit->>DB: Open transaction through EF Core
    Caller->>Unit: SaveChangesAsync
    Unit->>Context: Persist tracked changes
    Context->>DB: Execute writes in active transaction
    alt Successful operation
        Caller->>Unit: CommitTransactionAsync
        Unit->>DB: Commit
    else Cancelled or failed operation
        Caller->>Unit: RollbackTransactionAsync
        Unit->>DB: Roll back
    end
    Unit->>DB: Dispose transaction
```

## Resource ownership

Commit and rollback forward the cancellation token and release transaction resources on completion or failure. Provider errors propagate to the caller. If completion and cleanup both fail, the operation reports both exceptions. Synchronous and asynchronous disposal release any remaining transaction, allowing the provider to roll back uncommitted changes.

Rollback affects database state. It leaves in-memory entity state and any changes accepted by a prior save intact. A fresh scope or explicit state reconciliation is necessary before retrying a rolled-back operation. The unit exposes no nested transactions or independent transaction manager.
