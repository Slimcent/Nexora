# Persistence foundation

## Overview

`NexoraDbContext` connects the shared entity model to SQL Server. It inherits from `IdentityDbContext<ApplicationUser, ApplicationRole, string, ApplicationUserClaim, ApplicationUserRole, IdentityUserLogin<string>, ApplicationRoleClaim, IdentityUserToken<string>>`. The base context owns the Identity sets. The derived context exposes sets for account lookups and profiles, refresh tokens, organisations, memberships, permissions, subscriptions, QR resources, payments, menus, auditing and idempotency.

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

The context applies Identity's base configuration before discovering all model configurations through `ApplyConfigurationsFromAssembly`. This preserves Identity keys while applying Nexora's explicit navigation, table and column mappings.

`AddNexoraData` registers the scoped context and `ICurrentUser`, the HTTP context accessor and the system time provider. SQL Server options read `ConnectionStrings:Nexora` when the context is resolved. A missing value prevents context resolution. Sensitive-data logging is disabled. Runtime connection values come from configuration providers outside the repository.

## Current-user resolution

`ICurrentUser` exposes `UserId`, `Username` and `IsAuthenticated`. `HttpCurrentUser` uses `ClaimsPrincipalExtensions` to resolve claims from authenticated identities, including the legacy `Id` claim and the standard name identifier. A populated legacy identifier takes precedence. Username and role resolution respect configured claim types. An anonymous request or missing HTTP context produces no identifier or username.

The context can be constructed without `ICurrentUser`. Background operations and tests can supply an implementation independently of HTTP. Tracking applies identity metadata only for an authenticated current user with a non-blank identifier.

## Save lifecycle

Both synchronous and asynchronous saves apply tracking once before delegating to EF Core. Each save uses one UTC instant from `TimeProvider`.

| Entity state | Metadata behaviour |
| --- | --- |
| Added | Sets `CreatedAt` and `UpdatedAt` to the save timestamp. An available actor becomes `CreatedBy`. Without an actor, the existing creator is retained. `UpdatedBy` matches the resulting creator. |
| Modified | Sets `UpdatedAt` and applies an available actor to `UpdatedBy`. With no actor, the previous updater is retained. Creation columns are excluded from updates. |
| Unchanged or deleted | Tracking metadata is preserved. EF Core handles deletion normally. |

The tracker preserves `Active`. For tracked modifications, it restores the original creation metadata in memory. For detached updates, the database columns are preserved without loading their current values into the detached instance. Bulk updates and raw SQL bypass this save lifecycle.

```mermaid
sequenceDiagram
    participant Caller
    participant Context as NexoraDbContext
    participant Tracker as TrackerHelper
    participant EF as EF Core
    Caller->>Context: Save changes
    Context->>Tracker: Apply actor and UTC timestamp to tracked entries
    Tracker-->>Context: Tracking metadata
    Context->>EF: Save changes with original save options
    EF-->>Caller: Save result
```

Asynchronous saves check for cancellation before applying metadata and forward the caller's token to EF Core.

## Repository and Unit of Work

`Repository<TEntity>` stages mutations and provides reusable queries. `UnitOfWork` caches repositories and controls saves and explicit transactions. The service scope owns context disposal. [Repository](repository.md) · [Unit of Work](unit-of-work.md) · [Transactions](transactions.md)

## Auditing and interception

`PendingAuditEntry` in `Nexora.Data/Infrastructure/Auditing` holds an in-memory change snapshot. Audit entities and Fluent API mappings belong to `Nexora.Models`. Audit recording and entity tracking have separate responsibilities.

| Interceptor category | EF Core boundary |
| --- | --- |
| SaveChanges | Save start, completion and failure, including access to tracked changes. |
| Command | Relational command execution, results and failures. |
| Connection | Database connection opening, closing and failure. |
| Transaction | Transaction start, commit, rollback and related failures. |

`Nexora.Data/Infrastructure/Interceptors` is the location for production interceptor implementations. The data registration currently adds none.

## Tests

The shared integration project mirrors production components under `tests/Shared/Nexora.IntegrationTests/Data/`.

| Directory | Coverage |
| --- | --- |
| `Data/Context` | Scoped context registration, SQL Server mappings and DDL generation without a live server. |
| `Data/Extensions` | Query pagination, approved sorting, filtering, metadata and cancellation. |
| `Data/Infrastructure/Tracking` | HTTP current-user resolution, metadata updates, unchanged entities and cancellation. |
| `Data/Repository` | Staged mutations, key lookups, filtering, pagination, sorting, projection, includes, split queries, tracking and cancellation. |
| `Data/UnitOfWork` | Scoped repository caching, shared context, saves, transaction completion and failure cleanup, and synchronous and asynchronous disposal. |

`SqliteTestDatabase` in `Data/Context` creates an isolated in-memory relational database for each test that needs persistence. Each test arranges its own records. The SQLite tests exercise writes and transactions, while the SQL Server checks cover provider metadata and DDL generation.

The shared project hosts isolated claims-extension and pagination unit tests under `Unit/Models/Extensions` and `Unit/Models/Pagination` with the `Unit` category. Auditing and interceptor directories have no dedicated tests in this project.

## Implementation status

| Component | Status |
| --- | --- |
| Context, configuration discovery, SQL Server registration and automatic tracking | Implemented |
| SQL Server model validation and DDL generation without a connection, plus relational tracking, Repository and Unit of Work tests on SQLite | Implemented |
| Live SQL Server schema validation and generated migrations | Not implemented |
| Repository, Unit of Work and explicit transaction API | Implemented |
| Audit recording and Identity runtime authentication | Not implemented |

[Database schema](../../database/README.md)
