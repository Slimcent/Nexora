# Foundation reference-data seeding

## Definitions and ownership

`SeedingConstants` separates lookup codes, names and descriptions from seed operation identifiers and versions. `Seed.Foundation` supplies the lookup definitions. `SeedApplicationData` registers the following operations in dependency order.

| Operation | Version | Seed class |
| --- | ---: | --- |
| `AUDIT_OUTCOME` | 1 | `SeedAuditData` |
| `USER_TYPE` | 1 | `SeedUserTypeData` |
| `ROLE_TYPE` | 1 | `SeedRoleTypeData` |
| `QR_CODE_TYPE` | 1 | `SeedQrCodeTypeData` |
| `PLAN` | 1 | `SeedPlanData` |
| `INFORMATION_UPDATE_PERMISSIONS` | 1 | Seeds both update permission catalogue entries and the Platform Super Admin Staff grant. |
| `STATUS_TOGGLE_PERMISSIONS` | 1 | Adds the two Platform status toggle permissions and grants them to the system-defined Super Admin. Existing grants and menus are preserved. |
| `INFORMATION_READ_PERMISSIONS` | 1 | Adds the Staff profile read permission and its Super Admin Platform grant. |
| `ORGANISATION_READ_PERMISSION` | 1 | Adds the Organisation details permission and the Super Admin Platform grant for the same endpoint. |
| `AUDIT_READ_PERMISSION` | 1 | Adds the Platform audit read permission and grants it to Super Admin. |
| `SCOPED_IDENTITY_ROLE_CLAIMS` | 1 | Seeds the Organisation selection claim on Owner, Admin and Member, and the Platform Staff creation and user organisation read claims on Super Admin. |
| `SCOPED_MENU_CLAIMS` | 1 | Adds missing Platform and Organisation endpoint associations to the Administration menu, including Organisation selection and user organisation lookup. Preserves existing associations and does not create role or user grants. |
| `PLAN_ENTITLEMENT` | 1 | `SeedPlanData`, depending on `PLAN` version 1 |
| `SUBSCRIPTION_STATUS` | 1 | `SeedSubscriptionStatusData` |
| `INVOICE_STATUS` | 1 | `SeedInvoiceStatusData` |
| `PAYMENT_STATUS` | 1 | `SeedPaymentStatusData` |
| `GENDER` | 1 | `SeedGenderData` |
| `ROLE` | 1 | `SeedRoleData` |
| `ROLE_CLAIMS` | 1 | `SeedAdministrationData` |
| `MENU` | 1 | `SeedAdministrationData` |
| `ROLE` | 2 | `SeedRoleData` |

`SeedValidationExtensions.Validate` checks required definitions, duplicate lookup codes, required names and descriptions, and role scopes. Each lookup operation also validates its own definition codes before staging rows. Duplicate codes in those definitions fail case-insensitively, including when the code is already in the database. A single definition that matches a stored code is skipped. The coordinator validates positive versions, unique operation keys, unique dependencies, dependency order and the presence of the preceding version. `SeedOperation` holds a read-only copy of its dependency list.

`SeedBatch` materialises each required catalogue projection on first access, using no-tracking queries. Lookup classes supply typed code selectors for the SQL projection and for EF's tracked entities. Initial catalogue operations insert missing records and preserve existing names and descriptions. System lookup seeds mark inserted records as system-defined. The DbContext applies `ITracker` metadata to tracked catalogue records, including plans, features and audit outcomes. Automatic auditing remains governed by `IAuditable`. The [DbContext save pipeline](dbcontext.md#system-defined-lookup-protection) enforces lookup protection for seeding and application writes. Role-type seeding and role seeding share a code-to-ID projection. Role seeding loads role IDs, codes, role-type IDs and normalised names once. Tracked additions are visible to later operations before persistence. An operation that requires an intermediate save calls `SeedBatch.SaveChangesAsync`. Only after the context finishes both application and audit persistence does the batch record generated role-type IDs and retain successfully inserted role and lookup codes. Code comparisons are case-insensitive, and conflicting role or role-type codes report the catalogue and code. A staged role type can be referenced through its navigation property while its ID is temporary. System lookup code validation and its Fluent API mappings share the same length limit. Completed or unrelated catalogues remain unloaded unless a pending operation needs them as a dependency.

