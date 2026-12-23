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
| `RenameOrganisationPermissionTables` | Renames Organisation role and direct member grant tables to `OrganisationRoleClaims` and `OrganisationUserClaims` while preserving records. |
| `AddOrganisationMembershipIsCurrent` | Defaults existing membership selections to false and permits at most one current membership per user. |
| `SimplifySubscriptionEntitlements` | Consolidates supported legacy QR entitlements per plan, drops the obsolete feature catalogue, and renames the history table in place. |
| `AddAccountRecoveryEmail` | Adds nullable `nvarchar(256)` recovery email storage to `AspNetUsers`. Existing accounts retain their current email and start with no recovery email. |
| `ConsolidateIdentityAuthorisation` | Moves membership roles to `AspNetUserRoles`, scopes direct claims by membership, removes the three obsolete authorization tables and removes the obsolete Customer role. |

LocalDB integration tests cover the blacklist and direct grant migration, the historical entitlement ID migration in both directions, and the subscription model upgrade with existing rows, uniqueness enforcement and rollback on unsupported legacy values. These isolated checks do not establish which migrations are applied to a persistent database.

```mermaid
flowchart LR
    Models["Identity and Fluent API mappings"] --> Model["NexoraDbContext model"]
    Model --> Migration["Schema migrations and model snapshot"]
    Configuration["Validated SQL Server configuration"] --> EF["EF Core tooling"]
    Migration --> EF
    EF --> LocalDB[("NexoraDb")]
```

LocalDB verification applied `InitialCreate` to a new `NexoraDb` on `(localdb)\MSSQLLocalDB`, then applied the forward migrations to the same database. That historical upgrade included 39 tables. SQL Server rejected case variants of existing gender and role codes, including a duplicate role code in another role type. Both constraint probes ran in rolled-back transactions.

The existing local `NexoraDb` was upgraded through `ProtectSystemLookups` and `TrackAuditOutcomes`. SQL Server catalog inspection confirmed the five tracking columns, the required `IsSystemDefined` flag and an unfiltered unique `Code` index on each of the nine lookup tables. The upgrade preserved the nine existing `SeedHistory` entries and initialised tracking metadata on the three existing audit outcomes.


### Subscription schema upgrade

Inspect legacy catalogue and entitlement rows and retain a SQL Server backup before deployment. The upgrade converts active and enabled QR count grants to their saved limits, including null for unlimited. Absent or unavailable grants become zero. Advanced analytics becomes a boolean. Custom entitlement codes, numeric analytics limits and positive limits stored on unavailable grants stop the migration for explicit conversion. Each plan retains one entitlement row, preferring an active row and then the oldest row by creation time and ID. Individual legacy feature rows and their separate tracking metadata are removed. A restore from the pre-upgrade backup is required for an exact downgrade.

The table rename from `SubscriptionChanges` to `SubscriptionHistories` preserves IDs, values and references. The migration leaves plans, subscriptions, memberships and seed history in place. Apply the schema upgrade before running the new foundation seed operation.

### Data checks for ConsolidateIdentityAuthorisation

The transition copies each membership's role into `AspNetUserRoles` before dropping the membership's legacy role column. Direct Organisation user claims become membership-scoped Identity claims. Each copied claim retains its active status only if both the grant and the former catalogue entry were active. The composite membership foreign keys require the assignment and membership to belong to the same user.

The migration stops on incompatible or conflicting assignments, duplicate claim keys, and scoped role grants that require a business decision. A global role grant would broaden those legacy tenant-specific rights. Moving them to direct user claims would make the rights outlive a role change. A legacy Customer assignment can be migrated when the existing membership context identifies the intended Admin assignment without overriding an unrelated role.

Take a recoverable database backup before running this migration on an existing database. Restore that backup to reverse the data transition.
