# Organisations and permissions

## Overview

SubscriptionManagement models tenants, membership roles and direct grants. All four models use [shared tracking properties](README.md#shared-tracking-properties).

## Tables

| Entity and table | Purpose and columns | Keys, indexes and constraints |
| --- | --- | --- |
| `Organisation`, `Organisations` | Tenant and business account. Required `Name` (`nvarchar(200)`) and optional `Description` (`nvarchar(1000)`). | PK `Id` (`varchar(36)`, generated in C#). |
| `OrganisationMembership`, `OrganisationMemberships` | Links a user and one role to a tenant. | PK `Id` (`varchar(36)`, generated in C#). Required `OrganisationId`, `UserId` and `RoleId` FKs (`varchar(36)`), all restrict delete. Unique index on `(OrganisationId, UserId)` filtered on `[Active] = 1`. |
| `Permission`, `Permissions` | Shared operation catalogue. Required `Code` (`varchar(128)`), required `Name` (`nvarchar(200)`) and optional `Description` (`nvarchar(1000)`). | PK `Id` (`varchar(36)`, generated in C#). Unique index on `Code`. Required `RoleTypeId` FK (`bigint`), restrict delete. |
| `OrganisationUserPermission`, `OrganisationUserPermissions` | Additional direct permission for one membership. | Composite PK `(OrganisationMembershipId, PermissionId)` (`varchar(36)` each). Both are required FKs. Membership deletion cascades to its grants. Permission deletion is restricted. |

## Business rules

A user can belong to several tenants. The filtered index permits inactive history and limits each user to one active membership per tenant. A direct grant is bound to the tenant and user through that specific membership. The composite key stores one row per membership and permission, supporting deactivation and reactivation.

Organisation roles carry permissions through `ApplicationRoleClaim`. The authorisation design resolves the active membership for the requested tenant, validates role and permission scopes, and combines active role claims with active direct grants. Platform claims use the separate Identity assignment path.

Foreign keys ensure referenced rows exist. Membership writes reject platform roles and platform permissions. Transactions protect the final active owner invariant under concurrent membership changes.

## Entity relationship diagram

```mermaid
erDiagram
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
        varchar(128) Code UK
    }
    OrganisationUserPermissions {
        varchar(36) OrganisationMembershipId PK,FK
        varchar(36) PermissionId PK,FK
    }
    Organisations ||..o{ OrganisationMemberships : contains
    AspNetUsers ||..o{ OrganisationMemberships : joins
    AspNetRoles ||..o{ OrganisationMemberships : assigned_through
    RoleTypes ||..o{ Permissions : classifies
    OrganisationMemberships ||--o{ OrganisationUserPermissions : receives
    Permissions ||--o{ OrganisationUserPermissions : granted_through
```

## Flowchart

Workflow for additional organisation permission.

```mermaid
flowchart TD
    A[Request a membership grant] --> B{Authorised in tenant?}
    B -->|No| C[Reject grant]
    B -->|Yes| D{Active membership and organisation permission?}
    D -->|No| C
    D -->|Yes| E[Create or reactivate membership grant]
```

## Sequence diagram

Interaction for additional organisation permission

```mermaid
sequenceDiagram
    actor Admin
    participant Service as Organisation service
    participant DB as SQL Server
    Admin->>Service: Request grant for tenant membership
    Service->>DB: Load membership, role and permission catalogue entry
    DB-->>Service: Membership, role and permission scope
    alt Authorised and scopes match
        Service->>DB: Insert or reactivate grant on membership
        DB-->>Service: Grant saved
        Service-->>Admin: Confirm grant
    else Validation fails
        Service-->>Admin: Reject grant
    end
```

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and Fluent API mappings | Implemented |
| Execution flow | Design specified |
| Membership writes and tenant authorisation | Not implemented |

Schema deployment status is recorded in the [database index](README.md#implementation-status).
