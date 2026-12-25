# Identity

## Overview

SubscriptionManagement owns accounts, role assignments, claims, profiles, addresses and refresh-token history. Built-in login and token types use ASP.NET Core Identity table names and key definitions.

## Tables

| Entity and configured table | Purpose and important columns | Keys, indexes and constraints |
| --- | --- | --- |
| `ApplicationUser`, `AspNetUsers` | Account with required `FirstName` and `LastName` (`nvarchar(100)`), username, email and their normalised forms (`nvarchar(256)`), an optional `RecoveryEmail` (`nvarchar(256)`), and inherited credential and lockout fields. | PK `Id` (`varchar(36)`, generated in C#). Required `UserTypeId` and optional `GenderId` FKs (`bigint`), restrict delete. Unique `UserNameIndex` on normalised username, nonunique `EmailIndex` on normalised email. Concurrency stamp is a concurrency token. |
| `ApplicationRole`, `AspNetRoles` | Role with required stable `Code` (`varchar(64)`), Identity `Name` and `NormalizedName` (`nvarchar(256)`), and required `Description` (`nvarchar(500)`). | PK `Id` (`varchar(36)`, generated in C#). Required `RoleTypeId` FK (`bigint`), restrict delete. Code is globally unique and case-insensitive. Identity retains `RoleNameIndex` and the concurrency token. |
| `ApplicationUserRole`, `AspNetUserRoles` | Holds Platform and Organisation role assignments. | GUID string PK `Id`. User and role FKs are required. Optional `(OrganisationMembershipId, UserId)` FK restricts deletion and binds the assignment to its owner. Filtered indexes enforce one Platform assignment per user and one assignment per membership. |
| `ApplicationUserClaim`, `AspNetUserClaims` | Direct claim with required claim type and value (`nvarchar(256)`). | Integer PK and required user FK. An optional composite membership FK binds an Organisation claim to that specific membership and user. A null membership identifies Platform scope. |
| `ApplicationRoleClaim`, `AspNetRoleClaims` | Permission claim owned by a platform or organisation role. | Required role FK and optional menu FK. See [role claim columns and constraints](#role-claim-columns-and-constraints). |
| `UserType`, `UserTypes` | Account classification. Required `Code` (`varchar(64)`) and `Name` (`nvarchar(50)`). | PK `Id` (`bigint`). Separate unique indexes on `Code` and `Name`. |
| `RoleType`, `RoleTypes` | Role and permission scope. Required `Code` (`varchar(64)`) and `Name` (`nvarchar(50)`). | PK `Id` (`bigint`). Separate unique indexes on `Code` and `Name`. |
| `Gender`, `Genders` | Optional account classification with required `Code` (`varchar(64)`) and `Name` (`nvarchar(50)`), optional `Description` (`nvarchar(500)`) and shared tracking columns. | Database-generated PK `Id` (`bigint`). Code is unique and case-insensitive. |
| `IdentityUserLogin<string>`, `AspNetUserLogins` | External login with `LoginProvider` and `ProviderKey` (`nvarchar(128)` each) and optional provider display name. | Composite PK `(LoginProvider, ProviderKey)`. Required FK `UserId` (`varchar(36)`), cascade delete. |
| `IdentityUserToken<string>`, `AspNetUserTokens` | Identity-managed provider token. `LoginProvider` and `Name` are `nvarchar(128)`, with optional `Value`. | Composite PK `(UserId, LoginProvider, Name)`. `UserId` (`varchar(36)`) is a required FK, cascade delete. |
| `Customer`, `Customers` | Customer profile with optional `DisplayName` (`nvarchar(120)`). | PK `Id` (`varchar(36)`). Required, unique FK `UserId` (`varchar(36)`), cascade delete. |
| `Staff`, `Staff` | Staff profile with optional `JobTitle` (`nvarchar(120)`). | PK `Id` (`varchar(36)`). Required, unique FK `UserId` (`varchar(36)`), cascade delete. |
| `Address`, `Addresses` | Optional user address. Nullable `Street` (`varchar(150)`), `HouseNumber` (`varchar(20)`), `AddressLine2` (`nvarchar(150)`), `City`, `State` and `Country` (`nvarchar(100)` each), and `PostalCode` (`varchar(20)`). | PK `Id` (`varchar(36)`, generated in C#). Required and unique FK `UserId` (`varchar(36)`), cascade delete. |
| `RefreshToken`, `RefreshTokens` | Rotation history. `TokenHash` is a 32-byte digest. `CreatedAt`, `ExpiresAt` and optional `RevokedAt` are `datetimeoffset`. Optional `RevokedByUserId` stores an actor ID without an FK, and `RevocationReason` is `nvarchar(200)`. | PK `Id` and required `UserId` FK (`varchar(36)`), cascade delete. Unique hash and expiry index. Alternate key `(UserId, TokenFamilyId, Id)` targets the optional same-user, same-family replacement FK. A filtered unique index on the replacement tuple prevents two predecessors from pointing to the same replacement. Replacement deletes are restricted. Checks require expiry after creation, revocation on or after creation, and revocation when linking a different replacement. |

Staff account creation writes AspNetUsers, Staff and AspNetUserRoles in one transaction. Staff.UserId links the profile to its Identity user. The optional address relationship allows account creation without an Address row. See [Staff account creation](../shared/architecture.md#staff-account-creation).

The system role names are `support`, `customer` and `super-admin` for Platform, and `owner`, `admin` and `member` for Organisation. Role codes remain stable identifiers, for example `SUPER_ADMIN` identifies `super-admin`. The Identity normalised name is `SUPER-ADMIN`.

EF Core conventions can add supporting indexes for foreign keys. Users, roles, role assignments, claims, account and role types, profiles and addresses use the [shared tracking columns](README.md). Identity logins, provider tokens and refresh tokens use their own fields. All string IDs on refresh tokens, including `TokenFamilyId` and `ReplacedByTokenId`, use `varchar(36)`.

## Business rules

Seed definitions classify `SUPER_ADMIN`, `SUPPORT` and `CUSTOMER` as platform roles and `OWNER`, `ADMIN` and `MEMBER` as organisation roles. Codes are global because a single role catalogue serves both scopes. Platform role assignments go through `ApplicationUserRole`. Organisation assignments go through memberships. The assignment design validates role scope. Permission claims store permission codes in `ClaimValue` without a foreign key to the permission catalogue. Permission evaluation checks activity, scope and catalogue membership.

User type describes the account category independently of role assignments. The profile foreign keys allow one of each profile per user. Profile creation validates the user type and maintains mutually exclusive profile categories. The account owns the optional gender reference for either profile type. The foundation seeder supplies `MALE` and `FEMALE`; accounts can omit the reference.

Refresh tokens store only digests. Token rotation consumes an eligible token and links its replacement atomically. A reused rotated token can identify the family to revoke through `TokenFamilyId`. Family revocation and cleanup are service responsibilities.

## Role and claim management

A role claim grants a permission to a role. A direct user claim grants a permission to an individual account. A user-specific blacklist entry records an exclusion for an individual account, in Platform scope or for an Organisation. Menu metadata can group the claim for display. Endpoint enforcement applies the relevant exclusion independently of `MenuId`.

`MenuClaims` associates claim values and role types with menus. `ApplicationRoleClaim.MenuId` associates a stored role grant with a menu. A null value leaves the grant unscoped. Role claims can represent supported API endpoint permissions by storing their stable codes in `ClaimValue`. Endpoint code matching and menu grouping are application responsibilities.

`RoleClaimService` manages roles, assignments and scoped claim grants. It also reads inherited and direct claims with blacklist indicators. Protected endpoints evaluate effective Platform or Organisation permissions with the existing JWT policy. [Role and claim administration](../shared/application-responses.md#role-and-claim-administration-api)

### Seeded roles

| Name | RoleTypeId | Code |
| --- | ---: | --- |
| support | 1 | SUPPORT |
| customer | 1 | CUSTOMER |
| super-admin | 1 | SUPER_ADMIN |
| owner | 2 | OWNER |
| admin | 2 | ADMIN |
| member | 2 | MEMBER |

These IDs describe a fresh foundation database. Seeds resolve role types by code and persist their generated IDs. User type determines account profile. Role type determines the grant scope. Platform assignments use `ApplicationUserRole`, while Organisation assignments use an active membership in the target Organisation. Administration permission grants are reserved for Super Admin and cannot be granted as direct user claims.

### Role claim columns and constraints

| Column | SQL Server type | Nullable | Purpose |
| --- | --- | --- | --- |
| `Id` | `int` | No | Identity-inherited, database-generated primary key |
| `RoleId` | `varchar(36)` | No | Identity-inherited FK to `AspNetRoles.Id` |
| `ClaimType` | `nvarchar(256)` | No | Identity-inherited claim category |
| `ClaimValue` | `nvarchar(2048)` | No | Identity-inherited claim value, such as a permission code |
| `MenuId` | `varchar(36)` | Yes | FK to `Menus.Id` |
| `Active` | `bit` | No | Indicates whether the claim is active |
| `CreatedBy` | `varchar(36)` | Yes | Creator identifier |
| `UpdatedBy` | `varchar(36)` | Yes | Last modifier identifier |
| `CreatedAt` | `datetime2` | No | Creation time in UTC |
| `UpdatedAt` | `datetime2` | No | Last modification time in UTC |

Deleting the owning role cascades to its claims. The optional menu FK restricts deletion while claims reference the menu. `IX_AspNetRoleClaims_RoleId_MenuId` and `IX_AspNetRoleClaims_MenuId` are nonunique. The primary key is the only uniqueness constraint on this table. The schema does not enforce uniqueness of role, menu and claim values or link `ClaimValue` to a catalogue row.

`ITracker` defines the five tracking properties. The context save pipeline applies UTC timestamps and available actor metadata. `Active` is set by the writer. `IAuditable` marks role claims for the existing audit save coordinator.

## Entity relationship diagram

```mermaid
erDiagram
    AspNetUsers {
        varchar(36) Id PK
        bigint UserTypeId FK
        bigint GenderId FK
        nvarchar(256) RecoveryEmail "optional"
    }
    AspNetRoles {
        varchar(36) Id PK
        bigint RoleTypeId FK
        varchar(64) Code UK
        bit IsSystemDefined
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    AspNetUserRoles {
        varchar(36) Id PK
        varchar(36) UserId FK
        varchar(36) RoleId FK
        varchar(36) OrganisationMembershipId FK
        bit Active
    }
    AspNetUserTokens {
        varchar(36) UserId PK, FK
        nvarchar(128) LoginProvider PK
        nvarchar(128) Name PK
    }
    AspNetUserLogins {
        nvarchar(128) LoginProvider PK
        nvarchar(128) ProviderKey PK
        varchar(36) UserId FK
    }
    RefreshTokens {
        varchar(36) Id PK
        varchar(36) UserId FK
        varchar(36) TokenFamilyId FK
        varchar(36) ReplacedByTokenId FK
    }
    UserTypes {
        bigint Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    RoleTypes {
        bigint Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    Genders {
        bigint Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    AspNetUserClaims {
        int Id PK
        varchar(36) UserId FK
        varchar(36) MenuId FK
    }
    AspNetRoleClaims {
        int Id PK
        varchar(36) RoleId FK
        varchar(36) MenuId FK "nullable"
    }
    UserClaimBlacklist {
        varchar(36) Id PK
        varchar(36) UserId FK
        varchar(128) Claim
        varchar(36) MenuId FK
        bit Active
        varchar(36) OrganisationId FK "Optional"
    }
    Menus {
        varchar(36) Id PK
    }
    MenuClaims {
        varchar(36) MenuId FK
        bigint RoleTypeId FK
        varchar(128) ClaimValue
    }
    Permissions {
        varchar(36) Id PK
        bigint RoleTypeId FK
        varchar(128) Code UK
    }
    Customers {
        varchar(36) Id PK
        varchar(36) UserId FK, UK
    }
    Staff {
        varchar(36) Id PK
        varchar(36) UserId FK, UK
    }
    Addresses {
        varchar(36) Id PK
        varchar(36) UserId FK, UK
    }
    UserTypes ||..o{ AspNetUsers : classifies
    Genders o|..o{ AspNetUsers : classifies
    RoleTypes ||..o{ AspNetRoles : classifies
    RoleTypes ||..o{ Permissions : scopes
    AspNetUsers ||--o{ AspNetUserRoles : has
    AspNetRoles ||--o{ AspNetUserRoles : assigned
    AspNetUsers ||..o{ AspNetUserClaims : has
    Menus o|..o{ AspNetUserClaims : scopes
    AspNetUsers ||..o{ UserClaimBlacklist : owns
    Menus o|..o{ UserClaimBlacklist : scopes
    Organisations o|..o{ UserClaimBlacklist : scopes
    Menus ||..o{ MenuClaims : contains
    RoleTypes ||..o{ MenuClaims : classifies
    AspNetRoles ||..o{ AspNetRoleClaims : owns
    Menus o|..o{ AspNetRoleClaims : scopes
    AspNetUsers ||..o{ AspNetUserLogins : has
    AspNetUsers ||--o{ AspNetUserTokens : has
    AspNetUsers ||..o| Customers : has
    AspNetUsers ||..o| Staff : has
    AspNetUsers ||..o| Addresses : has
    AspNetUsers ||..o{ RefreshTokens : owns
    RefreshTokens o|..o| RefreshTokens : replaces
```

## Flowchart

```mermaid
flowchart TD
    Start["Track role claim change"] --> Metadata["Apply ITracker metadata"]
    Metadata --> Save["Persist role claim"]
    Save --> Audit["Persist audit record"]
    Audit --> Commit["Complete transaction"]
```

## Sequence diagram

```mermaid
sequenceDiagram
    participant Caller
    participant Context as NexoraDbContext
    participant Audit as AuditSaveCoordinator
    participant SQL as SQL Server
    Caller->>Context: Save tracked ApplicationRoleClaim
    Context->>Context: Apply tracking metadata
    Context->>Audit: Coordinate audited persistence
    Audit->>SQL: Persist role claim and obtain key
    Audit->>SQL: Persist audit record
    Audit-->>Context: Return save result
    Context-->>Caller: Return affected entries
```

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and Fluent API mappings | Implemented |
| Role, assignment and permission-claim service | Implemented |
| Token execution flow | Design specified |
| Staff and Customer account/profile persistence and scoped endpoint authorisation | Implemented |
| Sign-in and token rotation | Future work |

Schema deployment status is recorded in the [database index](README.md#implementation-status).
