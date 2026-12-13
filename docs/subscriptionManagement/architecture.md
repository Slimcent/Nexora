# SubscriptionManagement Architecture

## Overview

SubscriptionManagement defines organisation accounts, memberships, authorisation, subscription plans and feature entitlements.

The module defines access to subscription-controlled capabilities and exposes contracts consumed by QRManager.

## Module Structure

```text
SubscriptionManagement/
├── SubscriptionManagement.Application/
└── SubscriptionManagement.Interface/
```

| Project | Responsibility |
| --- | --- |
| `SubscriptionManagement.Application` | Organisation, membership, subscription and entitlement operations |
| `SubscriptionManagement.Interface` | Application service and persistence contracts |
| `Nexora.Models` | SubscriptionManagement entities and Fluent API configurations in the shared Models project |

HTTP endpoints are hosted by `Nexora.Api`. Persistence implementations are provided by `Nexora.Data`.

## Component Architecture

The diagram presents the module design. Runtime component status is summarised below.

```mermaid
flowchart TB
    API["Nexora.Api"]

    subgraph SubscriptionManagement
        APP["Application Services"]
        CONTRACTS["Service and Persistence Contracts"]
        MODELS["Nexora.Models (SubscriptionManagement)"]
    end

    DATA["Nexora.Data"]
    DB[("SQL Server")]

    API --> APP
    APP --> CONTRACTS
    APP --> MODELS
    DATA -.->|Implements persistence contracts| CONTRACTS
    DATA --> DB
```

## Domain Model

| Entity | Responsibility |
| --- | --- |
| ApplicationUser | Account identity and authentication |
| Organisation | Tenant and subscription owner |
| OrganisationMembership | User and organisation role assignment within one tenant |
| ApplicationRole | Platform or organisation access role |
| Permission | Operation catalogue entry classified by role type |
| OrganisationUserPermission | Additional permission granted through a specific membership |
| Plan | Subscription offering |
| Feature | Subscription-controlled capability |
| PlanEntitlement | Feature availability or limit assigned to a plan |
| Subscription | Organisation subscription and lifecycle |
| SubscriptionChange | Subscription change history |

The Identity foundation implements `ApplicationUser`, `ApplicationRole`, `ApplicationUserRole`, `ApplicationUserClaim` and `ApplicationRoleClaim` in `Nexora.Models`, with numeric `UserType` and `RoleType` lookups. The [Identity foundation record](development/002-identity-foundation.md) describes the mappings and initial records.

## Entity Relationships

```mermaid
erDiagram
    ApplicationUser ||..o{ OrganisationMembership : has
    Organisation ||..o{ OrganisationMembership : contains
    ApplicationRole ||..o{ OrganisationMembership : assigned
    ApplicationRole ||..o{ ApplicationRoleClaim : grants
    OrganisationMembership ||--o{ OrganisationUserPermission : receives
    Permission ||--o{ OrganisationUserPermission : grants

    Organisation ||..o{ Subscription : owns
    Plan ||..o{ Subscription : selected_by

    Plan ||--o{ PlanEntitlement : defines
    Feature ||--o{ PlanEntitlement : configures

    Subscription ||..o{ SubscriptionChange : records
```

The diagram includes implemented organisation, Identity, permission and subscription mappings. See the [database guide](../database/README.md) for configured constraints and business rules.

Each organisation represents a tenant. Users may belong to multiple organisations through separate memberships, with permissions evaluated within the selected organisation.

The subscription mapping permits at most one current subscription per organisation and retains historical records.

## Organisation Management

Organisations provide the ownership boundary for subscriptions and QR code resources.

The membership model supports organisation-specific roles and access permissions.

Core invariants include:

- An active organisation retains at least one active owner.
- A user has at most one active membership per organisation.
- Organisation permissions do not extend to other organisations.
- Membership and ownership changes maintain referential integrity.

## Authentication and Authorisation

Authentication establishes user identity. Authorisation evaluates organisation membership, assigned permissions and resource ownership.

Subscription entitlements determine whether a feature is available under the organisation's current plan.

```mermaid
flowchart TD
    A["Authenticated Request"] --> B{"Valid Organisation Membership?"}
    B -->|No| X["Access Denied"]
    B -->|Yes| C{"Required Permission?"}
    C -->|No| X
    C -->|Yes| D{"Feature Entitlement?"}
    D -->|No| Y["Feature Unavailable"]
    D -->|Yes| E["Continue Operation"]
```

Permission checks and subscription entitlements are separate application concerns.

