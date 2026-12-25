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
| `Data/Pagination` | Relational offset queries, stable tie-breaking, approved repository sorting, filtering before counting, metadata and cancellation. |
| `Data/Infrastructure/Tracking` | HTTP current-user resolution, metadata updates, unchanged entities and cancellation. |
| `Data/Infrastructure/Auditing` | Change detection, redaction, generated identifiers and request metadata. |
| `Data/Repository` | Staged mutations, key lookups, filtering, pagination, sorting, projection, includes, split queries, tracking and cancellation. |
| `Data/UnitOfWork` | Scoped repository caching, shared context, saves, transaction completion and failure cleanup, and synchronous and asynchronous disposal. |

`SqliteTestDatabase` in `Data/Context` creates an isolated in-memory relational database for each test that needs persistence. Each test arranges its own records. SQLite tests exercise relational queries, writes and transactions. SQL Server model tests inspect the provider model and generated DDL. LocalDB integration tests also execute migrations, transaction and locking scenarios, and the role cursor query against isolated SQL Server databases.

The shared project hosts isolated claims-extension and pagination unit tests under `Unit/Models/Extensions` and `Unit/Models/Pagination` with the `Unit` category. Audit tests reuse the relational fixture and exercise successful and failed writes across repository transactions.

### Recent administration and API verification

| Test coverage | Behaviour checked |
| --- | --- |
| `MenuServiceTests` | Menu lifecycle and deletion restrictions, scoped claim additions and reactivation, selected deletion and toggling, paging, response fields, mapping and structured logs. |
| `RoleClaimServiceTests` | Role and claim operations, organisation scope, Owner protection, role pagination and DI-resolved AutoMapper configuration validation. |
| `ValidationFilterTests` | HTTP 400 response shape, grouped and deduplicated errors, cancellation, action short-circuiting, multiple arguments, and MVC malformed-body handling. |
| `RoleClaimsApiTests` | Controller delegation, controller operation IDs, route-template equality, registry and schema coverage, route-name retrieval, and permission code format, uniqueness and coverage. |
| Pagination, repository and SQL Server tests | Offset boundaries and metadata, relational ordering, cursor continuation and filter binding, and migration backfill and rollback checks. |

The 17 December 2026 Release verification passed 755 tests with zero failures and zero skips. The build had zero warnings and zero errors. This run covers the simplified subscription model, legacy data upgrade and versioned FREE entitlement seed. The eight restored role-service cases execute as part of the shared suite. SQL Server migration and concurrency cases use isolated LocalDB databases configured with `NEXORA_SQLSERVER_TEST_CONNECTION`. See [testing architecture](../architecture.md#10-testing-architecture) for the historical migration timeout observation.

## Implementation status

| Component | Status |
| --- | --- |
| Context, configuration discovery, SQL Server registration and automatic tracking | Implemented |
| SQL Server model validation and DDL generation without a connection, plus relational tracking, Repository and Unit of Work tests on SQLite | Implemented |
| Initial SQL Server migration and LocalDB schema validation | Implemented |
| Foundation lookup baseline and idempotent repair | Implemented |
| Repository, Unit of Work and explicit transaction API | Implemented |
| Automatic audit recording through the context save lifecycle | Implemented |
| Identity persistence and JWT bearer validation for protected endpoints | Implemented |

[Database schema](../../database/README.md)
