# Subscriptions

## Overview

SubscriptionManagement owns plans, entitlements, and organisation subscription state and history. All five models use [shared tracking properties](README.md#shared-tracking-properties). Plan pricing, plan types and billing intervals have no separate mappings in this checkout.

Versioned [reference-data seeding](../shared/data/seeding.md) creates `FREE` and its entitlement when absent. Free allows five static QR codes and two dynamic QR codes. Advanced analytics is disabled. A null count means unlimited, zero means unavailable, and a positive count is the maximum. Organisation registration creates one current Active subscription for `FREE`, with a UTC start time and no end date. The subscription and zeroed QR usage counters commit with the account, Organisation and Owner membership. Registration requires the active seeded plan, the approved active entitlement and the active `ACTIVE` status. The initial assignment creates neither a billing record nor a subscription history event. Quota enforcement remains planned.

## Tables

Business IDs and their foreign keys use `varchar(36)`. Status IDs use `bigint`.

| Entity and table | Purpose and columns | Keys, indexes and constraints |
| --- | --- | --- |
| `Plan`, `Plans` | Offer with required `Code` (`varchar(128)`), `Name` (`nvarchar(200)`) and optional `Description` (`nvarchar(1000)`). | PK `Id`, unique `Code`. |
| `PlanEntitlement`, `PlanEntitlements` | `MaxStaticQrCodes` and `MaxDynamicQrCodes` are nullable `bigint`. `AdvancedAnalyticsEnabled` is required `bit`. | PK `Id`. Required unique FK `PlanId` allows zero or one entitlement per plan. Separate check constraints require nonnegative limits. |
| `SubscriptionStatus`, `SubscriptionStatuses` | Status lookup with `Name` (`nvarchar(50)`). Seeds Trial, Active, PastDue, Cancelled and Expired. | PK `Id`, unique `Name` and `Code`. |
| `Subscription`, `Subscriptions` | Organisation's plan and state for a period. `IsCurrent` (`bit`), `StartsAt` and optional `EndsAt` (`datetimeoffset`). | PK `Id`. Required FKs `OrganisationId`, `PlanId` and `SubscriptionStatusId`. Unique filtered index on `OrganisationId` where `IsCurrent = 1`. `CK_Subscriptions_Period` requires the end to follow the start when present. |
| `SubscriptionHistory`, `SubscriptionHistories` | Plan and status transition with `EffectiveAt` (`datetimeoffset`) and optional `Reason` (`nvarchar(500)`). | PK `Id`, index on `(SubscriptionId, EffectiveAt)`. Required FKs `SubscriptionId`, `NewPlanId` and `NewStatusId`, optional `PreviousPlanId` and `PreviousStatusId`. |

## Business rules

All foreign keys restrict deletion. Entitlements define plan capabilities independently of authorisation claims. Plan and entitlement writes retain shared tracking and auditing. Future lifecycle operations will validate transitions, append history entries and coordinate subscription changes with quota reservations.

## Entity relationship diagram

```mermaid
erDiagram
    Organisations {
        varchar(36) Id PK
    }
    Plans {
        varchar(36) Id PK
        varchar(128) Code UK
    }
    PlanEntitlements {
        varchar(36) Id PK
        varchar(36) PlanId FK, UK
        bigint MaxStaticQrCodes "Optional"
        bigint MaxDynamicQrCodes "Optional"
        bit AdvancedAnalyticsEnabled
    }
    SubscriptionStatuses {
        bigint Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    Subscriptions {
        varchar(36) Id PK
        varchar(36) OrganisationId FK
        varchar(36) PlanId FK
        bigint SubscriptionStatusId FK
    }
    SubscriptionHistories {
        varchar(36) Id PK
        varchar(36) SubscriptionId FK
        varchar(36) PreviousPlanId FK
        varchar(36) NewPlanId FK
        bigint PreviousStatusId FK
        bigint NewStatusId FK
    }
    Organisations ||..o{ Subscriptions : owns
    Plans ||..o{ Subscriptions : defines
    SubscriptionStatuses ||..o{ Subscriptions : classifies
    Plans ||..o| PlanEntitlements : includes
    Subscriptions ||..o{ SubscriptionHistories : records
    Plans o|..o{ SubscriptionHistories : previous_plan
    Plans ||..o{ SubscriptionHistories : new_plan
    SubscriptionStatuses o|..o{ SubscriptionHistories : previous_status
    SubscriptionStatuses ||..o{ SubscriptionHistories : new_status
```

## Flowchart

Planned workflow for a subscription transition.

```mermaid
flowchart TD
    A[Load current subscription and target plan] --> B{Transition allowed?}
    B -->|No| C[Reject transition]
    B -->|Yes| D[Update subscription and append change in one transaction]
    D --> E[Commit new state]
```

## Sequence diagram

Planned interaction for a subscription transition.

```mermaid
sequenceDiagram
    actor Admin
    participant Service as Subscription service
    participant DB as SQL Server
    Admin->>Service: Request subscription transition
    Service->>DB: Read current subscription, plan and entitlements
    DB-->>Service: Return current state and target rules
    alt Transition allowed
        Service->>DB: Update subscription and append history atomically
        DB-->>Service: Commit transition
        Service-->>Admin: Confirm result
    else Transition invalid
        Service-->>Admin: Reject transition
    end
```

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and Fluent API mappings | Implemented |
| SQL Server schema upgrade and FREE entitlement seeding | Implemented |
| Execution flow | Design specified |
| Subscription transitions and entitlement evaluation | Not implemented |

Schema deployment status is recorded in the [database index](README.md#implementation-status).
