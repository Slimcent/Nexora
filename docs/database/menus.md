# Menus

## Overview

Menus form a shared navigation hierarchy. Menu claims associate a claim value and role type with an item. Both models define [tracking properties](README.md#shared-tracking-properties).

## Menu management API

The `/api/menus` controller delegates menu and claim operations to `IMenuService`. Action templates match their OpenAPI operation IDs. Menu names, search terms and submitted claim values are trimmed before request validation. Duplicate submitted claim values are rejected case-insensitively.

| Operation | Endpoint names |
| --- | --- |
| Menu writes | `add-menu`, `update-menu`, `activation-toggle-menu`, `delete-menu` |
| Menu reads | `get-menu`, `get-menu-items`, `get-all-menus`, `get-menus-with-claims` |
| Claim writes | `add-menu-claim`, `delete-menu-claim`, `activation-toggle-menu-claim` |
| Claim reads | `get-menu-claims`, `get-paged-menu-claims` |

Menu pages are ordered by name and ID. Claim pages are ordered by claim value and ID. Role-type filters restrict both the count and nested claims returned by `get-menus-with-claims`.

The endpoints currently accept requests without authorisation. Public deployment remains pending authorisation.

## Tables

| Entity and table | Purpose and columns | Keys, indexes and constraints |
| --- | --- | --- |
| `Menu`, `Menus` | Navigation item or section. Required `Name` (`nvarchar(200)`), optional `Url` (`nvarchar(2048)`) and `Icon` (`nvarchar(100)`), and required `OrderId` (`int`). | PK `Id` (`varchar(36)`, generated in C#). Optional self-FK `ParentMenuId` (`varchar(36)`) restricts deletion. Index on `(ParentMenuId, OrderId)`. `CK_Menus_ParentMenuId` prevents direct self-parenting. |
| `MenuClaim`, `MenuClaims` | Classifies a claim value under one menu and role type. Required `ClaimValue` (`varchar(128)`). | PK `Id` (`varchar(36)`, initialised in C#). Required FKs `MenuId` (`varchar(36)`) and `RoleTypeId` (`bigint`) restrict deletion. Unique index on `(MenuId, RoleTypeId, ClaimValue)`. `Active` has a SQL default of true. |

## Business rules

A root has no parent. Each parent can contain multiple children. A menu can contain the same claim value under different role types. Grants are stored separately from menu associations.

`GetRoleClaims` matches active menu associations against the role's assigned claims by role type and claim value. A Platform grant with a menu ID is scoped to that menu. Organisation grants come from the selected organisation and role.

The `MenuClaim` mapping configures tracking directly. It does not configure the shared UTC read conversion.

## Entity relationship diagram

```mermaid
erDiagram
    RoleTypes {
        bigint Id PK
    }
    Menus {
        varchar(36) Id PK
        varchar(36) ParentMenuId FK
    }
    MenuClaims {
        varchar(36) Id PK
        varchar(36) MenuId FK
        bigint RoleTypeId FK
        varchar(128) ClaimValue
    }
    Menus o|..o{ Menus : contains
    Menus ||..o{ MenuClaims : has
    RoleTypes ||..o{ MenuClaims : classifies
```

## Flowchart

```mermaid
flowchart TD
    A[Resolve active role and role type] --> B{Organisation role?}
    B -->|Yes| C[Validate organisation and resolve its role grants]
    B -->|No| D[Resolve Platform Identity role claims]
    C --> E[Match active menu associations by role type and claim value]
    D --> E
    E --> F[Return assigned claims grouped by menu]
```

## Sequence diagram

```mermaid
sequenceDiagram
    participant Caller
    participant Service as RoleClaimService
    participant DB as SQL Server
    Caller->>Service: GetRoleClaims with role ID and optional organisation ID
    Service->>DB: Read role and role type
    opt Organisation role
        Service->>DB: Check that the selected organisation is active
    end
    Service->>DB: Project active menu associations matching assigned claims
    DB-->>Service: Matching menu and claim values
    Service-->>Caller: Menu-grouped role claims
```

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and Fluent API mappings | Implemented |
| Menu-grouped role claim retrieval | Implemented |
| Scoped menu retrieval and hierarchy validation | Not implemented |

The `DecoupleMenuClaimAssociations` migration copies each linked permission code and role type into the existing menu-claim row. It validates the backfill before replacing the old foreign keys and indexes. Recovery of the old schema and data requires a pre-migration backup.

Schema deployment status is recorded in the [database index](README.md#implementation-status).
