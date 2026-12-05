# 001 — SubscriptionManagement Domain Design

**Status:** Design documented; implementation pending.

## Summary

Defined the initial domain structure for organisation management, memberships, authorisation, subscription plans and entitlements.

## Scope

The design covers:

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

The module projects exist. Domain entities, application services, database mappings and automated business tests remain to be implemented.

See [Architecture](../architecture.md) and [Decisions](../decisions.md).