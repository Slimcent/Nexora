# Menus

## Overview

Menus form a shared navigation hierarchy. Menu claims associate a claim value and role type with an item. Both models define [tracking properties](README.md#shared-tracking-properties).

## Menu management API

`MenuController` delegates to `IMenuService`. All routes below are relative to `/api/menus`. Each success payload is returned in the [standard response envelope](../shared/application-responses.md#http-responses).

| HTTP method and action route | Service method | Request | Success data and rules |
| --- | --- | --- | --- |
| POST `add-menu` | `AddMenu` | `CreateUpdateMenuRequest` body with `name` | HTTP 201 with `MenuResponse`. Creates an active root menu after the highest root order position in a serializable transaction. A matching active name returns a conflict. |
| PUT `update-menu` | `UpdateMenu` | `menuId` query and `CreateUpdateMenuRequest` body | `MenuResponse`. Renames an active menu, preserving its position. A missing menu returns 404, an inactive menu returns 400, and a matching active name returns 409. An unchanged name requires no write. |
| PATCH `activation-toggle-menu` | `ActivationToggle` | `menuId` query | Boolean with the new state. A missing menu returns 404. Reactivation conflicts if another active menu uses its name. |
| GET `get-menu` | `GetMenu` | `menuId` query | `MenuResponse` with its associated claims and count. A missing or inactive menu returns 404. |
| POST `get-menu-items` | `GetMenuItems` | `MenuItemsRequest` body with `claims` | List of active menu names with at least one active association matching a supplied claim, ordered by `OrderId` and `Id`. |
| DELETE `delete-menu` | `DeleteMenu` | `menuId` query | `true` after hard deletion. Missing menus return 404. Existing claim associations or children block deletion. Identity claim references also restrict deletion at the database level. |
| POST `add-menu-claim` | `AddMenuClaim` | `AddClaimsToMenuRequest` body | `true`. Adds missing associations and reactivates inactive matches for the selected role type. Existing active and omitted associations remain intact. |
| DELETE `delete-menu-claim` | `DeleteMenuClaim` | `AddClaimsToMenuRequest` body | `true`. Hard-deletes matching associations in the selected role type and preserves other associations. An empty match is a successful no-op. |
| PATCH `activation-toggle-menu-claim` | `ActivationToggleMenuClaim` | `AddClaimsToMenuRequest` body | `true` after toggling each matching association. No matches return 404. |
| GET `get-paged-menu-claims` | `GetMenuClaims(MenuAndClaimRequest)` | `menuId`, optional `searchTerm`, `orderBy`, `pageNumber` and `pageSize` query | `PagedResponse<MenuClaimResponse>`. Requires an active menu and searches the claim value by case-insensitive substring. Includes active and inactive associations across role types. |
| GET `get-menu-claims` | `GetMenuClaims(GetMenuClaimsRequest)` | `menuId` and optional `roleTypeId` and `active` query | Complete list of `MenuClaimResponse` items for an existing menu, including an inactive menu. The optional filters apply to associations. |
| GET `get-all-menus` | `GetAllMenus` | `MenuRequest` query | `PagedResponse<MenuResponse>` with claim counts and empty claim collections. |
| GET `get-menus-with-claims` | `GetMenusWithClaims` | `MenuRequest` query | `PagedResponse<MenuResponse>` with claim counts and nested associations. |

`MenuRequest` supports optional `active`, `roleTypeId`, `searchTerm`, `orderBy`, `pageNumber` and `pageSize`. The search matches menu names by case-insensitive substring. A role-type filter requires a matching association and scopes the claim count and nested claims to that role type. The active filter applies to menus. Menu pages sort by name and ID. Both claim-list operations sort by claim value and ID. [Pagination](../shared/data/pagination.md)

### Claim association writes

`AddClaimsToMenuRequest` contains a hyphenated GUID `menuId`, a positive numeric `roleTypeId` and a non-empty `claims` array. The three write operations require an active menu. Additions compare claim values case-insensitively and use the unique database index on menu, role type and claim value as a final constraint. Deletion and toggling match the stored claim value against the selected values in memory. Clients can reuse the value returned as `MenuClaimResponse.name` to preserve its casing. Adding an association does not grant a role or user permission.

Example body for `POST /api/menus/add-menu-claim`. The numeric role type ID is illustrative and must correspond to an existing role type.

```json
{
  "menuId": "c5725635-35ee-4bc8-85cb-8c1e19af2dc0",
  "roleTypeId": 1,
  "claims": ["get-all-menus"]
}
```

A successful write returns `{"success":true,"data":true}`. `MenuResponse` exposes `id`, `name`, `orderId`, `claimCount`, `active` and `claims`. Each associated `MenuClaimResponse` exposes `id`, `name` (the stored claim value), `roleTypeId` and `active`.

Menu operations use structured logging. Writes log successful outcomes at Information, expected failures at Warning and routine reads at Debug. Claim-write logs include counts when available.

### Operational limits

The menu endpoints currently accept requests without authorisation. Public deployment depends on the application-wide access-control implementation. Concurrent renames and reactivations can race the active-name check because the database does not enforce active-name uniqueness. Root creation serialises its name check and order assignment. Hierarchy editing and general cycle prevention remain unimplemented.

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
| Menu and claim management, including role-type-filtered retrieval | Implemented |
| Hierarchy editing and general cycle prevention | Not implemented |

The `DecoupleMenuClaimAssociations` migration copies each linked permission code and role type into the existing menu-claim row. It validates the backfill before replacing the old foreign keys and indexes. Recovery of the old schema and data requires a pre-migration backup.

Schema deployment status is recorded in the [database index](README.md#implementation-status).
