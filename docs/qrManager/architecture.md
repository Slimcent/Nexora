# QRManager Architecture

## Overview

QRManager defines organisation-owned QR resources, website management, redirects, quota accounting and scan analytics.

It supports static and dynamic QR codes owned by organisations. Access to management operations is governed by organisation permissions and subscription entitlements.

## Module Structure

```text
QRManager/
├── QRManager.Application/
└── QRManager.Interface/
```

| Project | Responsibility |
| --- | --- |
| `QRManager.Application` | QR generation, management, redirects and analytics |
| `QRManager.Interface` | QR service and persistence contracts |
| `Nexora.Models` | QRManager entities and Fluent API configurations in the shared Models project |

HTTP endpoints are hosted by `Nexora.Api`. Persistence is provided by `Nexora.Data`.

## Component Architecture

The diagram presents the module design. Runtime component status is summarised below.

```mermaid
flowchart TB
    API["Nexora.Api"]

    subgraph QRManager
        APP["QR Application Services"]
        GEN["QR Image Generator"]
        CONTRACTS["Service and Persistence Contracts"]
        MODELS["Nexora.Models (QRManager)"]
    end

    SUB["SubscriptionManagement"]
    DATA["Nexora.Data"]
    DB[("SQL Server")]

    API --> APP
    APP --> GEN
    APP --> CONTRACTS
    APP --> MODELS
    APP -->|"Permissions and Entitlements"| SUB

    DATA -.->|Implements persistence contracts| CONTRACTS
    DATA --> DB
```

## QR Code Types

| Capability | Static | Dynamic |
| --- | --- | --- |
| Encoded URL | Customer website | Nexora-managed URL |
| Website update | QR regeneration | Existing QR remains unchanged |
| Public redirect | Not required | Required |
| Scan analytics | Not directly available | Supported |
| Nexora availability required during scanning | No | Yes |

Static QR codes encode website URLs directly.

Dynamic QR codes encode a stable managed URL that resolves to the current website stored in Nexora.

## Domain Model

| Entity | Responsibility |
| --- | --- |
| QrCode | QR details, ownership, website, type and status |
| OrganisationQrUsage | Static and dynamic QR code counts |
| QrScanRecord | Dynamic QR scan information |

### Entity Relationships

```mermaid
erDiagram
    Organisation ||..o{ QrCode : owns
    Organisation ||..o| OrganisationQrUsage : maintains
    QrCode ||..o{ QrScanRecord : records
```

Each QR code belongs to one organisation.

The QR usage record may be absent until initialisation. Each usage row has a separate `Id`. A unique `OrganisationId` foreign key limits the table to one row per organisation.

Dynamic QR codes have unique public codes separate from their internal entity identifiers.

## QR Code Generation

```mermaid
flowchart TD
    A["Create QR Request"] --> B["Validate Website"]
    B --> C["Permission and Entitlement Check"]
    C --> D{"QR Type"}

    D -->|Static| E["Encode Website URL"]
    D -->|Dynamic| F["Generate Unique Public Code"]

    F --> G["Build Managed URL"]

    E --> H["Generate QR Image"]
    G --> H

    H --> I["Return QR Information / Image"]
```

A .NET QR encoding library generates the image.

PNG is the initial output format. Images are generated from saved information rather than stored as binary records in SQL Server.

Generation and download are separate from scanning. An existing QR code is not regenerated when someone scans it.

## Static QR Code Regeneration

Updating the website of a static QR code generates a replacement image.

The saved QR record retains its identity and quota allocation.

Previously downloaded or printed images remain unchanged.

```mermaid
flowchart LR
    A["Edit Website"] --> B["Validate"]
    B --> C["Update QR Record"]
    C --> D["Regenerate Image"]
    D --> E["Download Replacement"]
```

## Dynamic QR Code Redirects

Dynamic QR codes contain a managed URL with a stable public identifier.

