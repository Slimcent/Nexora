# Database documentation

## Overview

Nexora’s persistence architecture uses a single SQL Server database. `Nexora.Models` defines entities and Fluent API mappings. `Nexora.Data` owns `NexoraDbContext`, SQL Server registration and automatic entity tracking. [Persistence foundation](../shared/data/README.md)

Column types use SQL Server mappings. Required or nullable status follows Fluent API and nullable reference type declarations. Tables and diagrams identify configured keys. EF Core can add supporting foreign-key indexes by convention.

## Domain index

| Guide | Configured tables | Scope |
| --- | ---: | --- |
| [Identity](identity.md) | 13 | Accounts, roles, claims, logins, tokens, profiles and addresses |
| [Organisations and permissions](organisations.md) | 4 | Tenants, memberships, permission catalogue and direct grants |
| [Menus](menus.md) | 2 | Navigation hierarchy and permission links |
| [Subscriptions](subscriptions.md) | 6 | Plans, features, entitlements and subscription state and history |
| [Payments](payments.md) | 4 | Invoices, payment attempts and status lookups |
| [QRManager](qr-manager.md) | 4 | QR codes, type lookup, counters and scans |
| [Auditing](auditing.md) | 3 | Audit events, outcomes and locations |
| [Idempotency](idempotency.md) | 1 | Tenant-scoped request reservations and completion records |

Shared lookup tables are documented with their owning domain. Each domain guide contains a schema diagram, a flowchart and a sequence diagram.

## Shared tracking properties

| Property | SQL Server type | Nullability and behaviour |
| --- | --- | --- |
| `Active` | `bit` | Required. Initialised to true in C#. `MenuClaims` and `OrganisationQrUsages` also configure a SQL default of true. |
| `CreatedBy`, `UpdatedBy` | `varchar(36)` | Nullable actor identifiers with no foreign keys. |
| `CreatedAt`, `UpdatedAt` | `datetime2` | Required. Initialised to UTC in C#. The shared Fluent API helper restores UTC kind on read. `MenuClaims` and `OrganisationQrUsages` configure the columns directly and omit that conversion. |

Other timestamp columns follow their individual mappings.

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and mappings | Implemented. The repository configures 37 tables, including Identity login and provider token types. |
| `NexoraDbContext` and automatic tracking updates | Implemented |
| Generated migrations | Not implemented |
| Deployed tables | Unverified. The guides describe the configured schema. |
