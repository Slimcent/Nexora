# Menus

## Overview

Menus stores platform and organisation navigation trees and the permissions that control visibility. Both models define [tracking properties](README.md#shared-tracking-properties).

## Tables

| Entity and table | Purpose and columns | Keys, indexes and constraints |
| --- | --- | --- |
| `Menu`, `Menus` | Navigation item or section. Required `Name` (`nvarchar(200)`), optional `Url` (`nvarchar(2048)`) and `Icon` (`nvarchar(100)`), and required `OrderId` (`int`). | PK `Id` (`varchar(36)`, generated in C#). Required `RoleTypeId` FK (`bigint`) and optional self-FK `ParentMenuId` (`varchar(36)`), both restrict delete. Index on `(RoleTypeId, ParentMenuId, OrderId)`. `CK_Menus_ParentMenuId` prevents direct self-parenting. |
| `MenuClaim`, `MenuClaims` | Associates a menu item with a permission. | PK `Id` (`varchar(36)`, initialised in C#). Required FKs `MenuId` and `PermissionId` (`varchar(36)` each), both restrict delete. Unique index on `(MenuId, PermissionId)`. `Active` has a SQL default of true. |

## Business rules

A root has no parent. Each parent can contain multiple children. Role type distinguishes platform from organisation navigation, including menus without permission links. Menu writes validate parent and child scope, permission scope and indirect cycles.

Menu queries evaluate active menus and links against effective permissions in the selected platform or tenant context. Endpoints require their own authorisation checks.

The `MenuClaim` mapping configures tracking directly. It does not configure the shared UTC read conversion.

## Entity relationship diagram

```mermaid
erDiagram
    RoleTypes {
        bigint Id PK
    }
    Permissions {
        varchar(36) Id PK
    }
    Menus {
        varchar(36) Id PK
        bigint RoleTypeId FK
        varchar(36) ParentMenuId FK
    }
    MenuClaims {
        varchar(36) Id PK
        varchar(36) MenuId FK
        varchar(36) PermissionId FK
    }
    RoleTypes ||..o{ Menus : classifies
    Menus o|..o{ Menus : contains
    Menus ||..o{ MenuClaims : has
    Permissions ||..o{ MenuClaims : required_by
```

## Flowchart

Workflow for scoped menu retrieval.

```mermaid
flowchart TD
    A[Resolve navigation scope] --> B[Resolve effective permissions]
    B --> C[Load active menus and permission links]
    C --> D[Filter by permission]
    D --> E[Order and assemble visible hierarchy]
```

## Sequence diagram

Interaction for scoped menu retrieval.

```mermaid
sequenceDiagram
    actor Client
    participant Menu as Menu service
    participant Auth as Permission service
    participant DB as SQL Server
    Client->>Menu: Request scoped navigation
    Menu->>Auth: Resolve effective permissions
    Auth->>DB: Read scoped claims and grants
    Auth-->>Menu: Effective permissions
    Menu->>DB: Read active menus and links in scope
    DB-->>Menu: Menu tree data
    Menu-->>Client: Return permitted navigation
```

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and Fluent API mappings | Implemented |
| Execution flow | Design specified |
| Scoped menu retrieval and hierarchy validation | Not implemented |

Schema deployment status is recorded in the [database index](README.md#implementation-status).
