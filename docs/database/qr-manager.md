# QRManager

## Overview

QRManager owns tenant QR codes, their type lookup, usage counters and scan records. Codes, types and counters define [tracking properties](README.md#shared-tracking-properties).

## Tables

Business IDs and their foreign keys use `varchar(36)`. Type IDs use `bigint`.

| Entity and table | Purpose and columns | Keys, indexes and constraints |
| --- | --- | --- |
| `QrCode`, `QrCodes` | Organisation-owned QR resource with `Name` (`nvarchar(200)`), `WebsiteUrl` (`nvarchar(2048)`), optional `PublicCode` (`varchar(64)`, binary collation), and optional `DeletedAt` (`datetimeoffset`). | PK `Id`. Required `OrganisationId` FK. Required composite FK `(QrCodeTypeId, QrCodeTypeCode)` references the lookup's `(Id, Code)` alternate key. Unique filtered index on non-null public codes. `CK_QrCodes_PublicCode` requires a null public code for `STATIC` and a non-empty public code for `DYNAMIC`. `CK_QrCodes_Deleted` requires deleted codes to be inactive. |
| `QrCodeType`, `QrCodeTypes` | Type lookup with `Name` (`nvarchar(50)`). Seeds Static (1) and Dynamic (2). | PK `Id` (`bigint`), unique `Name`. The public-code check uses these type IDs. |
| `OrganisationQrUsage`, `OrganisationQrUsages` | Optional counter row. Required `StaticCount` and `DynamicCount` (`bigint`) each default to zero in SQL. | PK `Id` (`varchar(36)`, initialised in C#). Required, unique `OrganisationId` FK (`varchar(36)`), permitting at most one row per tenant. `CK_OrganisationQrUsages_StaticCount` and `CK_OrganisationQrUsages_DynamicCount` require nonnegative counts. `Active` has a SQL default of true. |
| `QrScanRecord`, `QrScanRecords` | Individual scan with `ScannedAt` (`datetimeoffset`). | PK `Id`, required FK `QrCodeId`. Index on `(QrCodeId, ScannedAt)`. |

## Business rules

All foreign keys restrict deletion. Disabling a code retains its quota allocation. Deleting a code releases its allocation once. Creation and quota reservation, and deletion and quota release, require atomic operations. Redirect resolution records scans only for eligible dynamic codes.

The usage mapping configures tracking directly. It does not configure the shared UTC read conversion.

## Entity relationship diagram

```mermaid
erDiagram
    Organisations {
        varchar(36) Id PK
    }
    QrCodes {
        varchar(36) Id PK
        varchar(36) OrganisationId FK
        bigint QrCodeTypeId FK
        varchar(64) QrCodeTypeCode FK
    }
    QrCodeTypes {
        bigint Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    OrganisationQrUsages {
        varchar(36) Id PK
        varchar(36) OrganisationId FK,UK
    }
    QrScanRecords {
        varchar(36) Id PK
        varchar(36) QrCodeId FK
    }
    Organisations ||..o{ QrCodes : owns
    Organisations ||..o| OrganisationQrUsages : maintains
    QrCodeTypes ||..o{ QrCodes : classifies
    QrCodes ||..o{ QrScanRecords : records
```

## Flowchart

Workflow for qR creation and quota reservation.

```mermaid
flowchart TD
    A[Resolve tenant entitlement] --> B[Begin transaction and initialise counter if absent]
    B --> C{Quota available?}
    C -->|No| D[Roll back]
    C -->|Yes| E[Reserve quota and insert QR code]
    E --> F[Commit both changes]
```

## Sequence diagram

Interaction for qR creation and quota reservation.

```mermaid
sequenceDiagram
    actor Client
    participant QR as QRManager service
    participant DB as SQL Server
    Client->>QR: Request QR creation
    QR->>DB: Begin transaction and resolve applicable limit
    QR->>DB: Initialise counter if absent and attempt reservation
    alt Quota available
        QR->>DB: Insert QR code and commit
        QR-->>Client: Return code
    else Quota unavailable
        QR->>DB: Roll back
        QR-->>Client: Reject request
    end
```

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and Fluent API mappings | Implemented |
| SQL Server schema and model verification | Implemented |
| Execution flow | Design specified |
| QR generation, transactional quota operations and redirects | Not implemented |

Schema deployment status is recorded in the [database index](README.md#implementation-status).
