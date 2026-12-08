# Application Caching

`Nexora.Caching` is an independent project under `src/Shared/Infrastructure/Nexora.Caching/`. It provides a generic cache contract backed by Microsoft HybridCache. `Nexora.Api` calls `AddApplicationCaching` through its service registration extension. The registration provides one singleton `ICacheService`, implemented by `HybridCacheService` and available through the scoped `IServiceFactory`.

## Architecture

```mermaid
flowchart LR
    API["Nexora.Api"] --> Registration["AddApplicationCaching"]
    Registration --> Cache["ICacheService / HybridCacheService"]
    Registration --> Options["Caching configuration"]
    Cache --> Hybrid["Microsoft HybridCache"]
    Hybrid --> Local["Process-local cache"]
    Hybrid -->|DistributedEnabled| Redis[("Redis")]
```

| Operation | Behaviour |
| --- | --- |
| `GetOrCreate` | Returns a cached value or invokes the supplied factory on a miss. Factory exceptions propagate without a second invocation by the wrapper. |
| `Set` | Stores a value using the requested expiration, mode and tags. |
| `Remove` | Invalidates one key. |
| `RemoveByTag` | Logically invalidates all entries associated with a tag. Entries can remain in storage until expiration. |

`Hybrid` uses the process-local cache and the distributed cache when configured. `Local` disables distributed access. `Distributed` disables local caching and requires distributed caching to be enabled. That mode applies to reads and writes with entry options. Invalidation uses the configured HybridCache instance.

## Configuration

| Setting under `Caching` | Default |
| --- | --- |
| `Enabled` | `true` |
| `DefaultExpiration` | `00:10:00` |
| `DefaultLocalCacheExpiration` | `00:02:00` |
| `DistributedEnabled` | `false` |
| `RedisConnectionStringName` | `Redis` |
| `RedisConnectTimeout` | `00:00:01` |
| `RedisOperationTimeout` | `00:00:01` |
| `RedisConnectRetry` | `1` |

`CacheEntryOptions` can override either expiration and supply a mode and tags. Default expiration values must be positive, and the default local expiration cannot exceed the default overall expiration. With caching disabled, reads invoke their factory and mutations return without writing to the cache.

Redis registration requires `Caching__DistributedEnabled=true` and a connection string from the existing environment configuration. With the default connection name, the key is `ConnectionStrings__Redis`. The client uses the configured connect timeout, sync and async operation timeout, connection retries and a fail-fast backlog. Redis is optional for local startup.

## Application Integration

Application layers own cache keys, tags and policies. Keys and tags use the `nexora:v1:` prefix. Keys include every input that affects the result, including applicable identity, scope, filters, sorting and pagination. Applications cache response DTOs. Tracked entities and database contexts stay within the persistence scope.

Writers invalidate related keys or tags after successful database writes. Transactional writers invalidate after commit. `Set`, `Remove` and `RemoveByTag` log non-cancellation failures through `ILogger<HybridCacheService>` and the existing logging provider. Events identify the operation and exception type. Cancellation propagates to the caller.

```mermaid
sequenceDiagram
    participant App as Application service
    participant Cache as ICacheService
    participant Hybrid as Microsoft HybridCache
    participant DB as Persistence
    App->>Cache: GetOrCreate(key, factory, options)
    Cache->>Hybrid: GetOrCreateAsync
    alt Cache hit
        Hybrid-->>Cache: Cached DTO
    else Cache miss
        Hybrid->>App: Invoke factory
        App->>DB: Read data
        DB-->>App: Query result
        App-->>Hybrid: Response DTO
        Hybrid-->>Cache: Response DTO
    end
    Cache-->>App: Response DTO
    App->>DB: Execute write transaction
    alt Commit succeeds
        DB-->>App: Commit confirmed
        App->>Cache: RemoveByTag(tag)
        Cache->>Hybrid: RemoveByTagAsync
    else Write fails
        DB-->>App: Transaction rolled back
    end
```

## Implementation Status

The cache infrastructure is registered. Role and permission reads continue to use the database. The invalidation contract logs failures and returns without an acknowledgement, so a caller cannot infer that a stale entry was removed. Permission caching requires a separately verified strategy that bypasses or rejects cached privileges when invalidation cannot be confirmed.
