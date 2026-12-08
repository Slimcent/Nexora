# EF Core interceptors

Production data registration uses `TrackerHelper` and `AuditSaveCoordinator` through the `NexoraDbContext` save lifecycle. It registers no EF Core interceptors.

| Interceptor category | EF Core boundary |
| --- | --- |
| SaveChanges | Save start, completion and failure, including access to tracked changes |
| Command | Relational command execution, results and failures |
| Connection | Database connection opening, closing and failure |
| Transaction | Transaction start, commit, rollback and related failures |

Integration tests attach interceptors to individual contexts to observe save phases, check cancellation propagation and inject transaction failures. Tracking, audit capture and transaction ownership are documented with their respective components. [Tracking](tracking.md) · [Auditing](auditing.md) · [Transactions](transactions.md)
