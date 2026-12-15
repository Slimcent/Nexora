# Nexora — System Architecture

## 1. Overview

Nexora is a modular monolith for organisation-scoped management of static and dynamic QR codes. The architecture combines membership-based access, subscription entitlements and usage limits.

The solution follows a **modular monolith architecture**, with two business modules sharing a single ASP.NET Core API and persistence infrastructure.

- **SubscriptionManagement** manages organisations, memberships, authorisation, subscription plans and entitlements.
- **QRManager** manages QR code generation, website updates, redirects, usage counters and scan analytics.
- **Shared** contains the API host and database infrastructure used by both modules.

The solution targets .NET 10. The persistence design uses SQL Server and Entity Framework Core.

## 2. System Architecture

The diagram presents the target runtime topology. Implementation status is summarised at the end of this document.

```mermaid
flowchart TB
    Client["Web Client / API Consumer"]
    Visitor["QR Code Visitor"]
    Website["Customer Website"]

    subgraph Nexora["Nexora Application"]
        API["Nexora.Api"]
        SHAREDAPP["Shared.Application"]

        subgraph Modules["Business Modules"]
            SM["SubscriptionManagement"]
            QR["QRManager"]
        end

        DATA["Nexora.Data"]
    end

    DB[("SQL Server")]

    Client --> API
    Visitor -->|"Dynamic QR Link"| API

    API --> SM
    API --> QR
    API --> SHAREDAPP

    QR -->|"Permissions and Entitlements"| SM

    SM --> DATA
    QR --> DATA

    DATA --> DB
    API -->|"HTTP Redirect"| Website
```

The API serves both authenticated management requests and public dynamic QR code redirects.

Static QR codes encode website URLs directly and operate independently of Nexora after generation. Dynamic QR codes encode managed links that Nexora resolves to the currently configured website.

## 3. Solution Structure

The solution is organised into source projects, tests and module-specific documentation.

```text
Nexora/
│
├── src/
│   ├── SubscriptionManagement/
│   │   ├── SubscriptionManagement.Application/
│   │   └── SubscriptionManagement.Interface/
│   │
│   ├── QRManager/
│   │   ├── QRManager.Application/
│   │   └── QRManager.Interface/
│   │
│   └── Shared/
│       ├── Nexora.Api/
│       ├── Nexora.Data/
│       ├── Nexora.Models/
│       ├── Shared.Application/
│       └── Infrastructure/
│           └── Nexora.Caching/
│
├── tests/
│   ├── SubscriptionManagement/
│   │   ├── SubscriptionManagement.UnitTests/
│   │   └── SubscriptionManagement.IntegrationTests/
│   │
│   ├── QRManager/
│   │   ├── QRManager.UnitTests/
│   │   └── QRManager.IntegrationTests/
│   │
│   ├── Caching/
│   │   └── Nexora.Caching.UnitTests/
│   │
│   └── Shared/
│       └── Nexora.IntegrationTests/
│           ├── Data/
│           │   ├── Context/
│           │   ├── Extensions/
│           │   ├── Infrastructure/Tracking/
│           │   ├── Repository/
│           │   └── UnitOfWork/
│           └── Unit/Models/
│               ├── Extensions/
│               └── Pagination/
│
├── docs/
│   ├── subscriptionManagement/
│   │   ├── architecture.md
│   │   ├── decisions.md
│   │   └── development/
│   │       ├── 001-domain-design.md
│   │       ├── 002-identity-foundation.md
│   │       └── 003-organisations-permissions-menus.md
│   │
│   ├── qrManager/
│   │   ├── architecture.md
│   │   ├── decisions.md
│   │   └── development/
│   │       └── 001-domain-design.md
│   │
│   ├── shared/
│   │   ├── architecture.md
│   │   ├── decisions.md
│   │   └── development/
│   │       └── 001-project-foundation.md
│   │
│   ├── database/
│   └── README.md
│
├── .gitattributes
├── .gitignore
├── LICENSE.txt
├── Nexora.slnx
└── README.md
```

The repository contains nine source projects and six test projects. The Markdown documentation is tracked under `docs/` and included in the solution.

Shared infrastructure projects are organised under `src/Shared/Infrastructure/`. The background processing design reserves `src/Shared/Infrastructure/Nexora.BackgroundServices/` for a separate project. Its implementation status is **Not implemented**.

### Solution Organisation