Numeric lookup IDs are database-generated. Roles use the persisted role-type ID when available and a navigation to the staged parent otherwise. EF inserts a staged parent before its dependent rows and propagates the generated key in the same save. Roles preserve existing Identity IDs and use `RoleManager<ApplicationRole>` to stage missing roles. `ROLE` version 1 depends on `ROLE_TYPE` and `AUDIT_OUTCOME` because its writes require a valid role scope and the success outcome for automatic auditing.

## Execution

`SeedApplicationData.EnsurePopulated` reads [SeedHistory](../../database/seeding/seed-history.md) through the configured execution strategy before opening a transaction. If every registered version is complete, it returns without querying lookup tables. A pending batch opens one serializable transaction. On SQL Server, a parameterised scalar command executes `sp_getapplock` on the active EF connection and transaction. The command acquires the exclusive `Nexora.ReferenceData` resource with transaction ownership. A negative result aborts the batch. The coordinator rereads history once under the lock and recalculates the pending operations.

```mermaid
flowchart TD
    Start["Load and validate ordered registry"] --> History["Read SeedHistory through the execution strategy"]
    History --> Pending{"Pending versions?"}
    Pending -->|No| Done["Finish without lookup queries"]
    Pending -->|Yes| Begin["Begin one serializable transaction"]
    Begin --> Lock["Acquire one transaction-owned application lock"]
    Lock --> Recheck{"Pending after one history recheck?"}
    Recheck -->|No| Commit["Commit and release lock"]
    Recheck -->|Yes| CheckCodes["Validate each operation's definition codes"]
    CheckCodes --> Read["Load each required projection once and reuse it across operations"]
    Read --> Stage["Reconcile tracked changes and resolve dependencies before staging rows"]
    Stage --> Save["Stage completion rows and save through the DbContext"]
    Stage -->|Intermediate save required| Intermediate["Save through the DbContext and refresh snapshots after audit succeeds"]
    Intermediate --> CheckCodes
    Intermediate -->|Failure| Rollback
    Save --> Commit
    Commit -->|Uncertain result and retry strategy enabled| Verify["Verify all attempted versions in committed SeedHistory"]
    Verify -->|Confirmed| Confirmed["Finish without replaying the batch"]
    Verify -->|Unconfirmed and retried| Begin
    Lock -->|Failure| Rollback["Roll back batch and release lock"]
    Stage -->|Failure| Rollback
    Save -->|Failure| Rollback
```

The coordinator stages all pending completion rows and calls `SeedBatch.SaveChangesAsync` once for the current registry. The final save skips snapshot refresh because no operations follow it. EF orders dependent inserts and propagates generated keys. If this save includes new audited roles, the existing audit infrastructure persists their audit records in the same transaction. The batch holds the application lock until commit or rollback. The unique index on `(Code, Version)` protects the completion key.

Failure rolls back every pending operation in the batch, including completion rows. Earlier committed versions remain intact. Each execution-strategy attempt starts with a clear change tracker and a fresh `SeedBatch` after the history check under the lock. The projections never outlive that attempt. A later execution can retry a failed batch. If a configured execution strategy detects an uncertain commit, it checks that every completion key from the attempt exists in committed history. A confirmed commit finishes without reopening a transaction. If verification fails and the strategy retries, the new attempt recalculates pending versions under the lock. SQL Server registration leaves automatic retries disabled. [Transaction lifecycle](transactions.md)

```mermaid
sequenceDiagram
    participant API as Nexora.Api
    participant Seed as SeedApplicationData
    participant Lookup as Individual seed class
    participant Batch as SeedBatch
    participant Context as NexoraDbContext
    participant SQL as SQL Server
    API->>Seed: EnsurePopulated(context)
    Seed->>Seed: Validate definitions and registry
    Seed->>Context: Read SeedHistory through the execution strategy
    Context->>SQL: Select completed codes and versions
    opt Pending candidates
        Seed->>Context: BeginTransactionAsync with Serializable isolation
        Context->>SQL: Begin one transaction
        Seed->>Context: Request transaction-owned application lock
        Context->>SQL: Execute parameterised sp_getapplock on the active transaction
        Seed->>Context: Recheck SeedHistory once
        Context->>SQL: Select completed codes and versions
        loop Each pending operation after recheck
            Seed->>Lookup: Stage missing lookup rows
            Lookup->>Batch: Validate codes and request catalogue state
            opt First access to a required table
                Batch->>Context: Materialise no-tracking projection
                Context->>SQL: Read required lookup columns
            end
            Batch-->>Lookup: Reuse projection and reconcile tracked changes
            Lookup->>Context: Resolve parent by code and stage missing rows
            opt Operation requires an intermediate save
                Lookup->>Batch: Call SaveChangesAsync
                Batch->>Context: Save application and audit records
                Context->>SQL: Persist changes in the current transaction
                Batch->>Batch: Refresh snapshots after the context save succeeds
            end
        end
        opt Pending operations remain
            Seed->>Context: Add completion rows
            Seed->>Batch: Save without snapshot refresh
            Batch->>Context: Save application, audit and completion records
            Context->>SQL: Persist batch and completion rows
        end
        alt Success
            Seed->>SQL: Commit once and release application lock
            opt Uncertain commit with retry strategy enabled
                Seed->>Context: Verify attempted completion keys outside the transaction
                Context->>SQL: Select committed SeedHistory
            end
        else Failure
            Seed->>SQL: Roll back batch and release application lock
            Seed-->>API: Propagate failure
        end
    end
```

