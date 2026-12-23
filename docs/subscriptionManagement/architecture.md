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
| OrganisationUserClaim | Additional permission granted through a specific membership |
| Plan | Subscription offering |
| PlanEntitlement | Nullable static and dynamic QR limits and the advanced analytics switch |
| Subscription | Organisation subscription and lifecycle |
| SubscriptionStatus | Lifecycle lookup |
| SubscriptionHistory | Subscription change history |
| OrganisationQrUsage | QRManager counters for an organisation |

The Identity foundation implements `ApplicationUser`, `ApplicationRole`, `ApplicationUserRole`, `ApplicationUserClaim` and `ApplicationRoleClaim` in `Nexora.Models`, with numeric `UserType` and `RoleType` lookups. The [Identity foundation record](development/002-identity-foundation.md) describes the mappings and initial records.

## Entity Relationships

```mermaid
erDiagram
    ApplicationUser ||..o{ OrganisationMembership : has
    Organisation ||..o{ OrganisationMembership : contains
    ApplicationRole ||..o{ OrganisationMembership : assigned
    ApplicationRole ||..o{ ApplicationRoleClaim : grants
    OrganisationMembership ||--o{ OrganisationUserClaim : receives
    Permission ||--o{ OrganisationUserClaim : grants

    Organisation ||..o{ Subscription : owns
    Plan ||..o{ Subscription : selected_by

    Plan ||..o| PlanEntitlement : defines

    Subscription ||..o{ SubscriptionHistory : records
```

The diagram includes implemented organisation, Identity, permission and subscription mappings. See the [database guide](../database/README.md) for configured constraints and business rules.

Each organisation represents a tenant. Users may belong to multiple organisations through separate memberships, with permissions evaluated within the selected organisation.

The subscription mapping permits at most one current subscription per organisation and retains historical records.

## Organisation Management

Organisations provide the ownership boundary for subscriptions and QR code resources.

The membership model supports organisation-specific roles and access permissions. `Active` controls membership availability, affected by tenant and role state when evaluating permissions. `IsCurrent` records selection and has a filtered unique index per user. Protected requests still require the JWT-selected Organisation and an active membership.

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
    A["JWT-authenticated request"] --> B{"Selected Organisation matches target and membership is active?"}
    B -->|No| X["Deny"]
    B -->|Yes| C{"Effective Organisation permission after blacklist?"}
    C -->|No| X
    C -->|Yes| E["Execute scoped service operation"]
