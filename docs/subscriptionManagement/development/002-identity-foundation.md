# 002 — Identity Foundation

The shared `Nexora.Models` project contains the ASP.NET Core Identity entities and their EF Core configurations. Users and roles use string GUIDs. Role assignments use Identity's composite user and role key, and claims retain Identity's integer keys. All seven entities implement `ITracker` with an active flag, optional actor IDs and UTC timestamps.

```mermaid
erDiagram
    USER_TYPE ||--o{ APPLICATION_USER : classifies
    ROLE_TYPE ||--o{ APPLICATION_ROLE : classifies
    APPLICATION_USER ||--o{ APPLICATION_USER_ROLE : has
    APPLICATION_ROLE ||--o{ APPLICATION_USER_ROLE : assigned
    APPLICATION_USER ||--o{ APPLICATION_USER_CLAIM : has
    APPLICATION_ROLE ||--o{ APPLICATION_ROLE_CLAIM : has
```

Lookup names are unique. The mappings preserve Identity's normalised username, email and role indexes. Lookup rows are protected from deletion while referenced. User and role deletes cascade to their dependent claims and global assignments.

The mappings define Staff and Organisation user types, Platform and Organisation role types, and the initial roles. SuperAdmin and Support are platform roles. Owner, Admin and Member are organisation roles intended for future membership assignments. Seed definitions will become database records when migrations are introduced and applied.

The role-type foreign key identifies a role's scope. Future persistence and services must restrict global role assignments to platform roles. Direct user claims are platform-scoped, and the future authorisation handler must exclude inactive roles and claims from permission evaluation.

The shared DbContext, migrations, Identity service registration, membership assignments and permission evaluation remain pending.