```mermaid
flowchart TB
    N["Nexora.slnx"]

    N --> SRC["src"]
    N --> TEST["tests"]
    N --> DOC["docs"]

    SRC --> S["SubscriptionManagement"]
    SRC --> Q["QRManager"]
    SRC --> SH["Shared"]

    S --> SA["Application"]
    S --> SI["Interface"]

    Q --> QA["Application"]
    Q --> QI["Interface"]

    SH --> API["Nexora.Api"]
    SH --> DATA["Nexora.Data"]
    SH --> MODELS["Nexora.Models"]
    SH --> SHAREDAPP["Shared.Application"]
    SH --> INFRA["Infrastructure"]
    INFRA --> CACHE["Nexora.Caching"]

    TEST --> ST["SubscriptionManagement Tests"]
    TEST --> QT["QRManager Tests"]
    TEST --> IT["Nexora Integration Tests"]
    TEST --> CT["Nexora.Caching.UnitTests"]

    DOC --> SD["SubscriptionManagement Documentation"]
    DOC --> QD["QRManager Documentation"]
    DOC --> AD["Shared Documentation"]
    DOC --> DD["Database Documentation"]
```

## 4. Project Responsibilities

### 4.1 Source Projects

| Project | Responsibility |
| --- | --- |
| `SubscriptionManagement.Application` | Organisation, membership, subscription and entitlement business logic |
| `SubscriptionManagement.Interface` | Service and persistence contracts for the subscription module |
| `QRManager.Application` | QR code generation, website management, redirects and analytics |
| `QRManager.Interface` | QR management service and persistence contracts |
| `Nexora.Api` | HTTP endpoints, middleware, authentication configuration and dependency injection |
| `Nexora.Data` | `NexoraDbContext`, Repository, Unit of Work, transactions and migrations |
| `Nexora.Models` | Domain entities, EF Core Fluent API configurations and shared model interfaces |
| `Shared.Application` | Reusable application services across modules, including IP geolocation and role and claim management |
| `Nexora.Caching` | HybridCache registration, optional Redis and a generic cache contract |

### 4.2 Test Projects

| Project | Design coverage |
| --- | --- |
| `SubscriptionManagement.UnitTests` | Subscription rules, entitlements, memberships and permissions |
| `SubscriptionManagement.IntegrationTests` | Subscription persistence, constraints and database behaviour |
| `QRManager.UnitTests` | QR generation, website validation, regeneration and quota rules |
| `QRManager.IntegrationTests` | QR persistence, redirects, transactions and concurrency |
| `Nexora.IntegrationTests` | Shared data integration under `Data/` and isolated model extension tests under `Unit/` |

The shared project covers context configuration, tracking, Repository and Unit of Work. The four module test projects remain scaffolds.

### 4.3 Documentation

| Location | Content |
| --- | --- |
| `docs/shared` | System architecture, shared decisions and development records |
| `docs/subscriptionManagement` | Subscription domain architecture, decisions and development records |
| `docs/qrManager` | QR management architecture, decisions and development records |
| `docs/database` | Entity mappings, constraints and schema status |

Architecture documents describe the system structure and behaviour. Decision documents record technical choices and their rationale. Development records describe implemented functionality and verification results.

## 5. Application Dependencies

The project dependency structure separates HTTP handling, application services, contracts, domain models and persistence.

```mermaid
flowchart TB
    API["Nexora.Api"]
    SHAREDAPP["Shared.Application"]

    SA["SubscriptionManagement.Application"]
    SI["SubscriptionManagement.Interface"]
    MODELS["Nexora.Models"]

    QA["QRManager.Application"]
    QI["QRManager.Interface"]

    DATA["Nexora.Data"]

    API --> SA
    API --> QA
    API --> DATA
    API --> SHAREDAPP
    API --> CACHE["Nexora.Caching"]
    SHAREDAPP --> MODELS
    SHAREDAPP --> DATA

    SA --> SI
    SA --> MODELS
    SI --> MODELS

    QA --> QI
    QA --> MODELS
    QI --> MODELS
    QA --> SI

    DATA --> SI
    DATA --> QI
    DATA --> MODELS
```