```

Permission checks and subscription entitlements are separate application concerns.

`ApplicationUserRole` is reserved for Platform roles (`super-admin`, `support` and `customer`), and `ApplicationUserClaim` represents direct platform claims. `OrganisationMembership` models assignments of `owner`, `admin` and `member` within a tenant. `ApplicationRoleClaim` carries Platform role permissions. `OrganisationRoleClaim` grants a role permission within a tenant, and `OrganisationUserClaim` adds a direct grant through one membership. Assignment operations validate scope. Organisation authorisation resolves the active membership for the requested tenant and evaluates active roles, claims and grants.

## Organisation registration and invitations

Anonymous registration uses `POST /api/organisation/create-organisation`. The request supplies the organisation name, optional description, and the representative account details. The server resolves the Customer user type and the active `OWNER` role in the active `ORGANISATION` role type. Before account creation it checks the active FREE plan, its active entitlement with five static slots and two dynamic slots and advanced analytics disabled, and the active `ACTIVE` subscription status. The existing Identity callback stages the Organisation, active current Owner membership, current FREE subscription and active QR usage with zero static and dynamic counts. The Owner role ID is stored only on the membership. The subscription starts at the current UTC time and has no end date. An unavailable or incompatible subscription prerequisite returns HTTP 409. Identity saves the graph within the shared transaction, and any persistence or commit failure rolls back the entire registration. After commit, Hangfire queues the account email and the API returns HTTP 201 with the Organisation ID.

The invitation design permits a user with the `owner` role to invite an email address to the organisation. An invitation records the organisation, optional Organisation role, token hash, expiry and acceptance time. The recipient follows a link and signs in or registers before acceptance. Acceptance uses the selected Organisation role when present. Otherwise, it resolves the seeded `member` role by code and uses its database ID. The workflow creates the membership and marks the invitation accepted in one transaction, including account creation when part of the same workflow. Invitation sending, invitation-based account creation and acceptance remain planned.


The paginated role listing accepts a numeric `RoleTypeId` filter. Role assignment resolves the selected role and uses the membership for Organisation roles. Organisation administration is designed to restrict role visibility and assignment to the Organisation role type. Protected shared operations resolve scope from persisted roles and the selected Organisation.

Organisation permission grants must reference an Organisation permission and a membership in the organisation being administered. Organisation role and direct member claims reference `Permission.Id`. Claim assignment resolves endpoint claim values against the active catalogue and validates the applicable scope. The existing foreign keys identify the referenced records. The shared claim service implements scoped Organisation role and direct member grants. It validates the relevant role type and permission catalogue records.


## Organisation information updates

`PATCH /api/organisation/update-organisation` requires the Organisation `update-organisation` permission. The service validates the authenticated selected Organisation against the request ID before updating through the existing transaction.



```json
{
  "organisationId": "b5e41a28-5e80-4c02-9354-25a244f255dc",
  "name": "Example Studio",
  "description": null
}
```

Name is required and limited to 200 characters. Description is limited to 1000 characters. Omission retains it and null clears it. HTTP 200 returns `{"success":true,"data":"b5e41a28-5e80-4c02-9354-25a244f255dc"}`. The update uses a tracked Organisation and its Unit of Work and audit transaction. The membership, current subscription, permissions and QR usage are outside the update model. Personal addresses belong to Identity users.

Reference data registers the Organisation permission. A scoped role or direct membership grant must be configured before a caller can use the endpoint.

## Organisation details

`GET /api/organisation/get-organisation?organisationId=<hyphenated-guid>` uses the named `Authorization` policy and `Both` scope. The existing resolver applies the Platform grant for Staff and the selected Organisation grant for Customers. The thin action delegates to `OrganisationService.GetOrganisation`, which uses the existing Organisation access guard. Staff can use the Platform grant without a selected Organisation. Customers must match the selected Organisation. Reference data adds `get-organisation` to the Organisation permission catalogue and seeds the scoped Platform claim for Super Admin.

The response uses read-only projections for the Organisation and its QR usage, the member list and the current subscription. Each member is a membership record and takes its role from `OrganisationMembership.Role`. The response includes inactive memberships and omits Identity credentials. Total and active or inactive counts describe membership rows. Owner, Admin and regular member totals include inactive rows and use the seeded role codes. Invitation count includes all invitation records. Missing usage or current subscription returns null for its object. A null entitlement limit means unlimited and a zero limit means unavailable. Remaining allowances are floored at zero.

Example `200 OK` response:

```json
{
  "success": true,
  "data": {
    "organisationId": "b5e41a28-5e80-4c02-9354-25a244f255dc",
    "name": "Example Studio",
    "description": null,
    "active": true,
    "createdAt": "2026-12-18T10:00:00Z",
    "updatedAt": "2026-12-18T10:00:00Z",
    "members": [{
      "membershipId": "91ad9a13-dc7d-4715-8986-a046524066e2",
      "userId": "21bd538e-b69c-441d-803e-d1bb2291ffa6",
      "firstName": "Alex",
      "lastName": "Example",
      "email": "alex@example.test",
      "roleId": "1ffe0f56-8703-481e-b0b6-368269e4129d",
      "roleName": "owner",
      "roleCode": "OWNER",
      "membershipActive": true,
      "isCurrent": true,
      "createdAt": "2026-12-18T10:00:00Z"
    }],
    "membershipStatistics": {
      "totalMembers": 1, "activeMembers": 1, "inactiveMembers": 0,
      "totalOwners": 1, "totalAdmins": 0, "totalRegularMembers": 0
    },
    "currentSubscription": {
      "subscriptionId": "bf3badd5-ee1b-4739-89b1-65a0e73ba85a",
      "planId": "9e3758c1-c974-467e-a4a6-f559c359a9c5",
      "planName": "Free",
      "planCode": "FREE",
      "subscriptionStatus": "Active",
      "startsAt": "2026-12-18T10:00:00+00:00",
      "endsAt": null,
      "isCurrent": true,
      "active": true,
      "entitlement": { "maxStaticQrCodes": 5, "maxDynamicQrCodes": 2, "advancedAnalyticsEnabled": false }
    },
    "qrUsage": {
      "staticQrCount": 2, "dynamicQrCount": 1, "totalQrCount": 3,
      "maxStaticQrCodes": 5, "maxDynamicQrCodes": 2,
      "remainingStaticQrCodes": 3, "remainingDynamicQrCodes": 1
    },
    "invitationCount": 0
  }
}
```

## Organisation status toggling

`PATCH /api/organisation/toggle-organisation-status` requires the Platform `toggle-organisation-status` permission. Send `{"organisationId":"b5e41a28-5e80-4c02-9354-25a244f255dc"}`. HTTP 200 returns `{"success":true,"data":"b5e41a28-5e80-4c02-9354-25a244f255dc"}`. The service reverses `Organisation.Active` while retaining the ID, memberships, invitations, subscriptions, subscription histories, entitlements, QR records and counters, and permissions. Subscription lifecycle status remains a separate concern.

The central authorisation policy excludes inactive Organisations when checking Organisation grants. A Platform grant can reactivate an inactive Organisation without an active membership there.

```mermaid
flowchart TD
    A[Platform policy verifies toggle permission] --> B[Thin controller calls OrganisationService]
    B --> C[Validate ID and begin serializable transaction]
    C --> D{Organisation exists?}
    D -->|No| E[Return 404]
    D -->|Yes| F[Reverse Active and save]
    F -->|Commit| G[Log resulting Active value and return ID]
    F -->|Concurrency conflict| H[Roll back and return 409]
