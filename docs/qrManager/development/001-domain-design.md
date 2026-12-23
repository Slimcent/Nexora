# 001 — QRManager Domain Design

## Overview

The QRManager domain defines static and dynamic QR codes, website management, public redirects and quota enforcement.

## Scope

The design covers the following areas.

- Organisation-owned QR records.
- Static and dynamic QR code types.
- Website validation and updates.
- Static QR regeneration.
- Unique public codes for dynamic redirects.
- Organisation-level QR usage counters.
- Transactional quota enforcement.
- Scan tracking and analytics boundaries.

## Domain Behaviour

Static QR codes encode website URLs directly. Website changes require image regeneration.

Dynamic QR codes encode managed links. Their public identifiers remain stable when the linked website changes.

Saved, non-deleted QR records count towards subscription limits. QR creation and count updates share a database transaction.

## Data Integrity

The design includes unique public identifiers, non-negative usage counts, atomic quota reservations and organisation ownership validation.

## Implementation Status

**Implemented** — QR entities and Fluent API mappings.

**Design specified** — generation, redirects, scan reporting and atomic quota updates.

**Milestone scope** � This entry records the initial implementation. The [module architecture](../architecture.md#implementation-status) records the current status.

[QRManager architecture](../architecture.md) · [QRManager decisions](../decisions.md)
