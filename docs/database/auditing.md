# Auditing

## Overview

Auditing records events, their outcomes and optional IP-derived or device location details.

## Tables

| Entity and table | Purpose and important columns | Keys, indexes and constraints |
| --- | --- | --- |
| `AuditTrail`, `AuditTrails` | Event record. Required UTC `CreatedAt` (`datetime2`). Optional actor ID (`varchar(36)`), actor username (`nvarchar(256)`), endpoint and event names (`nvarchar(200)`), HTTP method (`varchar(10)`), entity type and ID (`nvarchar(100)` and `nvarchar(450)`), description (`nvarchar(1000)`), IP address (`varchar(45)`), user agent (`nvarchar(512)`), and correlation ID (`nvarchar(100)`). `OldValues` and `NewValues` are nullable JSON text (`nvarchar(max)`). | PK `Id` (`varchar(36)`, generated in C#). Required FK `OutcomeId` (`int`), restrict delete. Indexes on `ActorUserId`, `(EntityType, EntityId)`, `CreatedAt` and `CorrelationId`. |
| `AuditOutcome`, `AuditOutcomes` | Result lookup. Required `Name` (`nvarchar(50)`) and optional `Description` (`nvarchar(500)`). Seed values are Success (1), Failed (2) and Denied (3). | PK `Id` (`int`). Unique index on `Name`. One outcome can classify many events. |
| `AuditLocation`, `AuditLocations` | Optional location record. `IpCountry` (`nvarchar(100)`), `IpRegion` and `IpCity` (`nvarchar(150)`), IP and device latitude and longitude and device accuracy in metres (`float`), and device capture time (`datetime2`) are all nullable. | PK `Id` (`varchar(36)`, generated in C#). Required and unique FK `AuditTrailId` (`varchar(36)`), restrict delete. Each event can have at most one location. |

## Business rules

Actor and target identifiers are snapshots with no foreign keys to business tables. Deleting a user or a business record leaves its audit history intact.

`PendingAuditEntry` in `Nexora.Data` holds an EF Core entry and its before-and-after values in memory. It has no database mapping.

## Entity relationship diagram

```mermaid
erDiagram
    AuditOutcomes {
        int Id PK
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

Audit event recording.

```mermaid
flowchart TD
    Start[Capture event and outcome] --> Meta[Prepare metadata and changed values]
    Meta --> Location{Location available?}
    Location -->|Yes| Attach[Attach location record]
    Location -->|No| Persist[Persist audit event]
    Attach --> Persist
```

## Sequence diagram

Audit event recording.

```mermaid
sequenceDiagram
    participant App as Application operation
    participant Audit as Audit writer
    participant DB as SQL Server
    App->>Audit: Supply outcome, metadata and changes
    Audit->>DB: Resolve outcome lookup
    Audit->>DB: Insert event and optional location
    DB-->>Audit: Confirm audit write
```

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and Fluent API mappings | Implemented |
| Execution flow | Design specified |
| Audit capture, persistence, retention and API access | Not implemented |

Schema deployment status is recorded in the [database index](README.md#implementation-status).
