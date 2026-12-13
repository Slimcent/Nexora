# Unit of Work

## Responsibilities

`UnitOfWork` implements `IUnitOfWork`. `AddNexoraData` registers it as a scoped service using the existing scoped `NexoraDbContext`. A dictionary keyed by entity type returns the same [repository](repository.md) for repeated requests within the unit. Different repositories in the same scope share the same context and change tracker.

| Operation | Behaviour |
| --- | --- |
| `GetRepository<TEntity>()` | Resolves or creates the repository for the entity type. |
| `SaveChanges()` and `SaveChangesAsync()` | Persists staged changes and applies the context's tracking metadata. |
| `BeginTransactionAsync()`, `CommitTransactionAsync()` and `RollbackTransactionAsync()` | Control the explicit transaction lifecycle. [Transaction behaviour](transactions.md) |
| `Dispose()` and `DisposeAsync()` | Release the owned transaction and repository cache. The dependency injection scope owns the context lifetime. |

Synchronous repository writes stage changes for a Unit of Work save. Asynchronous repository writes save all changes tracked by the shared context. A save inside an explicit transaction leaves that transaction active until the unit commits or rolls it back. Repositories and the unit share the context's single-operation execution model. Operations on the same unit execute sequentially. Once disposed, the unit rejects further operations.

Application modules retain their existing contract boundaries. The infrastructure interfaces in `Nexora.Data` serve consumers that already reference the persistence layer. Shared application contracts belong in a provider-independent abstraction if both modules need them.
