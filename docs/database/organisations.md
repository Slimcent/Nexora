# Organisations and permissions

## Overview

SubscriptionManagement models tenants, membership roles, organisation role grants and direct member grants. These models use [shared tracking properties](README.md#shared-tracking-properties).

## Tables

| Entity and table | Purpose and columns | Keys, indexes and constraints |
| --- | --- | --- |
| `Organisation`, `Organisations` | Tenant and business account. Required `Name` (`nvarchar(200)`) and optional `Description` (`nvarchar(1000)`). | PK `Id` (`varchar(36)`, generated in C#). |
| `OrganisationInvitation`, `OrganisationInvitations` | Required `OrganisationId` and optional selected `RoleId` (`varchar(36)`), required `Email` (`nvarchar(256)`), required `TokenHash` (`binary(32)`), required `ExpiresAt` and optional `AcceptedAt` (`datetimeoffset`), and shared tracking columns. | PK `Id` (`varchar(36)`). Both FKs restrict deletion. Token hash is unique. Organisation and email form a composite index. Expiry is indexed. |
| `OrganisationMembership`, `OrganisationMemberships` | Links a user and one role to a tenant. | PK `Id` (`varchar(36)`, generated in C#). Required `OrganisationId`, `UserId` and `RoleId` FKs (`varchar(36)`), all restrict delete. Unique index on `(OrganisationId, UserId)` filtered on `[Active] = 1`. |
| `Permission`, `Permissions` | Shared operation catalogue. Required `ClaimValue` (`varchar(128)`), required `Name` (`nvarchar(200)`) and optional `Description` (`nvarchar(1000)`). | PK `Id` (`varchar(36)`, generated in C#). Unique index on `ClaimValue`. Required `RoleTypeId` FK (`bigint`), restrict delete. |
| `OrganisationRolePermission`, `OrganisationRolePermissions` | Permission granted to a role in one organisation. Includes shared tracking columns. | PK `Id` (`varchar(36)`, generated in C#). Unique index on `(OrganisationId, RoleId, PermissionId)` (`varchar(36)` each). All three foreign keys restrict deletion. Separate indexes cover `RoleId` and `PermissionId`. |
| `OrganisationUserPermission`, `OrganisationUserPermissions` | Additional direct permission for one membership. | PK `Id` (`varchar(36)`, generated in C#). Unique index on `(OrganisationMembershipId, PermissionId)` (`varchar(36)` each). Both are required FKs. Membership deletion cascades to its grants. Permission deletion is restricted. |

## Business rules

A user can belong to several tenants. The filtered index permits inactive history and limits each user to one active membership per tenant. A direct grant is bound to the tenant and user through that specific membership. The unique membership and permission pair supports one direct grant per pair, including deactivation and reactivation.

Organisation role claim retrieval matches active grants for the selected organisation and role against active menu associations. Direct member grants are stored separately. Platform grants use the Identity claim tables.

Foreign keys ensure referenced rows exist. Role assignment routes Organisation roles to the membership and Platform roles to Identity. Serializable transactions protect the final active Owner when replacing roles.

## Entity relationship diagram

```mermaid
erDiagram
    OrganisationInvitations {
        varchar Id PK
        varchar OrganisationId FK
        varchar RoleId FK "Optional"
        nvarchar Email
        binary TokenHash UK
        datetimeoffset ExpiresAt
        datetimeoffset AcceptedAt "Optional"
    }
    Organisations ||--o{ OrganisationInvitations : issues
    AspNetRoles o|--o{ OrganisationInvitations : selects
    Organisations {
        varchar(36) Id PK
    }
    AspNetUsers {
        varchar(36) Id PK
    }
    AspNetRoles {
        varchar(36) Id PK
    }
    RoleTypes {
        bigint Id PK
    }
    OrganisationMemberships {
        varchar(36) Id PK
        varchar(36) OrganisationId FK
        varchar(36) UserId FK
        varchar(36) RoleId FK
    }
    Permissions {
        varchar(36) Id PK
        bigint RoleTypeId FK
        varchar(128) ClaimValue UK
    }
    OrganisationUserPermissions {
        varchar(36) Id PK
        varchar(36) OrganisationMembershipId FK
        varchar(36) PermissionId FK
    }
    OrganisationRolePermissions {
        varchar(36) Id PK
        varchar(36) OrganisationId FK
        varchar(36) RoleId FK
        varchar(36) PermissionId FK
        bit Active
    }
    Organisations ||--o{ OrganisationRolePermissions : scopes
    AspNetRoles ||--o{ OrganisationRolePermissions : receives
    Permissions ||--o{ OrganisationRolePermissions : grants
    Organisations ||..o{ OrganisationMemberships : contains
    AspNetUsers ||..o{ OrganisationMemberships : joins
    AspNetRoles ||..o{ OrganisationMemberships : assigned_through
    RoleTypes ||..o{ Permissions : classifies
    OrganisationMemberships ||--o{ OrganisationUserPermissions : receives
    Permissions ||--o{ OrganisationUserPermissions : granted_through
```

## Flowchart

```mermaid
flowchart TD
    A[Retrieve claims for a role and organisation] --> B{Active role and selected organisation?}
    B -->|Yes| C[Read grants for the selected role and organisation]
    C --> D[Group matching active permissions by menu]
    B -->|No| E[Return not-found result]
```

## Sequence diagram

```mermaid
sequenceDiagram
    participant Caller
    participant RoleClaimService
    participant DB as SQL Server
    Caller->>RoleClaimService: GetRoleClaims with role and organisation IDs
    RoleClaimService->>DB: Load active role and validate organisation
    RoleClaimService->>DB: Read menu associations matching scoped role grants
    DB-->>RoleClaimService: Matching claims
    RoleClaimService-->>Caller: Menu-grouped claims
```

## Implementation status

| Component | Status |
| --- | --- |
| Organisation role grant reads | Implemented |
| Scoped role claim retrieval | Implemented |
| Role grant and direct member grant management | Implemented |
| Caller authentication and tenant authorisation | Not implemented |

Migration `20261211012350_AddOrganisationRolePermissions` creates the organisation role grant table. `RenamePermissionClaimValueAndKeyOrganisationRolePermissions` renames the permission identifier column in place, assigns a GUID to each existing role grant and retains uniqueness across the original organisation, role and permission combination. `ScopeUserClaimBlacklistAndKeyDirectPermissions` backfills GUID keys for direct membership grants, retains the unique membership and permission pair, and extends exclusions with an optional organisation FK. [Migration history](../shared/data/migrations.md)

Schema deployment status is recorded in the [database index](README.md#implementation-status).
