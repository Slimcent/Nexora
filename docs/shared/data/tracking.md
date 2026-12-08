# Entity tracking

`NexoraDbContext` applies `TrackerHelper` before audit snapshots and persistence. Each save uses one UTC instant from `TimeProvider`. An asynchronous save checks cancellation before applying metadata.

| Entity state | Metadata |
| --- | --- |
| Added | Sets `CreatedAt` and `UpdatedAt` to the save timestamp. An authenticated actor with a non-blank identifier becomes `CreatedBy`. Otherwise the supplied creator is retained. `UpdatedBy` matches the resulting creator. |
| Modified | Sets `UpdatedAt` and applies an available actor to `UpdatedBy`. With no actor, the previous updater is retained. Creation columns are excluded from updates. |
| Unchanged or deleted | Existing tracking metadata is preserved. |

`TrackerHelper` preserves `Active`. For tracked modifications it restores the original creation metadata in memory. For detached updates it excludes creation columns from persistence without loading their values into the detached instance.

```mermaid
flowchart LR
    Save["SaveChanges"] --> Actor["Resolve actor and UTC timestamp"]
    Actor --> Tracker["Apply ITracker metadata"]
    Tracker --> Audit["AuditSaveCoordinator captures IAuditable changes"]
    Audit --> Persist["Persist changes"]
```

Tracking and automatic audit selection use separate interfaces. The coordinator verifies persisted audit baselines separately from EF entity state. [Automatic entity auditing](auditing.md)
