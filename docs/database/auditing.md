# Auditing

Auditing owns the three Fluent API mappings below. The shared DbContext and migrations are pending, so these tables have not been created.

| Entity and table | Purpose and important columns | Keys, indexes and constraints |
| --- | --- | --- |
| `AuditTrail`, `AuditTrails` | Event record. Required UTC `CreatedAt` (`datetime2`). Optional actor ID (`varchar(36)`), actor username (`nvarchar(256)`), endpoint and event names (`nvarchar(200)`), HTTP method (`varchar(10)`), entity type and ID (`nvarchar(100)` and `nvarchar(450)`), description (`nvarchar(1000)`), IP address (`varchar(45)`), user agent (`nvarchar(512)`), and correlation ID (`nvarchar(100)`). `OldValues` and `NewValues` are nullable JSON text (`nvarchar(max)`). | PK `Id` (`varchar(36)`, generated in C#). Required FK `OutcomeId` (`int`), restrict delete. Indexes on `ActorUserId`, `(EntityType, EntityId)`, `CreatedAt` and `CorrelationId`. |
| `AuditOutcome`, `AuditOutcomes` | Result lookup. Required `Name` (`nvarchar(50)`) and optional `Description` (`nvarchar(500)`). Seed values are Success (1), Failed (2) and Denied (3). | PK `Id` (`int`). Unique index on `Name`. One outcome can classify many events. |
| `AuditLocation`, `AuditLocations` | Optional location record. `IpCountry` (`nvarchar(100)`), `IpRegion` and `IpCity` (`nvarchar(150)`), IP and device latitude and longitude and device accuracy in metres (`float`), and device capture time (`datetime2`) are all nullable. | PK `Id` (`varchar(36)`, generated in C#). Required and unique FK `AuditTrailId` (`varchar(36)`), restrict delete. Each event can have at most one location. |

```mermaid
erDiagram
    AUDIT_OUTCOME ||--o{ AUDIT_TRAIL : classifies
    AUDIT_TRAIL ||--o| AUDIT_LOCATION : has
```

Actor and target identifiers are snapshots with no foreign keys to business tables. Deleting a user or a business record leaves its audit history intact.

`PendingAuditEntry` in `Nexora.Data` holds the EF Core entry and before-and-after values for future processing. It has no database mapping. Audit capture, persistence services, retention, and API access remain pending.
