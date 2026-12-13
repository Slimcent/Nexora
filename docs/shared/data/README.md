# Persistence foundation

## Overview

`NexoraDbContext` connects the shared entity model to SQL Server. [Database context](dbcontext.md)

## Components and dependencies

| Component | Responsibility |
| --- | --- |
| `Nexora.Models` | Defines entities, `ITracker`, Fluent API mappings and HTTP-independent claims extensions. |
| `Nexora.Data` | Owns the scoped context, SQL Server registration, `ICurrentUser`, HTTP current-user resolution and entity tracking. |
| `Nexora.Api` | Composes the data layer and registers API concerns, including authorisation and OpenAPI. |

```mermaid
flowchart LR
    API["Nexora.Api"] --> DATA["Nexora.Data"]
    DATA --> MODELS["Nexora.Models"]
    DATA --> SQL[("SQL Server")]
```

`AddNexoraData` registers the scoped context and `ICurrentUser`, the HTTP context accessor, the scoped audit metadata provider and the system time provider. SQL Server options resolve the connection string and optional database overrides when the context is resolved. Sensitive-data logging is disabled. [Database configuration](dbcontext.md#database-configuration)

## Current-user resolution

`ICurrentUser` exposes `UserId`, `Username` and `IsAuthenticated`. `HttpCurrentUser` uses `ClaimsPrincipalExtensions` to resolve claims from authenticated identities, including the legacy `Id` claim and the standard name identifier. A populated legacy identifier takes precedence. Username and role resolution respect configured claim types. An anonymous request or missing HTTP context produces no identifier or username.

The context can be constructed without `ICurrentUser`. Background operations and tests can supply an implementation independently of HTTP. Tracking applies identity metadata only for an authenticated current user with a non-blank identifier.

## Save lifecycle

The database context delegates tracking and transactional auditing. [Tracking](tracking.md) · [Automatic entity auditing](auditing.md) · [EF Core interceptors](interceptors.md)

## Repository and Unit of Work

`Repository<TEntity>` provides reusable queries, synchronous staging and asynchronous persistence. `UnitOfWork` caches repositories and controls explicit saves and transactions. The service scope owns context disposal. [Repository](repository.md) · [Unit of Work](unit-of-work.md) · [Transactions](transactions.md)

## Tests

The shared integration project mirrors production components under `tests/Shared/Nexora.IntegrationTests/Data/`.

| Directory | Coverage |
| --- | --- |
| `Data/Context` | Scoped context registration, SQL Server mappings and DDL generation without a live server. |
| `Data/Extensions` | Query pagination, approved sorting, filtering, metadata and cancellation. |
| `Data/Infrastructure/Tracking` | HTTP current-user resolution, metadata updates, unchanged entities and cancellation. |
| `Data/Infrastructure/Auditing` | Change detection, redaction, generated identifiers and request metadata. |
| `Data/Repository` | Staged mutations, key lookups, filtering, pagination, sorting, projection, includes, split queries, tracking and cancellation. |
| `Data/UnitOfWork` | Scoped repository caching, shared context, saves, transaction completion and failure cleanup, and synchronous and asynchronous disposal. |

`SqliteTestDatabase` in `Data/Context` creates an isolated in-memory relational database for each test that needs persistence. Each test arranges its own records. The SQLite tests exercise writes and transactions, while the SQL Server checks cover provider metadata and DDL generation.

The shared project hosts isolated claims-extension and pagination unit tests under `Unit/Models/Extensions` and `Unit/Models/Pagination` with the `Unit` category. Audit tests reuse the relational fixture and exercise successful and failed writes across repository transactions.

## Implementation status

| Component | Status |
| --- | --- |
| Context, configuration discovery, SQL Server registration and automatic tracking | Implemented |
| SQL Server model validation and DDL generation without a connection, plus relational tracking, Repository and Unit of Work tests on SQLite | Implemented |
| Initial SQL Server migration and LocalDB schema validation | Implemented |
| Foundation lookup baseline and idempotent repair | Implemented |
| Repository, Unit of Work and explicit transaction API | Implemented |
| Automatic audit recording through the context save lifecycle | Implemented |
| Identity runtime authentication | Not implemented |

[Database schema](../../database/README.md)