`Nexora.Api` is the composition root for application services and persistence registrations. It calls `AddSharedServices` to register reusable services and `AddApplicationCaching` to register the [cache infrastructure](caching.md). Shared services use DTOs in `Nexora.Models`. `RoleClaimService` resolves Identity managers and Unit of Work through the scoped `IServiceFactory`. The role and claims controllers expose role management, membership changes and claim operations. The API reads named operations from its v1 OpenAPI document. The `MenuService` registration establishes the service boundary for menu management. Nexora.Data owns the shared context and transaction infrastructure. Other services continue to use their existing dependencies. Module-specific business logic belongs to the module application projects, and persistence remains in `Nexora.Data`. [Identity role and claim management](../database/identity.md#role-and-claim-management)

QRManager uses SubscriptionManagement contracts to evaluate permissions and feature entitlements. SubscriptionManagement remains independent of QR code generation.

The diagram reflects the project references in the solution. `Nexora.Data` is the persistence boundary for contracts owned by both modules.

### Role claim model

Platform roles use Identity user-role assignments. Organisation roles use memberships scoped to one organisation. Organisation invitations store an optional selected role and a token hash. Registration resolves the seeded Owner and invitation acceptance resolves the seeded Member when no role was selected. [Organisation access and invitations](../subscriptionManagement/architecture.md)

`ApplicationRoleClaim` represents a permission assigned to an `ApplicationRole`. It inherits `Id`, `RoleId`, `ClaimType` and `ClaimValue` from ASP.NET Core Identity. The owning role is required. An optional `MenuId` associates the grant with a menu and supports grouping by menu. The claim value can represent the stable identifier of a supported API endpoint permission.

Role claims are inherited through a role. Direct user claims are attached to a user. A user blacklist entry records a global or menu-scoped exclusion from that user's permissions.

The entity implements `ITracker` with `Active`, `CreatedBy`, `UpdatedBy`, `CreatedAt` and `UpdatedAt`. NexoraDbContext applies timestamps and available actor metadata during persistence. The existing audit pipeline recognises the entity through `IAuditable`. [Role claim columns and constraints](../database/identity.md#role-claim-columns-and-constraints)

## 6. Application Request Flow

The request design separates authentication, tenant authorisation, domain validation and persistence.

```mermaid
flowchart TD
    A["HTTP Request"] --> B["Nexora.Api"]
    B --> C["Authentication"]
    C --> D["Application Service"]
    D --> E["Organisation Membership and Permission"]
    E --> F["Business Rules and Entitlements"]
    F --> G["Repository / Unit of Work"]
    G --> H[("SQL Server")]
    H --> I["Operation Result"]
    I --> J["HTTP Response"]
```

The API handles HTTP concerns and delegates business operations to application services.

Application services coordinate domain rules and persistence through defined contracts.

Protected organisation resources are accessed within the authenticated user's authorised tenant context. Public QR redirects follow a separate access path.

## 7. Data Architecture

`NexoraDbContext` is the shared Identity-backed EF Core context. `Nexora.Data` registers it with the SQL Server provider, resolves the current user through `ICurrentUser` and applies tracking metadata during saves. [Persistence foundation](data/README.md)

Modules own their domain rules. `Nexora.Models` groups entities and Fluent API configurations by domain, with shared model interfaces under `Interfaces`. `Nexora.Data` provides the shared context and persistence implementations.

`Nexora.Models.Constants.AppConstants` defines compile-time contracts for audit events and outcome names, custom HTTP metadata, the legacy Identity claim, location constraints and pagination limits. Standard HTTP and claims values use framework constants, and `RequestContextKeys` defines request-scoped item keys. Provider endpoints, credentials, timeouts, connection strings and logging settings come from application configuration.

### Domain Ownership

| SubscriptionManagement | QRManager |
| --- | --- |
| User accounts | QR code records |
| Organisations | Public QR identifiers |
| Memberships | QR usage counters |
| Roles and permissions | Scan records |
| Plans and subscriptions | |
| Features and entitlements | |

Organisations represent tenant boundaries.

Tenant-owned QR records contain an organisation reference. Membership and ownership checks restrict access to resources belonging to other organisations.

### Data Relationships

```mermaid
erDiagram
    ApplicationUser ||..o{ OrganisationMembership : has
    Organisation ||..o{ OrganisationMembership : contains
    ApplicationRole ||..o{ OrganisationMembership : assigned
    OrganisationMembership ||--o{ OrganisationUserPermission : receives
    Permission ||--o{ OrganisationUserPermission : grants
    Permission ||..o{ MenuClaim : required_by
    Menu ||..o{ MenuClaim : has

    Organisation ||..o{ Subscription : owns
    Plan ||..o{ Subscription : defines

    Plan ||--o{ PlanEntitlement : contains
    Feature ||--o{ PlanEntitlement : configures

    Organisation ||..o{ QrCode : owns
    Organisation ||..o| OrganisationQrUsage : maintains

    QrCode ||..o{ QrScanRecord : records
```

The diagram summarises mapped relationships. The [database documentation](../database/README.md) records the table definitions and schema status.

The subscription mapping permits at most one current subscription per organisation and supports historical records. Memberships associate users with organisations and their assigned access roles.

The QR usage record may be absent until initialisation. A unique organisation foreign key limits the table to one row per tenant. Separate counters track static and dynamic codes.

## 8. Transaction Management

Database transactions provide consistency across operations that modify multiple related records.

QR code creation and usage-count updates form one atomic operation.

```mermaid
sequenceDiagram
    actor User
    participant API as Nexora.Api
    participant QR as QRManager
    participant SUB as SubscriptionManagement
    participant DATA as Nexora.Data
    participant DB as SQL Server

    User->>API: Create QR Code
    API->>QR: Create Request

    QR->>SUB: Resolve Permission and Entitlement
    SUB-->>QR: Decision and Limit

    QR->>DATA: Begin Transaction
    DATA->>DB: Reserve Available Quota

    alt Quota Available
        QR->>DATA: Save QR Record
        DATA->>DB: Insert Record
        DATA->>DB: Commit
        QR-->>API: Created QR Code
        API-->>User: Success
    else Quota Unavailable
        DATA->>DB: Rollback
        API-->>User: Limit Reached
    end
```

Quota reservations use atomic database operations to prevent concurrent requests from exceeding the organisation's allowance.

Transaction coordination also accounts for subscription changes that affect the applicable limit.

## 9. Security Architecture

The security design combines JWT bearer authentication, endpoint authorisation and subscription entitlements. Shared role and claim endpoints require the applicable Platform or Organisation permission.

Authentication establishes user identity. Membership and permission validation determine access to organisation resources.

Subscription entitlements determine whether a feature is available under the organisation's current plan.

Public QR redirects do not require authentication. Redirect resolution validates the public code, QR status and configured website.

The authorisation handler evaluates the caller's role claims, direct claims, selected Organisation membership and applicable blacklist entries. Platform claims must use the permission claim type. Claim and membership services also scope persistence to the requested Organisation.

`GetRouteNames()` reads operation IDs from the configured OpenAPI document. Route-name retrieval is read-only. The permission catalogue is stored independently in `Permissions`, and startup does not import endpoint names into it.

Organisation role permissions are scoped by organisation and role. Direct member permissions remain scoped by membership. Role claim retrieval groups assigned claims by matching active menu associations within the selected role type and organisation scope.

### Shared endpoint authorisation

Protected actions declare the named `Authorization` policy. The policy runs `CustomAuthorizationHandler` after authentication. The handler checks that the caller is active, evaluates Platform role and direct-user permission claims and Organisation role and membership permissions, and applies global or selected-Organisation blacklists independently of `MenuId`.

`AuthorizationScope.Platform` and `AuthorizationScope.Organisation` select the required grant directly. For `AuthorizationScope.Both`, the scoped `IAuthorizationScopeResolver` returns the required scope and target Organisation, if any. The JWT `organisation_id` identifies the caller's selected Organisation. It is optional for Platform operations. An Organisation operation requires a matching selected Organisation and an effective grant backed by the caller's active membership. The handler retains the final decision.

`AuthorizationScopeResolver` reads the controller action metadata and accepts one query or body parameter whose server-declared DTO implements `ISharedAuthorizationRequest`. The resolver classifies supported contracts by their declared properties. Unmarked DTOs and ambiguous shapes fail closed. `AuthorizationRequestReader` reads the scope fields case-insensitively, rejects repeated values and mixed prefixes, and bounds JSON reads to 16 KiB with a maximum depth of eight. Buffered request bodies are rewound for MVC.

| Request convention | Scope rule | Example |
|---|---|---|
| `RoleId` and optional `OrganisationId` | Read the persisted role and active role type. Platform roles require no Organisation ID. Organisation roles require the target Organisation. | `GET get-role-claims` reads `RoleIdRequest` from the query. `PATCH update-role-claims` reads `UpdateRoleClaimsRequest` from JSON. |
| `RoleId`, `NewRoleId`, and exactly one of `UserId` or `UserIds` | Load both roles and require the same persisted role type. The destination must be active unless a single-user retry is already complete for the exact target. | `PUT remove-user-from-role` checks the target's Platform assignments or active membership in the requested Organisation. The service rechecks assignment state before writing. |
| `UserId` and optional `OrganisationId` | An absent or null Organisation selects Platform scope. A valid Organisation ID selects Organisation scope. The service validates the target user and membership. | `GET get-user-claims` uses query fields. `PATCH add-user-claims` uses JSON. The submitted `RoleTypeId` on the read request is validated by the service. |

New shared endpoints must use an existing convention with one explicitly bound DTO and the standard scope field names. Check that MVC and the resolver read the same fields, that the service writes only within the resolved context, and that both grant directions and malformed requests are covered by tests. Custom binders, binding aliases and new resource shapes require a separate design review. The resolver does not infer a new permission model from the request payload.

### Known limitations

- Authorisation reflects the authority observed during the request's authorisation stage. Revocation after that stage is not guaranteed to cancel an already-authorised write.
- When a caller owns the transaction for `UpdateRole`, cache invalidation can occur before the caller commits. The current production call path uses a service-owned transaction.

## 10. Testing Architecture

Shared integration tests mirror the components in `Nexora.Data`. Claims-extension and pagination unit tests are grouped separately under `Unit/Models` in the shared project. QRManager and SubscriptionManagement retain their respective unit and integration test projects.

Eight legacy `RoleClaimServiceTests` cases remain skipped because their compiled implementations are placeholders.

```mermaid
flowchart TB
    subgraph Shared["Nexora.IntegrationTests"]
        UNIT["Unit/Models"]
        DATA["Data"]
        DATA --> CTX["Context"]
        DATA --> EXT["Extensions"]
        DATA --> TRK["Infrastructure/Tracking"]
        DATA --> REPO["Repository"]
        DATA --> UOW["UnitOfWork"]
    end

    CTX --> MODEL["SQL Server model and DDL"]
    EXT --> SQLITE
    TRK --> SQLITE[("SQLite database per test")]
    REPO --> SQLITE
    UOW --> SQLITE
```

Shared relational tests use independent SQLite databases for service scenarios and isolated LocalDB databases for SQL Server migration, locking and cursor checks. Context tests also validate the SQL Server model and generated DDL without a live connection. SQL Server Testcontainers remain a design item. [Shared data test responsibilities](data/README.md#tests)

## 11. Deployment Architecture

The initial deployment model consists of one ASP.NET Core application and one SQL Server database.

```mermaid
flowchart TB
    Users["Business Users and QR Visitors"]
    Users --> API["Nexora ASP.NET Core API"]

    subgraph Application["Nexora"]
        API --> SM["SubscriptionManagement"]
        API --> QR["QRManager"]
    end

    SM --> DATA["EF Core Persistence"]
    QR --> DATA

    DATA --> DB[("SQL Server")]
```

The deployment topology places both modules in the same application process.

Dynamic redirect resolution starts with indexed database lookups. Cache adoption, background analytics and additional instances depend on workload.

The billing integration design places provider communication and webhook processing within the existing module boundaries.

## 12. Technology Stack

| Area | Technology |
| --- | --- |
| Language | C# |
| Framework | .NET 10 |
| API | ASP.NET Core |
| Architecture | Modular Monolith |
| Database | SQL Server |
| ORM | Entity Framework Core |
| Authentication | ASP.NET Core Identity |
| Unit Testing | xUnit |
| Integration Testing | xUnit, ASP.NET Core TestServer, SQLite and SQL Server LocalDB |
| Containerisation | Docker |
| CI/CD | GitHub Actions |
| Observability | OpenTelemetry |

The API uses Swashbuckle for OpenAPI generation and development Swagger UI. `AddNexoraApi` registers the document, operation filters and one scoped MVC validation filter. `AddSharedServices` registers the scoped service factory, role claim service and menu service, and scans `Nexora.Models` for validators and AutoMapper profiles. [API documentation and validation](application-responses.md) · [Mapping and pagination](data/pagination.md)

## 13. Implementation Status

| Component | Status |
| --- | --- |
| .NET 10 solution, project references, API host, development OpenAPI and Swagger UI | Implemented |
| Entity models, Fluent API mappings and transactional automatic auditing | Implemented |
| `NexoraDbContext`, SQL Server registration, entity tracking and shared persistence tests | Implemented |
| Repository, Unit of Work and explicit transaction coordination | Implemented |
| SQL Server migrations, menu administration, role and claim administration, and permission catalogue reads | Implemented |
| Runtime authentication, caller authorisation and endpoint permission enforcement | Not implemented |

The [database guide](../database/README.md) records the configured schema. The [auditing guide](../database/auditing.md) describes event outcomes, optional locations and durable actor and target snapshots.
