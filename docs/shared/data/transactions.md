# Transactions

## Lifecycle

An explicit transaction belongs to one `UnitOfWork`. Beginning a transaction requires the context to have no active transaction. A second begin request fails. Multiple successful saves can execute within the same active transaction. Commit requires the original Unit of Work transaction to remain active on the context. Rollback without an owned transaction is a no-op.

```mermaid
sequenceDiagram
    participant Caller
    participant Unit as UnitOfWork
    participant Context as NexoraDbContext
    participant Audit as AuditSaveCoordinator
    participant DB as SQL Server
    Caller->>Unit: BeginTransactionAsync
    Unit->>DB: Open transaction through EF Core
    Caller->>Unit: SaveChangesAsync
    Unit->>Context: Persist tracked changes
    Context->>Audit: Coordinate audited save
    Audit->>DB: Persist business and audit rows in caller transaction
    alt Caller retains the operation
        Caller->>Unit: CommitTransactionAsync
        Unit->>DB: Commit
    else Caller discards the operation
        Caller->>Unit: RollbackTransactionAsync
        Unit->>DB: Roll back
    end
    Unit->>DB: Dispose transaction
```

## Resource ownership

For an audited save, `AuditSaveCoordinator` participates in the caller's EF transaction or starts a local one. Within a caller-owned transaction, a savepoint brackets both persistence phases when the provider supports savepoints. A failed operation rolls back to the savepoint, releases it and leaves earlier writes available for caller completion. If a savepoint is unavailable, the coordinator rolls back the full transaction on failure. If rollback or savepoint cleanup fails, it attempts to close the underlying connection and blocks further saves and Unit of Work commits on that transaction. Transaction cleanup uses an uncancelled token.

The coordinator clears tracked entries after a failed audited save and reports cleanup errors alongside the original error. It commits and disposes only local transactions. Audited saves require an EF-visible transaction and reject ambient or manually enlisted transactions that cannot be shared with the writer.

```mermaid
flowchart TD
    Save["Audited save"] --> Existing{"Caller transaction?"}
    Existing -->|Yes| Point["Create savepoint when supported"]
    Existing -->|No| Begin["Begin context-owned transaction"]
    Point --> Write["Persist business changes and audit rows"]
    Begin --> Write
    Write -->|Success| Finish["Commit owned transaction or return control to caller"]
    Write -->|Failure| Rollback["Roll back to savepoint or roll back transaction"]
```

Commit and rollback forward the cancellation token and release transaction resources on completion or failure. Provider errors propagate to the caller. If completion and cleanup both fail, the operation reports both exceptions. Synchronous and asynchronous disposal release any remaining transaction, allowing the provider to roll back uncommitted changes.

Unit of Work rollback invalidates cached audit baselines while preserving EF's in-memory entity state. A subsequent audited change reloads its database baseline. Retrying a rolled-back operation still requires a fresh scope or explicit reconciliation of the business entities. `BeginTransactionScopeAsync` provides explicit commit and rolls back and discards tracked state on disposal when commit has not completed.

Foundation seeding owns one serializable transaction for the entire pending batch. Inside the provider's execution strategy it acquires a single transaction-owned SQL Server application lock through a parameterised command on the active connection and rereads completion history. No-tracking lookup projections belong to that transaction attempt and are discarded on retry. All pending lookup changes and completion rows commit together. A failure rolls back the batch and leaves earlier committed versions intact. A retry-enabled strategy verifies an uncertain commit against committed SeedHistory after the attempted transaction has been disposed. EF migrations execute separately under EF's own transaction handling. [Foundation reference-data seeding](seeding.md)
