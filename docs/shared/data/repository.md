# Repository

## Responsibilities

`Repository<TEntity>` implements `IRepository<TEntity>` over the entity set in the scoped `NexoraDbContext`. The [Unit of Work](unit-of-work.md) caches the repository for each entity type and owns persistence.

| Operation | Behaviour |
| --- | --- |
| Add and AddRange | Stages entities. Async variants use EF Core's async add operations for generators that need database access. |
| Update and UpdateRange | Marks the supplied entities as modified. Async variants load by primary key or predicate and apply the supplied change to tracked entities. |
| Delete, DeleteById and DeleteRange | Stages deletion of supplied or matched entities. Async variants retrieve by primary key or predicate. A missing single match returns false. Predicate range operations return the number matched. |
| GetAll, GetBy and GetQueryable | Supports predicates, typed sorting, navigation includes, offset and limit, and configurable tracking. Query composition is deferred in `GetQueryable`. |
| GetById and GetSingleBy | Primary-key lookup supports single and composite keys through EF Core's tracked `Find`. `GetSingleBy` returns the first matching entity or null. |
| Last and LastAsync | Applies an explicit sort and appends the mapped primary key to break ties. |
| Split queries | `GetByAsSplitQueryAsync` and `GetSingleByAsSplitQueryAsync` separate collection navigation reads into multiple SQL queries. `GetQueryable` also exposes this option. |
| Pagination | `GetQueryable` supports application-side query composition. Both `GetPagedItemsAsync` overloads delegate to the shared `IQueryable.GetPagedItems` extension. [Pagination](pagination.md) |
| Aggregation and projection | Any, Count, decimal and integer sums, and typed projection translate through the provider. |

Query reads are untracked by default. Tracked reads support updates within the current unit. Navigation includes accept a query function, supporting typed `Include` and `ThenInclude` as well as string paths. Paged reads use the primary key as the default order and as a tie-breaker for supplied sorting. Count and page retrieval are separate statements, with snapshot consistency dependent on transaction isolation.

Writes remain in the change tracker until a save. Repository methods preserve EF Core tracking semantics and leave the context lifetime to the service scope. In-memory changes to supplied entities use synchronous staging methods. Async queries and writes that retrieve rows forward cancellation to EF Core.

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
    Caller->>Repo: Stage change
    Repo->>Context: Record entity state
    Caller->>Unit: SaveChangesAsync
    Unit->>Context: Persist tracked changes
    Context->>DB: Execute writes
    Context-->>Caller: Affected entry count
```
