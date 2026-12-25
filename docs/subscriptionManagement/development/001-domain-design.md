# 001 — SubscriptionManagement Domain Design

## Overview

The SubscriptionManagement domain defines organisations, memberships, authorisation, plans and entitlements.

## Scope

The design covers the following areas.

- Organisation-based tenancy.
- User memberships and organisation ownership.
- Roles and permissions.
- Subscription plans and lifecycle.
- Configurable feature entitlements.
- Subscription history.
- Integration contracts for QRManager.

## Domain Relationships

Users belong to organisations through memberships. Each organisation maintains its own subscription, while plans define the features and limits available to that organisation.

Permissions control user access independently of subscription entitlements.

QRManager consumes entitlement decisions and manages its own resource counts.

## Data Integrity

The design includes membership uniqueness, organisation ownership, current subscription consistency and tenant isolation.

## Implementation Status

**Implemented** — Identity, organisation, membership, permission, plan and subscription entities and mappings.

**Design specified** — tenant authorisation, lifecycle operations and entitlement evaluation.

**Milestone scope** � This entry records the initial implementation. The [module architecture](../architecture.md#implementation-status) records the current status.

[SubscriptionManagement architecture](../architecture.md) · [SubscriptionManagement decisions](../decisions.md)
