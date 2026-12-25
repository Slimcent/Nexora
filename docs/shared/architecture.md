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
│           ├── Nexora.BackgroundTasks/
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

Shared infrastructure projects are organised under `src/Shared/Infrastructure/`. `Nexora.BackgroundTasks` provides the Hangfire queue and SQL Server worker under `src/Shared/Infrastructure/`.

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
    INFRA --> JOBS["Nexora.BackgroundTasks"]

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
| `Nexora.BackgroundTasks` | Hangfire queue, SQL Server job storage and worker registration |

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

QRManager is designed to consume the SubscriptionManagement entitlement contract. QR resource writes and quota counters belong to QRManager. Shared service interfaces reside in `Shared.Application/Interfaces`. There is no separate `Shared.Interface` project in the solution.

The diagram reflects the project references in the solution. `Nexora.Data` is the persistence boundary for contracts owned by both modules.

### Staff account creation

`POST /api/staff/create-staff` requires the existing Platform `create-staff` permission. Grant it only to administrators authorised to provision Staff accounts and assign Platform roles. The request supplies `firstName`, `lastName`, `email`, `password`, `phoneNumber`, `genderId`, `userTypeId` and the GUID `roleId`. Gender and the Staff user type must be active. Organisation roles, Customer and Super Admin are unavailable in this workflow. Example request shape, with the password supplied at runtime:

```json
{
  "firstName": "Alex",
  "lastName": "Example",
  "email": "alex@example.test",
  "password": "<supplied-at-runtime>",
  "phoneNumber": "123456789",
  "genderId": 1,
  "userTypeId": 2,
  "roleId": "c1fd7efe-0b4d-4475-96b5-85cbcb4ed362"
}
```

The IDs shown are illustrative. FluentValidation checks request shape and ASP.NET Core Identity applies its configured account and password validators. `StaffService.CreateStaff` extends the user graph through the existing callback. `UserService.CreateUser` holds the shared role-write lock during the SQL Server transaction and persists the Identity user, Staff profile and Identity role assignment atomically. The callback validates an active Platform role and role type and disallows Customer and Super Admin. AutoMapper supplies the user and profile fields. The shared service checks duplicate email, the selected active user type and gender, and Identity performs account and password validation. Successful creation returns HTTP 201. Duplicate accounts return HTTP 409.

The API queues `SendCreateUserEmailTask` after commit. If enqueueing fails, the account remains committed and the API logs the failure. There is a gap between commit and enqueue, so account creation does not guarantee delivery. SQL Server storage persists accepted jobs in the `HangFire` schema. The API hosts the worker during normal serving and exposes the local Hangfire dashboard only in Development. The worker resolves `IEmailService` from the Hangfire job scope. The default configuration uses four workers and retries failures three times with delays of 10, 30 and 60 seconds. Hangfire jobs can run more than once, so an ambiguous SMTP delivery failure can result in a repeated email.

### Staff information updates

`PATCH /api/staff/update-staff` requires the Platform `update-staff` permission. Send the Staff profile's GUID as `staffId`. First name, last name and gender can be supplied individually. A supplied gender ID must reference an active gender. Omitted or null names and gender retain their values. An omitted `jobTitle` retains its value and explicit null clears it.

An omitted or null `address` leaves the personal address unchanged. A supplied object creates the existing Identity user's address when absent or updates it in place. Omitted address fields retain their values and explicit null clears that field. Supported fields are `street`, `houseNumber`, `addressLine2`, `city`, `state`, `postalCode` and `country`. Validation follows the configured column lengths and rejects an empty address object.

```json
{
  "staffId": "c1fd7efe-0b4d-4475-96b5-85cbcb4ed362",
  "firstName": "Alex",
  "jobTitle": "Support Lead",
  "address": { "houseNumber": "12A", "city": "Berlin" }
}
```

