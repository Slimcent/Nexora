# SQL Server migrations

`Nexora.Data/Migrations` contains the historical baseline, forward migrations, designer metadata and `NexoraDbContextModelSnapshot`. EF Core uses the API startup project to resolve the context and SQL Server settings. Automatic schema application is limited to Development startup with a configured LocalDB database and automatic initialisation enabled.

The initial migration creates 37 model tables and records its application in `__EFMigrationsHistory`. It includes Identity mappings, domain keys, filtered uniqueness, check constraints, payment decimal precision, audit relationships and idempotency records. The migration also inserts the fixed foundation definitions. [Reference-data seeding](seeding.md)

Migration history records schema and model-data changes applied by EF. After applying migrations, Development initialisation invokes the seed coordinator. Controlled production initialisation separates the migration command from the explicit `--seed-reference-data` command. The seed coordinator records completed versions in `SeedHistory`. No application-managed transaction wraps EF migrations. [Seed completion and migration history](../../database/seeding/seed-history.md)

`AddLookupCodesAndGender` backfills predefined codes and adds the optional account gender relationship. `AddSeedHistory` adds the version ledger. `UseGeneratedLookupIdentifiers` preserves existing rows, removes model-managed reference inserts from the current model, and backfills QR type codes before replacing the QR type constraint. `ProtectSystemLookups` adds the protection flag and backfills existing foundation codes without replaying seed versions. `TrackAuditOutcomes` adds tracking metadata and initialises existing outcomes as active, with the migration UTC time and no user attribution. `AddUserClaimBlacklist` adds audited user permission exclusions and separate uniqueness constraints for global and menu-scoped exclusions. `ScopeUserClaimsToMenus` adds an optional menu reference to direct user claims. Existing claims retain their global scope. `ScopeRoleClaimsToMenus` adds a nullable menu FK and supporting indexes to role claims. Existing rows retain a null menu. Fresh installations apply the migrations in order.

| Recent migration | Schema and data changes |
| --- | --- |
| `AddOrganisationInvitations` | Adds invitation records with a tenant FK, optional role FK, unique token hash and expiry index. |
| `AddOrganisationRolePermissions` | Creates the tenant-role grant table with organisation, role and permission FKs. |
| `DecoupleMenuClaimAssociations` | Backfills menu claim values and role types before replacing the old permission and role relationships. Downgrade requires restoration from a backup. |
| `RenamePermissionClaimValueAndKeyOrganisationRolePermissions` | Renames the persisted permission code to `ClaimValue`, backfills GUID IDs for role grants and preserves uniqueness on organisation, role and permission. |
| `ScopeUserClaimBlacklistAndKeyDirectPermissions` | Adds optional organisation scope and filtered uniqueness to blacklist entries, and backfills direct member grant IDs while retaining unique membership and permission pairs. Existing blacklist entries with a null organisation retain Platform scope. |
| `AddPlanEntitlementId` | Adds and backfills `varchar(36)` GUID IDs before replacing the composite primary key. The unique plan and feature pair and both foreign keys remain. Downgrade restores the composite key. |

LocalDB integration tests cover the blacklist and direct grant migration, as well as the entitlement migration with existing rows, uniqueness enforcement and downgrade followed by re-upgrade. These isolated checks do not establish which migrations are applied to a persistent database.

```mermaid
flowchart LR
    Models["Identity and Fluent API mappings"] --> Model["NexoraDbContext model"]
    Model --> Migration["Schema migrations and model snapshot"]
    Configuration["Validated SQL Server configuration"] --> EF["EF Core tooling"]
    Migration --> EF
    EF --> LocalDB[("NexoraDb")]
```

LocalDB verification applied `InitialCreate` to a new `NexoraDb` on `(localdb)\MSSQLLocalDB`, then applied the forward migrations to the same database. The upgraded model includes 39 tables. SQL Server rejected case variants of existing gender and role codes, including a duplicate role code in another role type. Both constraint probes ran in rolled-back transactions.

The existing local `NexoraDb` was upgraded through `ProtectSystemLookups` and `TrackAuditOutcomes`. SQL Server catalog inspection confirmed the five tracking columns, the required `IsSystemDefined` flag and an unfiltered unique `Code` index on each of the nine lookup tables. The upgrade preserved the nine existing `SeedHistory` entries and initialised tracking metadata on the three existing audit outcomes.
