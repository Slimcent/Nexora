# 003 — Organisations, Permissions and Menus

Added `Organisation`, `OrganisationMembership`, `Permission`, `OrganisationUserPermission`, `Menu` and `MenuClaim` to `Nexora.Models`, with one Fluent API configuration per entity. The mappings define filtered active-membership uniqueness, unique permission codes, composite keys for permission links, and a scoped menu hierarchy.

The [database guide](../../database/README.md) records configured fields, keys and relationships. Identity continues to hold role permissions and direct platform claims. Organisation-specific additions attach to a membership.

The shared DbContext and migrations are pending. Future operations must validate role and permission scopes, prevent indirect menu cycles and preserve the last active owner under concurrent changes. Authorisation and menu retrieval remain future work.

## Verification

Solution restore and build succeeded with .NET 10 using one MSBuild worker. The build reported zero warnings and zero errors. The test command exited successfully and ran zero tests because the test projects are scaffolds.
