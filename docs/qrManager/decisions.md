# QRManager Decisions

## Overview

The decisions below specify the architecture and its rationale. The implementation status section records the corresponding repository state.

## QR-001: Static and Dynamic QR Codes

**Decision**

Nexora supports both static and dynamic QR codes.

**Rationale**

Static codes provide direct website access. Dynamic codes support website updates and scan analytics.

## QR-002: Website Management

**Decision**

Updating a static QR website regenerates its image. Updating a dynamic QR website preserves its public QR link.

**Rationale**

Static and dynamic codes encode different URL values.

## QR-003: QR Image Generation

**Decision**

QR images are generated from encoded information, with PNG as the initial format.

**Rationale**

Regeneration avoids unnecessary binary image storage.

## QR-004: Public Identifiers

**Decision**

Dynamic QR codes use stable, unique public codes separate from internal entity identifiers.

**Rationale**

Website changes remain independent of previously generated QR images.

## QR-005: Usage Count Table

**Decision**

`OrganisationQrUsage` maintains static and dynamic QR code counts.

**Rationale**

Maintained counters support efficient subscription quota checks.

QR records remain the source of truth for individual resources.

## QR-006: Transactional Quota Enforcement

**Decision**

QR creation and quota reservation execute within one database transaction.

**Rationale**

Atomic operations prevent quota overruns and inconsistent records under concurrent requests.

## QR-007: Regeneration and Downloads

**Decision**

Regeneration and downloads do not consume additional QR code quota.

**Rationale**

Subscription limits apply to saved QR records rather than generated image copies.

## QR-008: Disable and Delete Behaviour

**Decision**

Disabled QR codes retain their quota allocation. Deleted QR codes release it once.

**Rationale**

Quotas represent saved, non-deleted QR resources.

## QR-009: Public Redirects

**Decision**

Dynamic QR codes use temporary HTTP redirects.

**Rationale**

Temporary redirects support website updates without permanently cached redirect targets.

## QR-010: Scan Analytics

**Decision**

Scan tracking remains separate from QR creation counters.

**Rationale**

Scan activity and subscription quota accounting have different performance and consistency requirements.

## QR-011: Caching

**Decision**

Indexed database lookups precede caching.

**Rationale**

Shared caching introduces additional consistency and invalidation requirements.

Caching is a later optimisation informed by redirect workload.

## Implementation Status

| Component | Status |
| --- | --- |
| QR records, type lookup, usage counters and scan mappings | Implemented |
| Generation, redirects, transactional quota enforcement and reporting | Design specified |
| SQL Server migrations and model verification | Implemented |
| Runtime operations and automated business tests | Planned |
