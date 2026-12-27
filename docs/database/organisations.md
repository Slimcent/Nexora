# Organisations and permissions

## Overview

SubscriptionManagement models tenants, membership roles, organisation role grants and direct member grants. These models use [shared tracking properties](README.md#shared-tracking-properties).

## Tables

| Entity and table | Purpose and columns | Keys, indexes and constraints |
| --- | --- | --- |
| `Organisation`, `Organisations` | Tenant and business account. Required `Name` (`nvarchar(200)`) and optional `Description` (`nvarchar(1000)`). | PK `Id` (`varchar(36)`, generated in C#). |
| `OrganisationInvitation`, `OrganisationInvitations` | Required `OrganisationId` and `RoleId` (`varchar(36)`), required `InvitationStatusId` (`bigint`), required `Email` (`nvarchar(256)`), required `TokenHash` (`binary(32)`), required `ExpiresAt` and optional `AcceptedAt` (`datetimeoffset`), and shared tracking columns. | PK `Id` (`varchar(36)`). The Organisation, role and status FKs restrict deletion. Token hash is unique. Organisation and email form a composite index. Role, status and expiry are indexed. |
| `InvitationStatus`, `InvitationStatuses` | Required `Code` (`varchar(64)`, case-insensitive), `Name` (`nvarchar(50)`), `IsSystemDefined` and shared tracking columns. | Generated PK `Id` (`bigint`). Code and name each have a unique index. |
| `OrganisationMembership`, `OrganisationMemberships` | Connects a user to an Organisation. Its role is assigned through `AspNetUserRoles`. | GUID string PK `Id` and alternate key `(Id, UserId)`. Required Organisation and user FKs restrict deletion. Filtered indexes permit one active membership per user per Organisation and one current membership per user. |

Migration `20261227004131_AddOrganisationInvitationStatuses` adds the status table and makes the selected role required. See the [invitation migration, backfill and rollback instructions](../subscriptionManagement/development/004-organisation-invitations.md#database-migration).

## Business rules

A user can belong to several tenants. The filtered index permits inactive history and limits each user to one active membership per tenant. A direct grant is bound to the tenant and user through that specific membership. A composite foreign key on the Identity direct claim ties the membership to the same user.

Role grants come from `AspNetRoleClaims` for the assigned role. Direct Organisation grants come from `AspNetUserClaims` for the selected membership. Menu associations filter the displayed claims, and applicable blacklist records deny the claim.

Foreign keys ensure referenced rows exist. All role assignments use `AspNetUserRoles`. Organisation assignments reference a membership, and Platform assignments have a null membership. Serializable transactions protect the final active Owner when replacing roles.

Registration validates the active Organisation Owner role, Customer user type, FREE plan and its entitlement, and Active subscription status before account creation. The existing Identity callback stages the Customer record, Organisation, active current membership with an Owner role assignment, current FREE subscription with no end date and one active QR usage record with both counters at zero. Persistence or commit failure rolls the entire graph back. The email job is queued after commit. Assignments and protected claim operations validate the requested Organisation against the caller's selected Organisation. Membership replacement preserves the final active Owner. The Organisation navigation also exposes subscriptions, invitations, blacklist entries, QR codes and usage, and idempotency records.

## Entity relationship diagram

```mermaid
erDiagram
    OrganisationInvitations {
        varchar Id PK
        varchar OrganisationId FK
        varchar RoleId FK
        bigint InvitationStatusId FK
        nvarchar Email
        binary TokenHash UK
        datetimeoffset ExpiresAt
        datetimeoffset AcceptedAt "Optional"
    }
    Organisations ||--o{ OrganisationInvitations : issues
    AspNetRoles ||--o{ OrganisationInvitations : selects
    InvitationStatuses ||--o{ OrganisationInvitations : classifies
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
        bit IsCurrent
    }
    AspNetUserRoles {
        varchar(36) Id PK
        varchar(36) OrganisationMembershipId FK
        varchar(36) UserId FK
        varchar(36) RoleId FK
    }
    AspNetUserClaims {
        int Id PK
        varchar(36) UserId FK
        varchar(36) OrganisationMembershipId FK
        nvarchar(256) ClaimValue
    }
    Organisations ||..o{ OrganisationMemberships : contains
    AspNetUsers ||..o{ OrganisationMemberships : joins
    OrganisationMemberships o|--o| AspNetUserRoles : scopes
    AspNetRoles ||--o{ AspNetUserRoles : assigns
    OrganisationMemberships o|--o{ AspNetUserClaims : scopes
```

## Flowchart

```mermaid
flowchart TD
    A[Validate registration request] --> B[Resolve active Customer type, Owner role, FREE entitlement and Active status]
    B --> C[Begin shared serializable account transaction]
    C --> D[Stage Organisation, Owner membership, subscription and counters in callback]
    D --> E{Identity creation succeeded?}
    E -->|No| F[Roll back]
    E -->|Yes| G[Commit the complete registration]
    G --> H[Queue account email]
```

## Sequence diagram

```mermaid
sequenceDiagram
    actor Caller
    participant OrganisationService
    participant UserService
    participant Identity
    participant Queue as Hangfire queue
    Caller->>OrganisationService: Request Organisation registration
    OrganisationService->>UserService: Create account with Organisation callback
    UserService->>UserService: Begin transaction and validate duplicate email, role, type and gender
    UserService->>OrganisationService: Stage Organisation, Owner membership, FREE subscription and counters
    UserService->>Identity: Create account and persist staged data
    alt Identity save and transaction commit succeed
        UserService->>UserService: Commit transaction
        UserService->>Queue: Queue email for saved account
        OrganisationService-->>Caller: Return Organisation ID
    else Identity save or transaction commit fails
        UserService->>UserService: Roll back transaction
        OrganisationService-->>Caller: Return failure
    end
```

## Implementation status

| Component | Status |
| --- | --- |
| Organisation role grant reads | Implemented |
| Scoped role claim retrieval | Implemented |
| Role grant and direct member grant management | Implemented |
| Caller authentication and tenant authorisation | Implemented on protected endpoints |
| Account, Organisation, Owner membership, FREE subscription and QR usage creation | Implemented |
| Invitation acceptance | Planned |

Migration `20261211012350_AddOrganisationRoleClaims` creates the organisation role grant table. `RenamePermissionClaimValueAndKeyOrganisationRoleClaims` renames the permission identifier column in place, assigns a GUID to each existing role grant and retains uniqueness across the original organisation, role and permission combination. `ScopeUserClaimBlacklistAndKeyDirectPermissions` backfills GUID keys for direct membership grants, retains the unique membership and permission pair, and extends exclusions with an optional organisation FK. [Migration history](../shared/data/migrations.md)

Schema deployment status is recorded in the [database index](README.md#implementation-status).