```mermaid
sequenceDiagram
    actor Visitor
    participant API as Nexora.Api
    participant QR as QRManager
    participant DB as SQL Server
    participant WEB as Customer Website

    Visitor->>API: GET /r/{code}
    API->>QR: Resolve Public Code
    QR->>DB: Retrieve QR Record
    DB-->>QR: QR Status and Website

    alt Active Code and Valid Website
        QR-->>API: Website URL
        API-->>Visitor: HTTP 302 Redirect
        Visitor->>WEB: Open Website
    else Invalid or Disabled Code
        API-->>Visitor: Error Response
    end
```

Dynamic redirects use temporary HTTP redirects with appropriate cache-control behaviour.

Public redirect requests do not require authentication. Management operations require authorised organisation access.

## Usage Counters

The schema stores static and dynamic counters in `OrganisationQrUsage`. The planned reservation transaction will read the current plan entitlement, check `MaxStaticQrCodes` or `MaxDynamicQrCodes` and update the applicable counter with the QR mutation. A null limit is unlimited and zero disables creation. The seeded Free entitlement allows five static codes and two dynamic codes. Scan storage is mapped. Recording scans, redirects and advanced analytics require runtime implementation.

`OrganisationQrUsage` maintains the number of saved, non-deleted QR codes belonging to each organisation.

| Operation | Count Behaviour |
| --- | --- |
| Create static QR | Increment static count |
| Create dynamic QR | Increment dynamic count |
| Regenerate static QR | Unchanged |
| Update dynamic website | Unchanged |
| Download QR image | Unchanged |
| Disable QR code | Unchanged |
| Delete QR code | Decrement the relevant count once |
| Scan dynamic QR | Unchanged |

Counters are maintained summaries of QR records, not independent sources of QR ownership information.

### Transaction Management

The proposed quota reservation and QR write share one database transaction.

```mermaid
flowchart TD
    A["Create QR Request"] --> B["Resolve Allowed Limit"]
    B --> C["Begin Transaction"]
    C --> D{"Reserve Available Quota"}

    D -->|Unavailable| E["Rollback"]
    D -->|Available| F["Insert QR Record"]

    F --> G{"Insert Successful?"}
    G -->|No| E
    G -->|Yes| H["Commit Transaction"]
```

Planned atomic conditional updates will prevent concurrent requests from exceeding the organisation's quota.

The implementation will need to initialise the counter safely and coordinate subscription changes with quota reservations.

The design also requires transactional deletion and a one-time quota release.

## Scan Analytics

The planned dynamic redirect workflow will record scans for reporting.

Scan records and analytics counters are separate from QR creation counters.

The reporting design covers scan totals and activity over selected periods.

Analytics failures are isolated from redirect availability where feasible.

## Performance and Caching

The baseline redirect design uses indexed SQL Server lookups.

```mermaid
flowchart TD
    A["Dynamic QR Request"] --> B["Nexora.Api"]
    B --> C{"Cached QR Record?"}

    C -->|Yes| F["Validate Status and Redirect"]
    C -->|No| D["Database Lookup"]
    D --> E["Cache Result"]
    E --> F
```

Cache invalidation is required when websites or QR statuses change. SQL Server remains the source of truth.

## Security

Protected QR operations enforce organisation membership, permissions and resource ownership.

Website URLs are validated before use. Dynamic redirects use recognised URL schemes and apply safeguards against malicious or abusive links.

Public QR identifiers are unique and independent of internal database identifiers.

## Testing

The unit test design covers QR generation, website validation, regeneration, redirect decisions and quota rules.

The integration test design covers database persistence, public redirects, tenant isolation, transaction rollback, concurrent quota reservations and count consistency.

## Implementation Status

| Component | Status |
| --- | --- |
| QR entities, type seeds and Fluent API mappings | Implemented |
| QR generation, redirects, quota transactions and scan reporting | Design specified |
| Shared `NexoraDbContext` and SQL Server registration | Implemented |
| SQL Server migrations and mapping tests | Implemented |
| QR runtime services, routes and automated business tests | Planned |
| Cache adoption, detailed analytics, retention and automated-traffic handling | Unspecified |

The [database guide](../database/qr-manager.md) records configured constraints.
