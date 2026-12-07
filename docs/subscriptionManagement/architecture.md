# SubscriptionManagement Architecture

## Overview

SubscriptionManagement manages organisation accounts, memberships, authorisation, subscription plans and feature entitlements within Nexora.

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
    APPLICATION_USER ||--o{ ORGANISATION_MEMBERSHIP : has
    ORGANISATION ||--o{ ORGANISATION_MEMBERSHIP : contains
    APPLICATION_ROLE ||--o{ ORGANISATION_MEMBERSHIP : assigned
    APPLICATION_ROLE ||--o{ APPLICATION_ROLE_CLAIM : grants
    ORGANISATION_MEMBERSHIP ||--o{ ORGANISATION_USER_PERMISSION : receives
    PERMISSION ||--o{ ORGANISATION_USER_PERMISSION : grants

    ORGANISATION ||--o{ SUBSCRIPTION : owns
    PLAN ||--o{ SUBSCRIPTION : selected_by

    PLAN ||--o{ PLAN_ENTITLEMENT : defines
    FEATURE ||--o{ PLAN_ENTITLEMENT : configures

    SUBSCRIPTION ||--o{ SUBSCRIPTION_CHANGE : records
```

The diagram includes implemented organisation, Identity, permission and subscription mappings. See the [database guide](../database/README.md) for configured constraints and pending runtime rules.

Each organisation represents a tenant. Users may belong to multiple organisations through separate memberships, with permissions evaluated within the selected organisation.

An organisation maintains one current subscription, while historical subscriptions remain available for reference and auditing.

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

`ApplicationUserRole` is reserved for platform roles (SuperAdmin and Support), and `ApplicationUserClaim` represents direct platform claims. `OrganisationMembership` models assignments of Owner, Admin and Member within a tenant. `ApplicationRoleClaim` carries role permissions, and `OrganisationUserPermission` adds a direct grant through one membership. Persistence and services must enforce assignment scopes. The future handler must use the active membership for the requested tenant and filter inactive roles, claims and grants.

## Menus

Menus are classified as Platform or Organisation. `MenuClaim` links menu items to catalogue permissions, and `OrderId` orders siblings. Menu visibility will use effective permissions in the relevant scope. Endpoints require separate authorisation.

## Subscription Plans and Entitlements

Plans define capabilities and limits through configurable entitlements.

Example feature identifiers:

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

The lifecycle is a proposed model. Scheduled cancellation, reactivation, grace periods and payment-provider transitions will be finalised during implementation.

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

The mapped SQL Server filtered indexes enforce one active membership per user and organisation and one current subscription per organisation once applied. Organisation role compatibility, final-owner protection and lifecycle transitions require future validation and transactional operations.

Concurrent plan changes and quota reservations require coordinated validation of the effective entitlement.

## Testing

Unit tests cover organisation rules, permissions, entitlement evaluation and subscription transitions.

Integration tests cover membership constraints, tenant isolation, persistence and concurrent subscription operations.

## Implementation Status

The entity mappings cover Identity, organisations, permissions, menus, plans, entitlements and subscription history. The shared DbContext, migrations, membership operations, authentication, permission evaluation and subscription services are pending.
