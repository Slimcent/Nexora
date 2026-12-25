# 002 — Identity Foundation

## Overview

The shared `Nexora.Models` project contains the ASP.NET Core Identity entities and their EF Core configurations. Users and roles use string GUIDs. Role assignments use Identity's composite user and role key, and claims retain Identity's integer keys. All seven entities implement `ITracker` with an active flag, optional actor IDs and UTC timestamps.

```mermaid
erDiagram
    UserType ||..o{ ApplicationUser : classifies
    RoleType ||..o{ ApplicationRole : classifies
    ApplicationUser ||..o{ APPLICATION_USER_ROLE : has
    ApplicationRole ||..o{ APPLICATION_USER_ROLE : assigned
    ApplicationUser ||..o{ APPLICATION_USER_CLAIM : has
    ApplicationRole ||..o{ ApplicationRoleClaim : has
```

Lookup names are unique. The mappings preserve Identity's normalised username, email and role indexes. Lookup rows are protected from deletion while referenced. User and role deletes cascade to their dependent claims and global assignments.

The mappings define Staff and Customer user types, Platform and Organisation role types, and the initial roles. SuperAdmin and Support are platform roles. Owner, Admin and Member are organisation roles assigned through memberships in the authorisation design.

The role-type foreign key identifies a role's scope. Global role assignments and direct user claims are platform-scoped. The authorisation design evaluates active roles and claims.

## Implementation Status

**Implemented** — Identity models, seeds and Fluent API mappings.

**Milestone scope** � This entry records the initial implementation. The [module architecture](../architecture.md#implementation-status) records the current status.