## Initialisation and version changes

`StartupExtensions` selects normal hosting, reference-data seeding or initial administrator provisioning. `DatabaseInitializationExtensions` coordinates database and account initialisation. Normal hosting configures middleware through `ApplicationBuilderExtensions` before starting HTTP.

In Development, `InitializeDevelopmentDatabaseAsync` validates initial account settings, applies pending migrations through EF and then calls the seed coordinator for a configured SQL Server LocalDB target. `DatabaseInitialization:Automatic` controls this behaviour and defaults to true. A later Development startup checks the migration state and `SeedHistory`; completed seed bodies remain skipped.

Role version 2 updates the six system role names in place using their existing codes. Identity normalisation produces the corresponding uppercase values, including `SUPER-ADMIN`. Role IDs and their foreign-key relationships are preserved. The rename and its SeedHistory record commit together. A conflicting Identity role name causes the seed transaction to roll back.

`PLAN` version 1 seeds `FREE`. `PLAN_ENTITLEMENT` version 1 resolves the plan by code, including a plan staged in the same transaction. It inserts a missing entitlement with five static slots, two dynamic slots and advanced analytics disabled. Existing plans and entitlements keep their values. The retired `FEATURE` version 1 is absent from the active registry, has no dependants, and remains in `SeedHistory` wherever it already completed.

Production startup performs no automatic migration or seeding. Schema migrations are applied separately through database tooling. The explicit `--seed-reference-data` command runs the coordinator against the migrated database, and exits. Early migrations contain the historical reference baseline. The current model leaves reference-data inserts to the versioned coordinator. Seed history tracks completion of the operational check independently of EF migration history. [Migrations](migrations.md)

A new lookup table adds its schema migration and a registered seed operation after any prerequisites. An addition to an existing catalogue uses a new version of its existing operation code, stages the new values and retains earlier registrations. The completion key is the operation code and version, independent of lookup row IDs.

| History on entry | Registry change | Result |
| --- | --- | --- |
| `GENDER` v1 and `ROLE_TYPE` v1 are complete | A deployment registers `PAYMENT_STATUS` v1 | Only `PAYMENT_STATUS` v1 runs for these three keys. |
| `GENDER` v1 is complete | A deployment registers `GENDER` v2 for an additional lookup value | Only the v2 operation runs for gender. The v1 completion and existing lookup records remain intact. |

## Initial accounts

### Development

The host loads the local environment provider during builder configuration and binds the `Seed:AdminUser` and `Seed:CustomerUser` sections through application configuration. The ignored API `.env` file supplies `Seed__AdminUser__` and `Seed__CustomerUser__` keys with the suffixes `UserName`, `Email`, `Password`, `Role` and `UserType`. An account with no username, email or password is skipped. Partial configuration fails validation. Before any database initialisation, both selected accounts pass configuration checks, including the configured username character rules, and the registered Identity password validators. Prevalidation uses transient users and performs no database writes. UserManager enforces the full Identity user and role validation during transactional persistence. The administrator uses `SUPER_ADMIN` and `STAFF`; the customer uses `CUSTOMER` for both fields.

### Production

Normal API startup performs no account provisioning. The operator-only `--provision-initial-admin` process runs in the Production environment and exits before starting the HTTP server. It uses the same administrator keys from the deployment environment. Schema application and `--seed-reference-data` precede this command. Access depends on permission to launch the deployment process with its protected environment and database credentials. The command provisions only the administrator.

