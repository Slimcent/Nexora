# Identity

SubscriptionManagement owns the Identity model. The mappings keep ASP.NET Core Identity table names and key shapes for its built-in relationships. SQL types assume the planned SQL Server provider.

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

```mermaid
erDiagram
    USER_TYPE ||--o{ APPLICATION_USER : classifies
    ROLE_TYPE ||--o{ APPLICATION_ROLE : classifies
    APPLICATION_USER ||--o{ APPLICATION_USER_ROLE : has
    APPLICATION_ROLE ||--o{ APPLICATION_USER_ROLE : assigned
    APPLICATION_USER ||--o{ APPLICATION_USER_CLAIM : has
    APPLICATION_ROLE ||--o{ APPLICATION_ROLE_CLAIM : has
    APPLICATION_USER ||--o{ IDENTITY_USER_LOGIN : has
    APPLICATION_USER ||--o{ IDENTITY_USER_TOKEN : has
    APPLICATION_USER ||--o| CUSTOMER : has
    APPLICATION_USER ||--o| STAFF : has
    APPLICATION_USER ||--o| ADDRESS : has
    APPLICATION_USER ||--o{ REFRESH_TOKEN : owns
    REFRESH_TOKEN o|--o| REFRESH_TOKEN : replaces
```

Seed definitions classify SuperAdmin and Support as platform roles and Owner, Admin and Member as organisation roles. Platform role assignments go through `ApplicationUserRole`. Organisation assignments go through memberships. The future write path must validate assignment scope. Permission claims carry permission codes in `ClaimValue`; Identity claims have no foreign key to the permission catalogue. Future permission evaluation must require active records and validate scope and catalogue membership.

User type describes the account category independently of role assignments. The profile foreign keys allow one of each profile per user. Future profile creation must validate the user type and keep the categories mutually exclusive.

Refresh tokens store only digests. The future rotation operation must atomically consume an unexpired and unrevoked token and link its replacement. A reused rotated token can identify the family to revoke through `TokenFamilyId`. Family revocation and cleanup are service responsibilities.
