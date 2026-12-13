# Repository

## Responsibilities

`Repository<TEntity>` implements `IRepository<TEntity>` over the entity set in the scoped `NexoraDbContext`. The [Unit of Work](unit-of-work.md) caches repositories by entity type and manages explicit transactions.

| Operation | Behaviour |
| --- | --- |
| Add and AddRange | Synchronous methods stage additions. Asynchronous variants add and save through the shared context. |
| Update and UpdateRange | Synchronous methods stage updates. Tracked entities retain EF Core change detection and original concurrency values. Detached entities attach as modified using the supplied values, including their original concurrency tokens. Asynchronous variants accept entities directly or apply a callback to matching records and save once. |
| Delete, DeleteById and DeleteRange | Synchronous methods stage deletions. Asynchronous variants accept entities directly or retrieve by key or predicate, then delete and save when records match. A missing single match returns false. Predicate range operations return the number matched. |
| GetAll, GetBy and GetQueryable | Supports predicates, typed sorting, navigation includes, offset and limit, and configurable tracking. Query composition is deferred in `GetQueryable`. |
| GetById and GetSingleBy | Primary-key lookup supports single and composite keys through EF Core's tracked `Find`. `GetSingleBy` returns the first matching entity or null. |
| Last and LastAsync | Applies an explicit sort and appends the mapped primary key to break ties. |
| Split queries | `GetByAsSplitQueryAsync` and `GetSingleByAsSplitQueryAsync` separate collection navigation reads into multiple SQL queries. `GetQueryable` also exposes this option. |
| Pagination | `GetQueryable` supports application-side query composition. Both `GetPagedItemsAsync` overloads use the shared offset page reader and mapped primary-key ordering. [Pagination](pagination.md) |
| Aggregation and projection | Any, Count, decimal and integer sums, and typed projection translate through the provider. Projection accepts a selector with an optional predicate via its overloads. |

Query reads are untracked by default. Tracked reads support updates within the current unit. Navigation includes accept a query function, supporting typed `Include` and `ThenInclude` as well as string paths. Paged reads use the primary key as the default order and as a tie-breaker for supplied sorting. Count and page retrieval are separate statements, with snapshot consistency dependent on transaction isolation.

Asynchronous writes pass cancellation to EF Core and save all pending changes in the shared context, including changes staged through other repositories. Synchronous writes support staging several changes for one explicit Unit of Work save. Read methods only query or return tracked entities. Repository saves participate in any active explicit transaction. The Unit of Work controls commit and rollback.

## Repository interaction

```mermaid
sequenceDiagram
    participant Caller
    participant Unit as UnitOfWork
    participant Repo as Repository
    participant Context as NexoraDbContext
    participant DB as SQL Server
    Caller->>Unit: Get repository
    Unit-->>Caller: Scoped repository for entity type
    alt Synchronous staging
        Caller->>Repo: Stage change
        Repo->>Context: Record entity state
        Caller->>Unit: SaveChangesAsync
        Unit->>Context: Persist tracked changes
    else Asynchronous write
        Caller->>Repo: AddRangeAsync
        Repo->>Context: Stage records and call SaveChangesAsync
    end
    Context->>DB: Execute writes
    opt Explicit transaction
        Caller->>Unit: Commit or roll back
        Unit->>DB: Complete transaction
    end
```