```

A successful request applies one reversal. A failed concurrent write returns HTTP 409 if SQL Server detects a deadlock or EF reports a concurrency conflict. Clients can reread the status before deciding whether to retry.

## Menus

Menus are shared navigation items. `MenuClaim` associates a stored claim value and role type with an item. `OrderId` orders siblings. Menu item lookup filters on submitted claim values. Endpoint authorisation uses the shared `Authorization` policy and applies blacklist exclusions independently of menu grouping.

## Subscription Plans and Entitlements

Each plan can have one entitlement. The seeded `FREE` entitlement allows five static QR codes and two dynamic QR codes with advanced analytics disabled. Null limits mean unlimited and zero limits disable creation. The [subscription tables](../database/subscriptions.md) describe the relationships and constraints.

SubscriptionManagement will resolve the entitlement for an organisation's current subscription. QRManager owns the counters and will reserve quota in the same transaction as the QR write. Registration creates the initial subscription and its Organisation’s usage row. Subsequent QR quota reservation remains planned.

## Subscription Lifecycle

The seeded statuses are Trial for evaluation, Active for effective service, PastDue for an unpaid obligation, Cancelled for termination and Expired for a completed term. The diagram describes proposed transitions. Runtime transitions, billing schedules and grace periods remain unimplemented.

```mermaid
stateDiagram-v2
    [*] --> Trial: Trial activation
    [*] --> Active: Activation

    Trial --> Active: Conversion
    Trial --> Expired: Trial expiry

    Active --> PastDue: Payment failure
    PastDue --> Active: Payment recovery
    PastDue --> Cancelled: Termination

    Active --> Cancelled: Immediate cancellation
    Active --> Expired: End of term
```

The timing and processing of scheduled cancellations remain undecided.

## Integration with QRManager

Planned QR runtime operations will use SubscriptionManagement contracts for subscription entitlements. The current modules provide domain mappings and shared application services for account, role and membership administration.

```mermaid
sequenceDiagram
    participant QR as QRManager
    participant SUB as SubscriptionManagement

    QR->>SUB: Resolve current plan entitlement
    SUB-->>QR: Return static and dynamic limits and analytics flag

    Note over QR: Quota enforcement remains in QRManager
```

The module does not manage QR code records or maintain QR usage counters.

## Data Integrity

The mapped SQL Server filtered indexes enforce one active membership per user and organisation and one current subscription per organisation once applied. Assignment validation and transactions preserve role compatibility, final-owner protection and tenant isolation. Future lifecycle writes must validate the transition and append history atomically.

Concurrent plan changes and quota reservations require coordinated validation of the effective entitlement.

## Testing

Shared integration tests cover Owner account registration, tenant isolation, membership constraints, entitlement seeding and the subscription schema upgrade. The module test design adds runtime entitlement enforcement and subscription transitions.

The integration test design covers membership constraints, tenant isolation, persistence and concurrent subscription operations.

## Implementation Status

| Component | Status |
| --- | --- |
| Identity, organisation, permission, menu and subscription mappings | Implemented |
| Owner registration, membership operations and scoped authorisation | Implemented and covered by shared integration tests |
| Initial FREE subscription assignment and zeroed QR usage creation | Implemented |
| Quota enforcement and subscription transitions | Design specified |
| Shared `NexoraDbContext` and SQL Server registration | Implemented |
| Shared menu, role and claim administration, persistence migrations and shared integration tests | Implemented |
| Subscription runtime services and module-specific business tests | Not implemented |
| Scheduled cancellation, reactivation, grace periods and provider-driven transitions | Unspecified |