HTTP 200 returns `{"success":true,"data":"c1fd7efe-0b4d-4475-96b5-85cbcb4ed362"}`. Invalid fields return HTTP 400 and a missing Staff profile returns HTTP 404. Staff, user and address changes use one scoped Unit of Work save inside a serializable transaction. Staff identity and role assignments are retained. Profile updates do not queue an account email.

### Staff profile retrieval

`GET /api/staff/get-staff?userId=<guid>` requires the Platform `get-staff` grant. The identifier belongs to the Identity user. The read-only projection returns the Staff and user IDs, name, email, persisted user type, optional gender and address, job title, both Active flags, Platform roles and profile timestamps. The response exposes only profile data. An invalid identifier returns HTTP 400 and a valid identifier without a Staff profile returns HTTP 404.

For example, the `data` object can contain `{"staffId":"…","userId":"…","firstName":"Alex","lastName":"Example","userType":"STAFF","jobTitle":"Support Lead","staffActive":true,"userActive":true,"address":null,"platformRoles":[{"roleId":"…","name":"support","code":"SUPPORT","active":true}]}`.

### Staff status toggling

`PATCH /api/staff/toggle-staff-status` requires the Platform `toggle-staff-status` permission. Send `{"staffId":"c1fd7efe-0b4d-4475-96b5-85cbcb4ed362"}`. HTTP 200 returns `{"success":true,"data":"c1fd7efe-0b4d-4475-96b5-85cbcb4ed362"}` after the profile's Active flag is reversed. The Identity account retains its own Active flag, credentials, lockout, refresh tokens, role assignments, claims and personal address. Information updates remain separate.

The controller delegates to `StaffService`. The service reads and reverses the flag inside a serializable Unit of Work transaction, logs the resulting status and returns the Staff ID. A write conflict or SQL Server deadlock returns HTTP 409. Each committed request reverses the state it read. A rejected request can be retried after refreshing the status.

### Account email configuration

Use the existing Development `.env` loader or deployment environment variables with the same keys.

| Key | Purpose |
| --- | --- |
| `EmailSettings__Server` | SMTP hostname |
| `EmailSettings__Port` | SMTP port. Port 465 uses implicit TLS and other ports require STARTTLS |
| `EmailSettings__AppUrl` | Frontend base URL used for the account link |
| `EmailSettings__SenderName` | Sender display name |
| `EmailSettings__SenderEmail` | Sender mailbox and SMTP account name |
| `EmailSettings__Password` | SMTP account password |

Startup binds and validates `EmailSettings` before building the host. `BackgroundTaskQueue` submits the job, and `SendCreateUserEmailTask` delegates delivery to `EmailService`. SMTP connectivity is checked during delivery. `EmailService` logs the original MailKit exception and rethrows it with its stack trace intact so Hangfire can record and retry the failure. The worker loads the saved account, generates confirmation and password-reset tokens with Identity, and encodes them as URL-safe values for the frontend `/user_create` link. The existing `wwwroot/html/EmailTemplate.html` is copied into build and publish output. Passwords and account tokens are excluded from queued job arguments and application logs. The link carries sensitive tokens and should be served over HTTPS outside local development.

Use `NEXORA_SQLSERVER_TEST_CONNECTION` to enable the isolated LocalDB Staff workflow test. The test runs the protected HTTP endpoint, real Hangfire SQL storage and the real email renderer with a controlled delivery transport.

### Role claim model

Platform roles use Identity user-role assignments. Organisation roles use memberships scoped to one organisation. Organisation invitations store an optional selected role and a token hash. Registration resolves the seeded Owner. The planned invitation acceptance flow will resolve the seeded Member when no role is selected. [Organisation access and invitations](../subscriptionManagement/architecture.md)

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
| Plans and entitlements | SubscriptionManagement |

Organisations represent tenant boundaries.

Tenant-owned QR records contain an organisation reference. Membership and ownership checks restrict access to resources belonging to other organisations.

### Data Relationships