### Startup failures

Expected optional account failures emit structured warnings with the configuration field, recognised Identity code and safe description. Development still applies migrations, completes reference-data seeding and starts HTTP. Invalid settings skip the optional account batch. An expected failure within the account transaction rolls back that batch before startup continues. Informational events report migration, reference-data and provisioning completion. The required production administrator command reports validation errors and exits with status 1.

The NLog console, application file and attached development debugger record startup diagnostics. The local HTTP, HTTPS and IIS Express profiles open Swagger automatically. The diagnostics profile leaves browser launch disabled. Unexpected database and programming failures propagate through normal host error handling.

### Persistence

Account provisioning shares the SQL Server transaction-owned reference-data lock. Identity creates each user and assigns its role in the same transaction as the profile. An existing account is accepted only when its username, email, user type, active profile and active role assignment match. Conflicts fail without changing assignments or passwords. A different existing Super Admin assignment blocks bootstrap creation.

Versioned reference data grants the nine administration permissions to the Super Admin role, with the corresponding permission catalogue and Administration menu links. The Customer role has no administration grants. Provisioning creates no direct user claims. The role claim codes are `create-menu`, `get-all-menus`, `get-menu-claims`, `add-claims-to-menu`, `all-roles`, `get-role-claims`, `get-all-claims`, `update-role-claims` and `get-all-permissions`. Account provisioning has no `SeedHistory` entries because it depends on environment-specific configuration.

```mermaid
erDiagram
    UserTypes ||..o{ AspNetUsers : classifies
    AspNetUsers ||..o| Staff : has
    AspNetUsers ||..o| Customers : has
    AspNetUsers ||..o{ AspNetUserRoles : receives
    AspNetRoles ||..o{ AspNetUserRoles : assigns
    AspNetRoles ||..o{ AspNetRoleClaims : grants
    Menus ||..o{ MenuClaims : requires
    RoleTypes ||..o{ MenuClaims : scopes
```

```mermaid
flowchart TD
    Start["Development LocalDB initialisation or production operator command"] --> Bind["Bind and validate selected account settings"]
    Bind --> Valid{"Configuration and Identity checks pass?"}
    Valid -->|Invalid optional accounts| Warn["Log warnings and skip account provisioning"]
    Warn --> Initialise["Apply migrations and complete reference-data seeding"]
    Initialise --> Listen["Start HTTP"]
    Valid -->|Invalid required administrator| Exit["Log field errors and exit"]
    Valid -->|Yes| Ref["Apply migrations and complete pending reference data in Development"]
    Ref --> Tx["Begin account transaction and acquire application lock"]
    Tx --> Match{"Existing account matches exactly?"}
    Match -->|Yes| Skip["Leave account and password intact"]
    Match -->|No existing account| Create["Create user, profile and role assignment"]
    Match -->|Conflict| Rollback["Abort and roll back"]
    Create -->|Failure| Rollback
    Create -->|Success| Commit["Commit account changes"]
    Skip --> Commit
    Rollback -->|Expected optional account failure| Listen
    Rollback -->|Expected required administrator failure| Exit
```

```mermaid
sequenceDiagram
    participant App as Nexora.Api
    participant Service as AccountProvisioning
    participant Identity as UserManager
    participant Database as NexoraDbContext and SQL Server
    App->>Service: Bind and validate both selected account settings
    Service->>Identity: Check username options and run password validators
    alt Validation fails
        Service-->>App: Return structured field errors
        alt Optional Development accounts
            App->>App: Log warnings and skip account provisioning
            App->>Database: Apply migrations and complete pending reference data
            App->>App: Start HTTP
        else Required administrator command
            App->>App: Log errors and exit
        end
    else Validation succeeds
        opt Development initialisation
            App->>Database: Apply migrations and complete pending reference data
        end
        Service->>Database: Begin transaction and acquire application lock
        loop Each configured account
            Service->>Database: Resolve codes and check existing account
            opt New account with no conflict
                Service->>Identity: Create user with profile
                Identity->>Database: Save user and profile
                Service->>Identity: Assign configured role
                Identity->>Database: Save role assignment
            end
        end
        alt Success
            Service->>Database: Commit transaction
            App->>App: Start HTTP for normal application startup
        else Failure or conflict
            Service->>Database: Roll back transaction
        end
    end
```
