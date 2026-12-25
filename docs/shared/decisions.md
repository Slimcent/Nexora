# Architectural Decisions

## Overview

The decisions below specify the architecture and its rationale. The implementation status section records the corresponding repository state.

This document records the main architectural decisions for Nexora. Decisions specific to SubscriptionManagement and QRManager are maintained in their respective modules.

## ADR-001: Modular Monolith

**Decision**

Nexora uses a modular monolith architecture with separate SubscriptionManagement and QRManager modules.

**Rationale**

Both modules share application infrastructure and transactional requirements. A modular monolith provides clear business boundaries without the operational complexity of independently deployed services.

## ADR-002: Shared API

**Decision**

Both modules are hosted through `Nexora.Api`.

**Rationale**

A single ASP.NET Core API provides centralised routing, authentication, middleware configuration and dependency injection.

## ADR-003: Shared Database

**Decision**

The data architecture uses one SQL Server database with the shared EF Core context `NexoraDbContext`.

**Rationale**

Shared persistence supports transactions across related data, including QR code creation and usage-count updates, without distributed transaction coordination.

Database access is organised by module to preserve business boundaries.

## ADR-004: Application Layer

**Decision**

Business operations are implemented in application services, accessed through service interfaces.

**Rationale**

This separates HTTP handling, business rules and persistence responsibilities while supporting independent testing.

Application services use dependency injection, asynchronous operations and `CancellationToken` where applicable. Expected business failures are represented through `Result<T>`.

## ADR-005: Repository and Unit of Work

**Decision**

`Repository` provides reusable data access operations. Unit of Work coordinates persistence and transaction boundaries.

**Rationale**

Related database changes require consistent transaction boundaries. Explicit transactions support atomic operations such as QR code creation and quota reservation.

Repository abstractions are limited to meaningful persistence operations rather than duplicating the complete EF Core API.

## ADR-006: Module Dependencies

**Decision**

Business modules communicate through defined contracts.

**Rationale**

SubscriptionManagement owns organisations, permissions, subscriptions and entitlements. QRManager consumes these capabilities without duplicating their business rules.

The shared API configures module dependencies, while Nexora.Data provides persistence implementations.

## ADR-007: Tenant Isolation

**Decision**

Organisations are the tenant boundary.

**Rationale**

Organisation-scoped memberships, permissions and resource ownership prevent users from accessing data belonging to other organisations.

Tenant isolation is enforced through authorisation and tenant-aware persistence operations.

## ADR-008: Entity Identifiers

**Decision**

Application-owned business entities use string GUID identifiers. Suitable lookup entities use database-generated numeric identifiers and stable seed codes. Identity claims retain their inherited integer IDs. Identity user-role, login and token records retain their framework composite keys. Unique business-key indexes protect entitlement pairs and scoped grant combinations independently of their surrogate keys.

**Rationale**

This provides a consistent identifier strategy across modules.

Dynamic QR codes use separate public identifiers, independent of their internal entity IDs.

## ADR-009: Concurrency and Consistency

**Decision**

Database transactions, constraints and atomic updates protect operations involving shared business state.

**Rationale**

Transaction boundaries protect consistency during concurrent QR creation, subscription changes and quota reservations.

Database-level controls provide consistency across multiple application instances.

## ADR-010: Testing Strategy

**Decision**

Unit and integration tests are organised by business module, with shared integration tests covering cross-module behaviour.

**Rationale**

This keeps test ownership aligned with the application structure.

The test design uses xUnit and SQL Server Testcontainers.

## ADR-011: Infrastructure and Scalability

**Decision**

Nexora begins as a single application with database-backed operations.

**Rationale**

The initial requirements do not justify microservices, distributed messaging or shared caching.

Workload and reliability measurements inform caching, background processing and horizontal scaling.

## ADR-012: Documentation Structure

**Decision**

Documentation is separated into architecture, decisions and development records.

**Rationale**

Architecture documents describe system structure and behaviour, decision documents explain technical choices, and development records capture implementation and verification.

Documentation follows the same business boundaries as the source code and tests.

---

## ADR-013: Shared Models Project

**Decision**

`Nexora.Models` holds clean entities, EF Core Fluent API configurations and shared model interfaces. `Entities` and `Configurations` each group files under Identity, SubscriptionManagement, Payments, QRManager, Menus, Auditing and Shared. `Interfaces` holds contracts such as `ITracker` for applicable tracked entities.

Entity declarations use explicit C# types. Fluent API contains mapping configuration, and database lookup tables represent classifications. ADR-008 defines the identifier conventions. Application services and their interfaces remain in their respective modules.

Entity property declarations follow this order.

1. Primary key properties, including all parts of a composite key.
2. Foreign key properties.
3. Other scalar properties.
4. `ITracker` properties ordered as `Active`, `CreatedBy`, `UpdatedBy`, `CreatedAt` and `UpdatedAt`.
5. Reference and collection navigation properties.

For inherited entities, the ordering applies to declarations in the derived class.

Classes use traditional declarations with inheritance clauses on the same line. Constructor declarations, parameters and base constructor calls occupy one line. Entity defaults use property initialisers.

## ADR-014: Audit History

`AuditTrail` stores event metadata and optional before-and-after JSON text. A required `AuditOutcome` classifies each event, and an optional `AuditLocation` stores IP-derived and device location details. Actor and target identifiers are snapshots without business-table foreign keys, so business record deletion preserves event history. Audit relationships use restricted deletes.

`PendingAuditEntry` is an in-memory EF Core helper in `Nexora.Data`. The [auditing mappings](../database/auditing.md) are implemented.

## ADR-015: API permission catalogue

**Decision**

Permission constants use the existing endpoint names. OpenAPI provides a read-only list of registered operation IDs. Versioned reference-data seeding and persisted grants remain separate from endpoint registration.

**Rationale**

An endpoint registration does not determine its role type or grant access. Keeping the catalogue explicit prevents newly registered endpoints from populating permission tables during startup. The former discovery and synchronisation registrations were removed. [API permission codes](application-responses.md#permission-codes-and-scope)

## Implementation Status

| Component | Status |
| --- | --- |
| Modular solution structure, API host, entity mappings and in-memory audit helper | Implemented |
| `NexoraDbContext`, SQL Server registration, automatic tracking and shared persistence tests | Implemented |
| Repository, Unit of Work and explicit transactions | Implemented |
| Audit capture and tenant-aware operations | Design specified |
| SQL Server migrations and shared audit processing | Implemented |
| QR and subscription runtime business tests | Planned |
