# SubscriptionManagement Decisions

## Overview

The decisions below specify the architecture and its rationale. The implementation status section records the corresponding repository state.

## SUB-001: Organisation-Based Tenancy

**Decision**

Each organisation represents an independent tenant.

**Rationale**

Memberships, subscriptions and resource ownership remain isolated between organisations.

## SUB-002: Membership Model

**Decision**

Users can belong to multiple organisations through organisation-specific memberships.

**Rationale**

A user can hold different roles across organisations without duplicating user accounts.

A user has at most one active membership within the same organisation.

## SUB-003: Organisation Ownership

**Decision**

Every active organisation retains at least one active owner.

**Rationale**

Administrative ownership remains available throughout the organisation's lifecycle.

Ownership changes preserve this invariant.

## SUB-004: Role-Based Authorisation

**Decision**

Organisation roles and permissions determine access to protected operations.

**Rationale**

Access rights remain scoped to memberships rather than global user roles.

Platform administration is treated separately from organisation-level permissions.

`ApplicationRoleClaim` stores permissions on platform and organisation roles. `ApplicationUserClaim` stores direct platform claims. An `OrganisationUserPermission` grant applies through one organisation membership. The permission catalogue classifies operations through `RoleType`. Assignment operations validate scope. The authorisation handler evaluates active grants in the requested tenant.

## SUB-005: Subscription Ownership

**Decision**

Subscriptions belong to organisations.

**Rationale**

Each organisation maintains its own commercial relationship and feature allowances.

The subscription mapping permits at most one current record per organisation and retains previous records.

## SUB-006: Configurable Entitlements

**Decision**

Plans define capabilities through feature entitlements.

**Rationale**

Feature availability and limits remain independent of plan names and consuming modules.

QRManager resolves entitlements through SubscriptionManagement contracts.

## SUB-007: Permission and Entitlement Separation

**Decision**

Permissions and subscription entitlements are evaluated independently.

**Rationale**

A user's permission to perform an operation does not override the organisation's subscription restrictions.

## SUB-008: Subscription Lifecycle

**Decision**

Subscription status and effective dates determine access to subscription-controlled features.

**Rationale**

Trial conversion, cancellation, renewal and payment failures require explicit state transitions.

## SUB-009: Existing Dynamic QR Codes

**Decision**

Subscription restrictions primarily affect management capabilities rather than immediately disabling existing dynamic redirects.

**Rationale**

Businesses may depend on QR codes already distributed or printed.

The final expiry, cancellation and grace-period policies remain part of the subscription lifecycle design.

## SUB-010: Billing Integration

**Decision**

Internal subscription management precedes payment-provider integration.

**Rationale**

Subscription rules and state transitions remain independently testable before introducing external billing events.

## SUB-011: Menu Visibility

Platform and organisation menus have explicit scopes. Menu claims reference the permission catalogue and visibility follows effective permissions in the selected scope. Endpoints enforce authorisation independently.

## Implementation Status

| Component | Status |
| --- | --- |
| Organisation, membership, permission, menu and subscription mappings | Implemented |
| Assignment scope, tenant authorisation and transaction-level owner protection | Design specified |
| Shared `NexoraDbContext` and SQL Server registration | Implemented |
| Migrations and assignment, authorisation and billing services | Not implemented |
