# SubscriptionManagement Decisions

## SUB-001: Organisation-Based Tenancy

**Decision:** Each organisation represents an independent tenant.

**Rationale:** Memberships, subscriptions and resource ownership remain isolated between organisations.

## SUB-002: Membership Model

**Decision:** Users can belong to multiple organisations through organisation-specific memberships.

**Rationale:** A user can hold different roles across organisations without duplicating user accounts.

A user has at most one active membership within the same organisation.

## SUB-003: Organisation Ownership

**Decision:** Every active organisation retains at least one active owner.

**Rationale:** Administrative ownership remains available throughout the organisation's lifecycle.

Ownership changes preserve this invariant.

## SUB-004: Role-Based Authorisation

**Decision:** Organisation roles and permissions determine access to protected operations.

**Rationale:** Access rights remain scoped to memberships rather than global user roles.

Platform administration is treated separately from organisation-level permissions.

## SUB-005: Subscription Ownership

**Decision:** Subscriptions belong to organisations.

**Rationale:** Each organisation maintains its own commercial relationship and feature allowances.

One subscription is considered current at a time, with previous records retained.

## SUB-006: Configurable Entitlements

**Decision:** Plans define capabilities through feature entitlements.

**Rationale:** Feature availability and limits remain independent of plan names and consuming modules.

QRManager resolves entitlements through SubscriptionManagement contracts.

## SUB-007: Permission and Entitlement Separation

**Decision:** Permissions and subscription entitlements are evaluated independently.

**Rationale:** A user's permission to perform an operation does not override the organisation's subscription restrictions.

## SUB-008: Subscription Lifecycle

**Decision:** Subscription status and effective dates determine access to subscription-controlled features.

**Rationale:** Trial conversion, cancellation, renewal and payment failures require explicit state transitions.

## SUB-009: Existing Dynamic QR Codes

**Decision:** Subscription restrictions primarily affect management capabilities rather than immediately disabling existing dynamic redirects.

**Rationale:** Businesses may depend on QR codes already distributed or printed.

The final expiry, cancellation and grace-period policies remain part of the subscription lifecycle design.

## SUB-010: Billing Integration

**Decision:** Internal subscription management precedes payment-provider integration.

**Rationale:** Subscription rules and state transitions remain independently testable before introducing external billing events.

## Implementation Status

These decisions define the target domain design. The corresponding entities, services and database constraints have not yet been implemented.