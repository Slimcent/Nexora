# Nexora — System Architecture

## 1. Overview

Nexora is a multi-tenant SaaS application for creating, managing and tracking static and dynamic QR codes. It supports organisation-based access, subscription plans, feature entitlements and usage limits.

The solution follows a **modular monolith architecture**, with two business modules sharing a single ASP.NET Core API and persistence infrastructure.

- **SubscriptionManagement** manages organisations, memberships, authorisation, subscription plans and entitlements.
- **QRManager** manages QR code generation, website updates, redirects, usage counters and scan analytics.
- **Shared** contains the API host and database infrastructure used by both modules.

The solution targets .NET 10. SQL Server and Entity Framework Core are the planned persistence technologies.

## 2. System Architecture

```mermaid
flowchart TB
    Client["Web Client / API Consumer"]
    Visitor["QR Code Visitor"]
    Website["Customer Website"]

    subgraph Nexora["Nexora Application"]
        API["Nexora.Api"]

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
│   │   ├── SubscriptionManagement.Interface/
│   │   └── SubscriptionManagement.Models/
│   │
│   ├── QRManager/
│   │   ├── QRManager.Application/
│   │   ├── QRManager.Interface/
│   │   └── QRManager.Models/
│   │
│   └── Shared/
│       ├── Nexora.Api/
│       └── Nexora.Data/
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
│   └── Shared/
│       └── Nexora.IntegrationTests/
│
├── docs/
│   ├── subscriptionManagement/
│   │   ├── architecture.md
│   │   ├── decisions.md
│   │   └── development/
│   │       └── 001-domain-design.md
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
│   └── README.md
│
├── .gitattributes
├── .gitignore
├── LICENSE.txt
├── Nexora.slnx
└── README.md
```

The repository contains eight source projects and five test projects. The documentation paths shown above represent the documentation structure being established; the Markdown files are not included in the currently inspected GitHub tree.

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
    S --> SM["Models"]

    Q --> QA["Application"]
    Q --> QI["Interface"]
    Q --> QM["Models"]

    SH --> API["Nexora.Api"]
    SH --> DATA["Nexora.Data"]

    TEST --> ST["SubscriptionManagement Tests"]
    TEST --> QT["QRManager Tests"]
    TEST --> IT["Nexora Integration Tests"]

    DOC --> SD["SubscriptionManagement Documentation"]
    DOC --> QD["QRManager Documentation"]
    DOC --> AD["Shared Documentation"]
```

## 4. Project Responsibilities

### 4.1 Source Projects

| Project | Responsibility |
| --- | --- |
| `SubscriptionManagement.Application` | Organisation, membership, subscription and entitlement business logic |
| `SubscriptionManagement.Interface` | Service and persistence contracts for the subscription module |
| `SubscriptionManagement.Models` | Subscription domain entities, requests and responses |
| `QRManager.Application` | QR code generation, website management, redirects and analytics |
| `QRManager.Interface` | QR management service and persistence contracts |
| `QRManager.Models` | QR code entities, requests and responses |
| `Nexora.Api` | HTTP endpoints, middleware, authentication configuration and dependency injection |
| `Nexora.Data` | EF Core persistence, entity configurations, repositories, transactions and migrations |

### 4.2 Test Projects

| Project | Coverage |
| --- | --- |
| `SubscriptionManagement.UnitTests` | Subscription rules, entitlements, memberships and permissions |
| `SubscriptionManagement.IntegrationTests` | Subscription persistence, constraints and database behaviour |
| `QRManager.UnitTests` | QR generation, website validation, regeneration and quota rules |
| `QRManager.IntegrationTests` | QR persistence, redirects, transactions and concurrency |
| `Nexora.IntegrationTests` | Shared API behaviour and cross-module integration |

The test projects exist in the solution. Test cases, testing frameworks and infrastructure will be added during implementation.

### 4.3 Documentation

| Location | Content |
| --- | --- |
| `docs/shared` | System architecture, shared decisions and development records |
| `docs/subscriptionManagement` | Subscription domain architecture, decisions and development records |
| `docs/qrManager` | QR management architecture, decisions and development records |

Architecture documents describe the system structure and behaviour. Decision documents record technical choices and their rationale. Development records describe implemented functionality and verification results.

## 5. Application Dependencies

The planned dependency structure separates HTTP handling, application services, contracts, domain models and persistence.

```mermaid
flowchart TB
    API["Nexora.Api"]

    SA["SubscriptionManagement.Application"]
    SI["SubscriptionManagement.Interface"]
    SM["SubscriptionManagement.Models"]

    QA["QRManager.Application"]
    QI["QRManager.Interface"]
    QM["QRManager.Models"]

    DATA["Nexora.Data"]

    API --> SA
    API --> QA
    API --> DATA

    SA --> SI
    SA --> SM

    QA --> QI
    QA --> QM
    QA --> SI

    DATA --> SI
    DATA --> SM
    DATA --> QI
    DATA --> QM
