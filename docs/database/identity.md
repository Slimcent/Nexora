# Identity

## Overview

SubscriptionManagement owns accounts, role assignments, claims, profiles, addresses and refresh-token history. Built-in login and token types use ASP.NET Core Identity table names and key definitions.

## Tables

| Entity and configured table | Purpose and important columns | Keys, indexes and constraints |
| --- | --- | --- |
| `ApplicationUser`, `AspNetUsers` | Account with required `FirstName` and `LastName` (`nvarchar(100)`), username, email and their normalised forms (`nvarchar(256)`), and inherited credential and lockout fields. | PK `Id` (`varchar(36)`, generated in C#). Required FK `UserTypeId` (`bigint`), restrict delete. Unique `UserNameIndex` on normalised username, nonunique `EmailIndex` on normalised email. Concurrency stamp is a concurrency token. |
| `ApplicationRole`, `AspNetRoles` | Reusable role with `Name` and `NormalizedName` (`nvarchar(256)`) and required `Description` (`nvarchar(500)`). | PK `Id` (`varchar(36)`, generated in C#). Required FK `RoleTypeId` (`bigint`), restrict delete. Unique `RoleNameIndex` on normalised name. Concurrency stamp is a concurrency token. |
| `ApplicationUserRole`, `AspNetUserRoles` | Global platform role assignment. | Composite PK `(UserId, RoleId)` (`varchar(36)` each). Both columns are required FKs to the user and role respectively, with cascading deletes. |
| `ApplicationUserClaim`, `AspNetUserClaims` | Direct platform claim. Required `ClaimType` (`nvarchar(256)`) and `ClaimValue` (`nvarchar(2048)`). | PK `Id` (`int`). Required FK `UserId` (`varchar(36)`), cascade delete. |
| `ApplicationRoleClaim`, `AspNetRoleClaims` | Claim attached to a platform or organisation role. Required `ClaimType` (`nvarchar(256)`) and `ClaimValue` (`nvarchar(2048)`). | PK `Id` (`int`). Required FK `RoleId` (`varchar(36)`), cascade delete. |
| `UserType`, `UserTypes` | Account classification. Required `Name` (`nvarchar(50)`), seeded as Staff (1) and Customer (2). | PK `Id` (`bigint`). Unique index on `Name`. |
| `RoleType`, `RoleTypes` | Role and permission scope. Required `Name` (`nvarchar(50)`), seeded as Platform (1) and Organisation (2). | PK `Id` (`bigint`). Unique index on `Name`. |
| `IdentityUserLogin<string>`, `AspNetUserLogins` | External login with `LoginProvider` and `ProviderKey` (`nvarchar(128)` each) and optional provider display name. | Composite PK `(LoginProvider, ProviderKey)`. Required FK `UserId` (`varchar(36)`), cascade delete. |
| `IdentityUserToken<string>`, `AspNetUserTokens` | Identity-managed provider token. `LoginProvider` and `Name` are `nvarchar(128)`, with optional `Value`. | Composite PK `(UserId, LoginProvider, Name)`. `UserId` (`varchar(36)`) is a required FK, cascade delete. |
| `Customer`, `Customers` | Customer profile with optional `DisplayName` (`nvarchar(120)`). | PK `Id` (`varchar(36)`). Required, unique FK `UserId` (`varchar(36)`), cascade delete. |
| `Staff`, `Staff` | Staff profile with optional `JobTitle` (`nvarchar(120)`). | PK `Id` (`varchar(36)`). Required, unique FK `UserId` (`varchar(36)`), cascade delete. |
| `Address`, `Addresses` | Optional user address. Nullable `Street` (`varchar(150)`), `HouseNumber` (`varchar(20)`), `AddressLine2` (`nvarchar(150)`), `City`, `State` and `Country` (`nvarchar(100)` each), and `PostalCode` (`varchar(20)`). | PK `Id` (`varchar(36)`, generated in C#). Required and unique FK `UserId` (`varchar(36)`), cascade delete. |
| `RefreshToken`, `RefreshTokens` | Rotation history. `TokenHash` is a 32-byte digest. `CreatedAt`, `ExpiresAt` and optional `RevokedAt` are `datetimeoffset`. Optional `RevokedByUserId` stores an actor ID without an FK, and `RevocationReason` is `nvarchar(200)`. | PK `Id` and required `UserId` FK (`varchar(36)`), cascade delete. Unique hash and expiry index. Alternate key `(UserId, TokenFamilyId, Id)` targets the optional same-user, same-family replacement FK. A filtered unique index on the replacement tuple prevents two predecessors from pointing to the same replacement. Replacement deletes are restricted. Checks require expiry after creation, revocation on or after creation, and revocation when linking a different replacement. |

EF Core conventions can add supporting indexes for foreign keys. Users, roles, role assignments, claims, account and role types, profiles and addresses use the [shared tracking columns](README.md). Identity logins, provider tokens and refresh tokens use their own fields. All string IDs on refresh tokens, including `TokenFamilyId` and `ReplacedByTokenId`, use `varchar(36)`.

## Business rules

Seed definitions classify SuperAdmin and Support as platform roles and Owner, Admin and Member as organisation roles. Platform role assignments go through `ApplicationUserRole`. Organisation assignments go through memberships. The assignment design validates role scope. Permission claims store permission codes in `ClaimValue` without a foreign key to the permission catalogue. Permission evaluation checks activity, scope and catalogue membership.

User type describes the account category independently of role assignments. The profile foreign keys allow one of each profile per user. Profile creation validates the user type and maintains mutually exclusive profile categories.

Refresh tokens store only digests. Token rotation consumes an eligible token and links its replacement atomically. A reused rotated token can identify the family to revoke through `TokenFamilyId`. Family revocation and cleanup are service responsibilities.

## Entity relationship diagram

```mermaid
erDiagram
    AspNetUsers {
        varchar(36) Id PK
        bigint UserTypeId FK
    }
    AspNetRoles {
        varchar(36) Id PK
        bigint RoleTypeId FK
    }
    AspNetUserRoles {
        varchar(36) UserId PK, FK
        varchar(36) RoleId PK, FK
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
    }
    RoleTypes {
        bigint Id PK
    }
    AspNetUserClaims {
        int Id PK
        varchar(36) UserId FK
    }
    AspNetRoleClaims {
        int Id PK
        varchar(36) RoleId FK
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
    RoleTypes ||..o{ AspNetRoles : classifies
    AspNetUsers ||--o{ AspNetUserRoles : has
    AspNetRoles ||--o{ AspNetUserRoles : assigned
    AspNetUsers ||..o{ AspNetUserClaims : has
    AspNetRoles ||..o{ AspNetRoleClaims : has
    AspNetUsers ||..o{ AspNetUserLogins : has
    AspNetUsers ||--o{ AspNetUserTokens : has
    AspNetUsers ||..o| Customers : has
    AspNetUsers ||..o| Staff : has
    AspNetUsers ||..o| Addresses : has
    AspNetUsers ||..o{ RefreshTokens : owns
    RefreshTokens o|..o| RefreshTokens : replaces
```

## Flowchart

Refresh-token rotation and reuse detection.

```mermaid
flowchart TD
    Start[Resolve token by digest] --> State{Token state}
    State -->|Eligible| Rotate[Revoke current token and link replacement atomically]
    State -->|Rotated token reused| Revoke[Revoke token family]
    State -->|Invalid or expired| Reject[Reject refresh]
    Revoke --> Reject
    Rotate --> Result[Return replacement]
```

## Sequence diagram

Refresh-token rotation and reuse detection.

```mermaid
sequenceDiagram
    actor Client
    participant Identity as Identity service
    participant DB as SQL Server
    Client->>Identity: Request token refresh
    Identity->>DB: Read token and family by digest
    alt Eligible token
        Identity->>DB: Conditionally revoke and link replacement in one transaction
        Identity-->>Client: Return replacement
    else Rotated token reused
        Identity->>DB: Revoke token family
        Identity-->>Client: Reject refresh
    else Invalid or expired token
        Identity-->>Client: Reject refresh
    end
```

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and Fluent API mappings | Implemented |
| Execution flow | Design specified |
| Profile creation, authorisation and token rotation | Not implemented |

Schema deployment status is recorded in the [database index](README.md#implementation-status).
