# Automatic entity auditing

## Scope

`NexoraDbContext` records created, updated and deleted events for tracked entries implementing `IAuditable`. This marker is independent of `ITracker`. Accounts, claims, roles, role assignments and refresh tokens are audited for security. Organisations, memberships, permissions, plans, features, entitlements, subscriptions, invoices, payments, QR definitions, menus and menu claims are audited for administrative or business accountability.

The change tracker supplies the events. Raw SQL, bulk updates and deletes, and database cascades affecting untracked rows fall outside this lifecycle.

## Capture and metadata

Tracking metadata is applied before capture. `PendingAuditEntry` holds the EF entry, original state, entity type, identifier and snapshots in memory. Creation records contain new values, deletion records contain original values, and update records contain only changed properties. The coordinator trusts original snapshots for queried entries and successfully inserted entries. Setting an attached entry to `Unchanged` or saving a partial update leaves the detached baseline unverified. Detached updates and deletions, and changes whose baselines were invalidated by a Unit of Work rollback, read original values from the database. Generated identifiers and insertion values are resolved after the business write. Composite identifiers are stored as ordered JSON arrays.

Snapshots omit primary keys and maintain separate infrastructure and sensitive-property exclusions. Infrastructure exclusions cover tracking timestamps and actor fields, concurrency metadata and normalised Identity fields. Sensitive exclusions cover private Identity fields, claim values, provider references, selected URLs and QR codes, and property names containing password, token, secret or credential. Payment amounts and statuses remain auditable. The policy matches property names and cannot redact secrets embedded in otherwise auditable values.

Exact property exclusions use `nameof` for mapped CLR members. `AppConstants.Auditing` supplies the read-only sensitive keyword collection, the conventional row-version name and stable audit event and outcome names. Keyword matching uses ordinal case-insensitive substrings and excludes matching properties from both original and new snapshots. Changes limited to sensitive business fields can generate an event without a value snapshot. Updates limited to infrastructure fields and unchanged entries generate no event.

`AuditMetadataProvider` captures the authenticated actor, endpoint name, method, connection IP, user agent and resolved correlation ID. The HTTP trace identifier supplies a fallback for requests without a correlation item. Background operations can supply an authenticated actor independently of HTTP. A save without an actor is attributed to the system in its description.

The provider reads IP location fields already resolved in `HttpContext.Items`. Device location is client-supplied metadata from `X-Device-Latitude`, `X-Device-Longitude`, `X-Device-Accuracy` and `X-Device-Location-Captured-At`. Device coordinates are accepted as a valid pair, with optional accuracy and an ISO 8601 capture date and time normalised to UTC. IP and device fields remain separate. An audit location is stored when there is usable IP data or a valid device coordinate pair. [IP geolocation middleware](../middleware.md#ip-geolocation)

## Persistence

`AuditSaveCoordinator` invokes the existing change-capture, trail-construction and outcome extensions. `AuditContextExtensions` prepares snapshots, `AuditTrailContextExtensions` resolves generated keys and constructs the records, and `AuditOutcomeContextExtensions` resolves the `Success` lookup row. A missing outcome prevents the business operation from committing. The initial migration inserts audit outcomes, and the repair seeder persists missing outcomes before saving audited roles. [Foundation reference-data seeding](seeding.md)

The business tracker retains pending states until the whole save succeeds and can continue to retain them when the caller uses `SaveChanges(false)`. A second save through that tracker could attempt the business writes again. The coordinator uses an isolated context for audit writes. That context borrows the connection and provider transaction, calls the base EF save path, and releases only its own context and transaction wrapper.

```mermaid
sequenceDiagram
    participant Caller
    participant Context as NexoraDbContext
    participant Coordinator as AuditSaveCoordinator
    participant Metadata as AuditMetadataProvider
    participant Writer as Audit change tracker
    participant DB as Relational database
    Caller->>Context: SaveChanges
    Context->>Context: Apply tracking metadata
    Context->>Coordinator: Coordinate audited save
    Coordinator->>Coordinator: Prepare pending entries
    Coordinator->>Context: Invoke base EF save
    Context->>DB: Save business changes inside transaction
    Coordinator->>Metadata: Capture actor and request metadata
    Coordinator->>Writer: Supply audit rows and resolved identifiers
    Writer->>DB: Insert trails and optional locations in the same transaction
    Coordinator-->>Context: Complete save lifecycle
    Context-->>Caller: Return business write count
```

Audit persistence failures trigger transaction cleanup and a structured warning containing the exception type. The exception propagates to the caller. [Transaction ownership and rollback](transactions.md) · [Auditing tables](../../database/auditing.md)