```

Nexora.Api acts as the composition root, registering application services and persistence implementations through dependency injection.

QRManager uses SubscriptionManagement contracts to evaluate permissions and feature entitlements. SubscriptionManagement remains independent of QR code generation.

Nexora.Data implements the persistence contracts required by both modules.

The diagram represents intended project dependencies. The inspected project files do not yet contain the corresponding project references.

## 6. Application Request Flow

Protected operations follow the application's authentication, authorisation and business validation boundaries.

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

The target persistence design uses one SQL Server database and a shared EF Core DbContext.

Each module owns its domain models and business rules. Nexora.Data contains the corresponding persistence configurations and implementations.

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
    USER ||--o{ MEMBERSHIP : has
    ORGANISATION ||--o{ MEMBERSHIP : contains

    ORGANISATION ||--o{ SUBSCRIPTION : owns
    PLAN ||--o{ SUBSCRIPTION : defines

    PLAN ||--o{ PLAN_ENTITLEMENT : contains
    FEATURE ||--o{ PLAN_ENTITLEMENT : configures

    ORGANISATION ||--o{ QR_CODE : owns
    ORGANISATION ||--|| ORGANISATION_QR_USAGE : maintains

    QR_CODE ||--o{ QR_SCAN_RECORD : records
```

This diagram represents logical domain relationships, not an implemented database schema.

An organisation maintains one current subscription, while historical subscriptions can be retained. Memberships associate users with organisations and their assigned access roles.

QRManager maintains separate counts for static and dynamic QR codes.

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

Nexora's planned security model combines authentication, organisation-scoped authorisation and subscription entitlements.

Authentication establishes user identity. Membership and permission validation determine access to organisation resources.

Subscription entitlements determine whether a feature is available under the organisation's current plan.

Public QR redirects do not require authentication. Redirect resolution validates the public code, QR status and configured website.

Tenant isolation is enforced through application-level ownership checks and tenant-aware persistence operations.

## 10. Testing Architecture

Testing follows the same business boundaries as the source projects.

```mermaid
flowchart TB
    subgraph Unit["Unit Tests"]
        SU["SubscriptionManagement.UnitTests"]
        QU["QRManager.UnitTests"]
    end

    subgraph Integration["Integration Tests"]
        SI["SubscriptionManagement.IntegrationTests"]
        QI["QRManager.IntegrationTests"]
        NI["Nexora.IntegrationTests"]
    end

    SU --> SB["Subscription Business Rules"]
    QU --> QB["QR Business Rules"]

    SI --> DB[("SQL Server Testcontainers")]
    QI --> DB

    NI --> API["Nexora.Api"]
    API --> DB
```

Unit testing covers business decisions and isolated application behaviour.

Integration testing covers persistence, API responses, database constraints, tenant isolation, transaction rollback and concurrency.

SQL Server Testcontainers is the planned integration-testing infrastructure.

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

Both modules run within the same application process.

Dynamic QR redirects use indexed database lookups in the initial design. Caching, background analytics processing and additional application instances are future scaling options.

External billing integration will introduce payment-provider communication and webhook processing without changing the existing module boundaries.

## 12. Technology Stack

| Area | Technology |
| --- | --- |
| Language | C# |
| Framework | .NET 10 |
| API | ASP.NET Core |
| Architecture | Modular Monolith |
| Database | SQL Server — planned |
| ORM | Entity Framework Core — planned |
| Authentication | ASP.NET Core Identity — planned |
| Unit Testing | xUnit — planned |
| Integration Testing | xUnit and Testcontainers — planned |
| Containerisation | Docker — planned |
| CI/CD | GitHub Actions — planned |
| Observability | OpenTelemetry — planned |

The API currently references Microsoft.AspNetCore.OpenApi and Swashbuckle.AspNetCore.SwaggerUI.

Additional technologies will be recorded as they are introduced.

## 13. Implementation Status

The repository currently contains:

- The Nexora .NET 10 solution.
- Eight source project files.
- Five test project files.
- The ASP.NET Core API host.
- OpenAPI and Swagger UI configuration.
- The default weather-forecast example.
- The root README and MIT licence.

The application currently remains at the project foundation stage.

Domain entities, application services, persistence configuration, business endpoints, database migrations and automated business tests have not yet been implemented in the inspected repository.

The architectural diagrams describe the intended design. Implementation details and verification results will be updated as development progresses.