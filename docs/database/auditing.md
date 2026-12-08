# Auditing

## Overview

Auditing records events, their outcomes and optional IP-derived or device location details.

## Tables

| Entity and table | Purpose and important columns | Keys, indexes and constraints |
| --- | --- | --- |
| `AuditTrail`, `AuditTrails` | Event record. Required UTC `CreatedAt` (`datetime2`). Optional actor ID (`varchar(36)`), actor username (`nvarchar(256)`), endpoint and event names (`nvarchar(200)`), HTTP method (`varchar(10)`), entity type and ID (`nvarchar(100)` and `nvarchar(450)`), description (`nvarchar(1000)`), IP address (`varchar(45)`), user agent (`nvarchar(512)`), and correlation ID (`nvarchar(100)`). `OldValues` and `NewValues` are nullable JSON text (`nvarchar(max)`). | PK `Id` (`varchar(36)`, generated in C#). Required FK `OutcomeId` (`int`), restrict delete. Indexes on `ActorUserId`, `(EntityType, EntityId)`, `CreatedAt` and `CorrelationId`. |
| `AuditOutcome`, `AuditOutcomes` | Result lookup. Required `Code` (`varchar(64)`), `Name` (`nvarchar(50)`), `IsSystemDefined` and `Active` (both `bit`). Optional `Description` (`nvarchar(500)`). Required UTC creation and modification timestamps (`datetime2`) and optional creator and modifier IDs (`varchar(36)`). Foundation codes are `SUCCESS`, `FAILED` and `DENIED`. | PK `Id` (database-generated `int`). Unique indexes on `Code` and `Name`. One outcome can classify many events. |
| `AuditLocation`, `AuditLocations` | Optional location record. `IpCountry` (`nvarchar(100)`), `IpRegion` and `IpCity` (`nvarchar(150)`), IP and device latitude and longitude and device accuracy in metres (`float`), and device capture time (`datetime2`) are all nullable. | PK `Id` (`varchar(36)`, generated in C#). Required and unique FK `AuditTrailId` (`varchar(36)`), restrict delete. Each event can have at most one location. |

## Business rules

`AuditOutcome` implements `ITracker` and `ISystemLookup`. `Active` records availability independently of the protection flag. Outcome changes receive tracking metadata without creating automatic audit events.

Actor and target identifiers are snapshots with no foreign keys to business tables. Deleting a user or a business record leaves its audit history intact.

`PendingAuditEntry` in `Nexora.Data` holds an EF Core entry and its before-and-after values in memory. It has no database mapping.

When enabled, `IpGeolocationMiddleware` supplies IP-derived country, region, city, latitude and longitude as request metadata in `HttpContext.Items`. The audit metadata provider reads these fields through `RequestContextKeys`. Device coordinates, accuracy and capture time remain separate. `NexoraDbContext` writes audit events for tracked entries implementing `IAuditable`, using the business transaction for both persistence phases. [IP geolocation middleware](../shared/middleware.md#ip-geolocation) · [Automatic entity auditing](../shared/data/auditing.md)

## Entity relationship diagram

```mermaid
erDiagram
    AuditOutcomes {
        int Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    AuditTrails {
        varchar(36) Id PK
        int OutcomeId FK
    }
    AuditLocations {
        varchar(36) Id PK
        varchar(36) AuditTrailId FK, UK
    }
    AuditOutcomes ||..o{ AuditTrails : classifies
    AuditTrails ||..o| AuditLocations : has
```

## Flowchart

```mermaid
flowchart TD
    Start["Validate lookup protection and apply tracking"] --> Capture["Capture changes to IAuditable entities"]
    Capture --> Save["Persist business rows and resolve generated identifiers"]
    Save --> Meta["Resolve Success outcome and request metadata"]
    Meta --> Location{Location available?}
    Location -->|Yes| Attach[Attach location record]
    Location -->|No| Persist["Insert audit event in business transaction"]
    Attach --> Persist
```

## Sequence diagram

```mermaid
sequenceDiagram
    participant App as SaveChanges caller
    participant Audit as NexoraDbContext
    participant DB as SQL Server
    App->>Audit: Save tracked changes
    Audit->>Audit: Validate lookup protection and apply tracking
    Audit->>DB: Save business rows within transaction
    DB-->>Audit: Return generated identifiers
    Audit->>DB: Resolve Success and insert event with optional location
    alt Audit succeeds
        Audit-->>App: Return business write count
    else Audit fails
        Audit->>DB: Roll back to savepoint or roll back transaction
        Audit-->>App: Propagate failure
    end
```

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and Fluent API mappings | Implemented |
| Optional IP location metadata in the HTTP request context | Implemented |
| Automatic change capture and transactional persistence | Implemented |
| Audit retention and API access | Not implemented |

Schema deployment status is recorded in the [database index](README.md#implementation-status).
