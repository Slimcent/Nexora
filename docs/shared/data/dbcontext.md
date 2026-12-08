# Database context

`NexoraDbContext` extends the ASP.NET Core Identity context with Nexora's user, role and claim types. It exposes the shared domain sets and applies the Fluent API configurations in `Nexora.Models` after Identity's base mapping. The API service scope owns context disposal.

## Database configuration

The SQL Server provider uses `ConnectionStrings:Nexora` and optional fields from `DatabaseConfig`. `DatabaseConnStringBuilder` validates the host, database name and applicable credentials before opening a connection. Nonblank `Database:Host` and `Database:Name` override the corresponding connection-string values. A complete `Database:Username` and `Database:Password` pair selects SQL password authentication. Integrated Security accepts a connection string without credentials.

The API reads its ignored `.env` file in Development and adds the values as configuration defaults. Environment variables, user secrets, JSON settings and command-line overrides retain priority over the local file. EF tooling uses the same API startup path. The tracked `.env.example` records the `ConnectionStrings__Nexora` key, the LocalDB database `NexoraDb` and the optional database override keys. [SQL Server migrations](migrations.md)

## Save responsibilities

| Component | Responsibility |
| --- | --- |
| `NexoraDbContext` | Owns the model and EF save entry points. Resolves the UTC save time, delegates tracking and auditing, and exposes the base EF persistence path internally. |
| `LookupProtectionHelper` | Validates tracked lookup writes against stored codes and protection flags. |
| `TrackerHelper` | Applies creation and modification metadata through `ITracker`. |
| `AuditSaveCoordinator` | Coordinates auditing for one context, including persisted baseline tracking, audit persistence and transaction cleanup. |
| `UnitOfWork` | Shares the scoped context across repositories, completes caller-owned transactions and invalidates audit baselines after rollback. |

```mermaid
flowchart LR
    UOW["Unit of Work or direct caller"] --> Context["NexoraDbContext save entry point"]
    Context --> Protection["LookupProtectionHelper"]
    Protection --> Tracker["TrackerHelper"]
    Tracker --> Coordinator["AuditSaveCoordinator"]
    Coordinator --> EF["Base EF persistence"]
    Coordinator --> Writer["Audit writer"]
    Writer --> EF
```

Both entry points validate lookup writes before tracking and audit capture. Synchronous saves use synchronous EF operations, and asynchronous saves forward the cancellation token. Audited saves return the business write count. The caller's `acceptAllChangesOnSuccess` value controls when the business tracker accepts its changes. [Tracking](tracking.md) · [Automatic entity auditing](auditing.md) · [Transaction ownership](transactions.md)

## System-defined lookup protection

`ISystemLookup` applies to Gender, UserType, RoleType, ApplicationRole, AuditOutcome, QrCodeType, SubscriptionStatus, InvoiceStatus and PaymentStatus. Both save paths read persisted values for modified or deleted records, including detached writes. A protected record rejects deletion, a change to its code or removal of protection with `ConflictException`. Inserts and permitted non-code updates use normal tracking and auditing. Custom records remain editable under their existing database constraints. EF checks the persisted protection flag for concurrent changes when issuing updates or deletes.

Direct SQL and EF Core bulk operations such as `ExecuteUpdate` and `ExecuteDelete` bypass the DbContext save pipeline.