```mermaid
erDiagram
    ApplicationUser ||..o{ OrganisationMembership : has
    Organisation ||..o{ OrganisationMembership : contains
    ApplicationRole ||..o{ OrganisationMembership : assigned
    OrganisationMembership ||--o{ OrganisationUserClaim : receives
    Permission ||--o{ OrganisationUserClaim : grants
    Permission ||..o{ MenuClaim : required_by
    Menu ||..o{ MenuClaim : has

    Organisation ||..o{ Subscription : owns
    Plan ||..o{ Subscription : defines

    Plan ||..o| PlanEntitlement : contains
    Subscription ||..o{ SubscriptionHistory : records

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

The security design combines JWT bearer authentication, endpoint authorisation and subscription entitlements. Shared role and claim endpoints declare the named authorisation policy and use service-level checks for the requested Organisation.

Authentication establishes user identity. Membership and permission validation determine access to organisation resources.

Subscription entitlements determine whether a feature is available under the organisation's current plan.

The planned public QR redirect flow will validate the public code, QR status and configured website.

The authorisation handler evaluates the caller's role claims, direct claims, selected Organisation membership and applicable blacklist entries. Permission grants are identified by their claim value. A matching blacklist record denies the claim until the record is deleted. Claim and membership services also scope persistence to the requested Organisation.

`GetRouteNames()` reads operation IDs from the configured OpenAPI document. Route-name retrieval is read-only. The permission catalogue uses `MenuClaim` records. Startup does not import endpoint names into it.

Organisation role permissions are stored on the role and inherited through a membership-linked `ApplicationUserRole`. Organisation-specific restrictions are stored in the blacklist. Direct member permissions remain scoped by membership through `ApplicationUserClaim.OrganisationMembershipId`. Role claim retrieval groups assigned claims by matching active menu associations within the selected role type and applies Organisation restrictions when that context is supplied.

Both user-claim write actions call `UpdateUserClaims`. It applies the submitted selection and updates exclusions for inherited claims.

### Shared endpoint authorisation

Protected actions declare the named `Authorization` policy. The policy runs `CustomAuthorizationHandler` after authentication. The handler checks that the caller is active, evaluates Platform role and direct-user permission claims and Organisation role and membership permissions, and applies global or selected-Organisation blacklists independently of `MenuId`.

`AuthorizationScope.Platform` requires a Platform grant. The handler accepts either an evaluated Platform grant or a selected-Organisation grant for `AuthorizationScope.Organisation` and `AuthorizationScope.Both`. The JWT `organisation_id` identifies the selected Organisation. The handler checks that the current Organisation membership, role assignment and role are active before using a Customer's Organisation grants. Service methods use `PermissionAccess` to validate the requested Organisation against the Customer's selection. This check allows Staff to access Organisation resources.

### Known limitations

- Staff with the specific active Platform permission may read or write Organisation resources without an Organisation membership when the service permits the operation. Blacklist restrictions still apply. Customers need the applicable Organisation permission and may operate only in their authorised current Organisation.
- MVC rejects duplicate JSON properties during deserialization. The role and user identifier fields that opt into single-value query binding reject repeated values. Collection query parameters still accept multiple values. The FluentValidation action filter validates the bound arguments, including an explicitly empty Organisation identifier.
- Authorisation reflects the authority observed during the request's authorisation stage. Revocation after that stage is not guaranteed to cancel an already-authorised write.
- When a caller owns the transaction for `UpdateRole`, cache invalidation can occur before the caller commits. The current production call path uses a service-owned transaction.

## 10. Testing Architecture

Shared integration tests mirror the components in `Nexora.Data`. Claims-extension and pagination unit tests are grouped separately under `Unit/Models` in the shared project. QRManager and SubscriptionManagement retain their respective unit and integration test projects.

The eight former placeholder cases in `RoleClaimServiceTests` now run. Coverage includes menu association validation for role and user claims.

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

Set `NEXORA_SQLSERVER_TEST_CONNECTION` for the SQL Server integration suite. A historical SQL Server setup timeout occurred while EF executed a migration command. The specific command and blocker were not captured and the root cause remains unconfirmed.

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
| JWT bearer authentication, scoped caller authorisation and protected endpoint enforcement | Implemented |
| Public sign-in, session lifecycle and token rotation | Future work |

The [database guide](../database/README.md) records the configured schema. The [auditing guide](../database/auditing.md) describes event outcomes, optional locations and durable actor and target snapshots.


### Account verification and password operations

The authentication controller exposes `POST /api/auth/verify-user`, `POST /api/auth/request-password-reset`, `POST /api/auth/reset-password` and `POST /api/auth/change-password`. The global FluentValidation filter validates their request models. Password changes target the authenticated user. Verification decodes the account link and confirms the email and establishes the password in the same transaction. Account verification preserves the account's existing active status.

Password reset requests queue a Hangfire job and return the same response for known and unknown email addresses. The job issues the Identity reset token and populates the existing email template using the configured frontend URL. SMTP delivery failures propagate to Hangfire.

`AuditTrailService` records explicit audit events using the existing request metadata provider. Its paginated query supports actor, endpoint, event, entity, outcome, correlation, IP address and date-range filters.

`POST /api/auth/login` uses Identity password and lockout checks. The success response includes `data.jwtToken`, `data.userType` and `data.fullName`. Login records `LoginSucceeded`, `LoginFailed`, `LoginRejectedLocked` and `AccountLocked` as applicable. Successful events use the `SUCCESS` outcome. Invalid credentials use `FAILED`, and inactive or locked accounts use `DENIED`.

`POST /api/auth/refresh-token` rotates the Secure, HttpOnly, SameSite=Strict `refreshToken` cookie. Tokens are stored as SHA-256 hashes, expire after 30 days, and cannot extend the family beyond 90 days. Reuse of a rotated token revokes the active tokens in its family. `POST /api/auth/logout` revokes the current refresh token, and `POST /api/auth/logout-all` revokes the account's refresh tokens. Issued access tokens retain their configured lifetime. Login and refresh issue no Organisation selection claim.

`PATCH /api/auth/update-recovery-email` stores the authenticated account's recovery address. `POST /api/auth/request-change-email` queues the existing template for delivery to that stored address. `PATCH /api/auth/change-email` verifies the encoded Identity token and updates the email and username in one transaction. Account email links use `/user_create`, `/reset_password` and `/change_email` under the configured frontend URL. Recovery email is nullable for existing accounts.

`GET /api/audit-trails/get-audit-trails` requires the existing Platform permission policy. The versioned seed grants `get-audit-trails` to Super Admin. Authentication event recording reuses the established actor, HTTP, correlation, IP and device-location metadata.

Refresh-token issuance, rotation and revocation use a transaction-scoped SQL Server application lock for the affected user. The lock makes parallel use of the same refresh token observable as one rotation followed by reuse.

Unconfirmed-account cleanup deletes only expired accounts with no Staff or Customer profile, role assignments, Organisation memberships, refresh sessions or idempotency records. This preserves existing provisioned accounts and Organisation history.

The internal refresh service exposes issuance, standalone validation, rotation, access-token refresh, single-token revocation, family revocation, user-wide revocation and both current-account logout operations. The controller exposes login, access refresh and authenticated logout. Standalone validation revokes an active family on replay. The existing refresh schema stores token hashes and same-family replacement IDs. Request IP and User-Agent remain audit metadata.

Bulk account creation validates the batch, locks the referenced roles in a stable order and creates the accounts through Identity in one transaction. Each account receives a generated Identity-policy password and an account email queued after commit. This bulk operation assigns eligible Platform roles. The existing single-account workflows handle creation with Organisation memberships.

The audit metadata provider also exposes field-level accessors over the existing request snapshot. It uses the same actor identification, endpoint metadata, correlation fallback and coordinate validation as automatic auditing.