`ApplicationUserRole` is reserved for platform roles (SuperAdmin, Support and Customer), and `ApplicationUserClaim` represents direct platform claims. `OrganisationMembership` models assignments of Owner, Admin and Member within a tenant. `ApplicationRoleClaim` carries role permissions, and `OrganisationUserPermission` adds a direct grant through one membership. Assignment operations validate scope. Organisation authorisation resolves the active membership for the requested tenant and evaluates active roles, claims and grants.

## Menus

Organisation registration designates the registrant as the first member with the seeded Owner role. The registration workflow resolves `OWNER` in the `ORGANISATION` role type by seed code and stores the resolved role ID in the membership. The registration request carries no Owner ID or code. User creation, organisation creation and the Owner membership are one transaction. Registration and provisioning are not implemented.

An Owner can invite an email address to the organisation. An invitation records the organisation, optional Organisation role, token hash, expiry and acceptance time. The recipient follows a link and signs in or registers before acceptance. Acceptance uses the selected Organisation role when present. Otherwise, it resolves the seeded Member role by code and uses its database ID. The workflow creates the membership and marks the invitation accepted in one transaction, including account creation when part of the same workflow. Invitation sending, account registration and acceptance are not implemented.


The paginated role listing accepts a numeric `RoleTypeId` filter. Role assignment resolves the selected role and uses the membership for Organisation roles. Organisation administration is designed to restrict role visibility and assignment to the Organisation role type. Caller authorisation policies remain unimplemented.

Organisation permission grants must reference an Organisation permission and a membership in the organisation being administered. Role claims carry permission codes rather than a foreign key to the permission catalogue. Claim assignment must resolve those codes against the catalogue and require the role, permission and any selected menu to share the Organisation scope. The existing foreign keys identify the referenced records. The shared claim service implements scoped Organisation role and direct member grants. It validates the relevant role type and permission catalogue records. Caller authorisation for these operations remains unimplemented.


Menus are shared navigation items. `MenuClaim` associates a stored claim value and role type with an item. `OrderId` orders siblings. Menu item lookup filters on submitted claim values. Endpoint authorisation remains planned.

## Subscription Plans and Entitlements

Plans define capabilities and limits through configurable entitlements.

Illustrative feature identifiers

```text
qr.static.max_count
qr.dynamic.max_count
qr.analytics.advanced
```

SubscriptionManagement resolves the applicable entitlement for an organisation. QRManager owns the resource counts used to enforce QR-specific limits.

Entitlement evaluation accounts for the organisation's current subscription state and effective plan.

## Subscription Lifecycle

```mermaid
stateDiagram-v2
    [*] --> Trial: Trial activation
    [*] --> Active: Paid activation

    Trial --> Active: Conversion
    Trial --> Expired: Trial expiry

    Active --> PastDue: Payment failure
    PastDue --> Active: Payment recovery
    PastDue --> Cancelled: Termination

    Active --> Cancelled: Immediate cancellation
    Active --> Expired: End of term
```

An active subscription scheduled for cancellation can remain effective until the end of its paid period.

## Integration with QRManager

QRManager consumes SubscriptionManagement interfaces for organisation permissions and subscription entitlements.

```mermaid
sequenceDiagram
    participant QR as QRManager
    participant SUB as SubscriptionManagement

    QR->>SUB: Check Organisation Permission
    SUB-->>QR: Permission Decision

    QR->>SUB: Resolve Feature Entitlement
    SUB-->>QR: Allowed Limit

    Note over QR: Quota enforcement remains in QRManager
```

The module does not manage QR code records or maintain QR usage counters.

## Data Integrity

The mapped SQL Server filtered indexes enforce one active membership per user and organisation and one current subscription per organisation once applied. Assignment validation and transactions preserve role compatibility, final-owner protection and valid lifecycle transitions.

Concurrent plan changes and quota reservations require coordinated validation of the effective entitlement.

## Testing

The unit test design covers organisation rules, permissions, entitlement evaluation and subscription transitions.

The integration test design covers membership constraints, tenant isolation, persistence and concurrent subscription operations.

## Implementation Status

| Component | Status |
| --- | --- |
| Identity, organisation, permission, menu and subscription mappings | Implemented |
| Membership operations, tenant authorisation, entitlements and subscription transitions | Design specified |
| Shared `NexoraDbContext` and SQL Server registration | Implemented |
| Shared menu, role and claim administration, persistence migrations and shared integration tests | Implemented |
| Subscription runtime services and module-specific business tests | Not implemented |
| Scheduled cancellation, reactivation, grace periods and provider-driven transitions | Unspecified |
