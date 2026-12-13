# Subscriptions

## Overview

SubscriptionManagement owns the plan and feature catalogue, entitlements, and organisation subscription state and history. All six models use [shared tracking properties](README.md#shared-tracking-properties). Plan pricing, plan types and billing intervals have no separate mappings in this checkout.

## Tables

Business IDs and their foreign keys use `varchar(36)`. Status IDs use `bigint`.

| Entity and table | Purpose and columns | Keys, indexes and constraints |
| --- | --- | --- |
| `Plan`, `Plans` | Offer with required `Code` (`varchar(128)`), `Name` (`nvarchar(200)`) and optional `Description` (`nvarchar(1000)`). | PK `Id`, unique `Code`. |
| `Feature`, `Features` | Entitlement catalogue with the same code, name and description types as plans. | PK `Id`, unique `Code`. |
| `PlanEntitlement`, `PlanEntitlements` | Feature availability (`Enabled`, `bit`) and optional numeric `Limit` (`bigint`, null for an unbounded or non-numeric entitlement). | Primary key `Id` (`varchar(36)`). A unique index covers `(PlanId, FeatureId)`. Required FKs to plan and feature. `CK_PlanEntitlements_Limit` requires a nonnegative limit when present. |
| `SubscriptionStatus`, `SubscriptionStatuses` | Status lookup with `Name` (`nvarchar(50)`). Seeds Trial, Active, PastDue, Cancelled and Expired. | PK `Id`, unique `Name`. |
| `Subscription`, `Subscriptions` | Organisation's plan and state for a period. `IsCurrent` (`bit`), `StartsAt` and optional `EndsAt` (`datetimeoffset`). | PK `Id`. Required FKs `OrganisationId`, `PlanId` and `SubscriptionStatusId`. Unique filtered index on `OrganisationId` where `IsCurrent = 1`. `CK_Subscriptions_Period` requires the end to follow the start when present. |
| `SubscriptionChange`, `SubscriptionChanges` | Plan and status transition with `EffectiveAt` (`datetimeoffset`) and optional `Reason` (`nvarchar(500)`). | PK `Id`, index on `(SubscriptionId, EffectiveAt)`. Required FKs `SubscriptionId`, `NewPlanId` and `NewStatusId`, optional `PreviousPlanId` and `PreviousStatusId`. |

## Business rules

All foreign keys restrict deletion. Entitlements define plan capabilities independently of authorisation claims. Lifecycle operations validate transitions, record their history and coordinate changes to the current subscription with quota reservation.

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
    Features {
        varchar(36) Id PK
        varchar(128) Code UK
    }
    PlanEntitlements {
        varchar(36) Id PK
        varchar(36) PlanId FK "Part of unique plan and feature pair"
        varchar(36) FeatureId FK "Part of unique plan and feature pair"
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
    SubscriptionChanges {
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
    Plans ||--o{ PlanEntitlements : includes
    Features ||--o{ PlanEntitlements : configured_through
    Subscriptions ||..o{ SubscriptionChanges : records
    Plans o|..o{ SubscriptionChanges : previous_plan
    Plans ||..o{ SubscriptionChanges : new_plan
    SubscriptionStatuses o|..o{ SubscriptionChanges : previous_status
    SubscriptionStatuses ||..o{ SubscriptionChanges : new_status
```

## Flowchart

Workflow for subscription transition.

```mermaid
flowchart TD
    A[Load current subscription and target plan] --> B{Transition allowed?}
    B -->|No| C[Reject transition]
    B -->|Yes| D[Update subscription and append change in one transaction]
    D --> E[Commit new state]
```

## Sequence diagram

Interaction for subscription transition.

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
| Execution flow | Design specified |
| Subscription transitions and entitlement evaluation | Not implemented |

Schema deployment status is recorded in the [database index](README.md#implementation-status).
