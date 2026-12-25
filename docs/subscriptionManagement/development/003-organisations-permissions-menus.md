# 003 — Organisations, Permissions and Menus

## Overview

`Nexora.Models` defines `Organisation`, `OrganisationMembership`, `Permission`, `OrganisationUserPermission`, `Menu` and `MenuClaim` with one Fluent API configuration per entity. The mappings define filtered active-membership uniqueness, unique permission codes, a composite key for direct membership grants, a unique menu and permission pair, and a scoped menu hierarchy.

The [database guide](../../database/README.md) records configured fields, keys and relationships. Identity continues to hold role permissions and direct platform claims. Organisation-specific additions attach to a membership.

## Foundation milestone status

**Implemented** — entities and mappings.

**Design specified** — scope validation, hierarchy cycle prevention and transactional protection of the final active owner.

**Milestone scope** � This entry records the initial implementation. The [module architecture](../architecture.md#implementation-status) records the current status.

Current status is recorded in [Organisations and permissions](../../database/organisations.md), [Menus](../../database/menus.md) and [SQL Server migrations](../../shared/data/migrations.md).

## Foundation milestone verification

Solution restore and build succeeded with .NET 10 using one MSBuild worker. The build reported zero warnings and zero errors. The test command exited successfully and ran zero tests because the test projects contain no executable test cases.
