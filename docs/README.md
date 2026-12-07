# Nexora Documentation

Nexora’s technical documentation covers system architecture, module behaviour, persistence mappings and architectural decisions.

## System Architecture

| Document | Description |
| --- | --- |
| [Architecture](shared/architecture.md) | System structure, dependencies, persistence, security, testing and deployment |
| [Decisions](shared/decisions.md) | Shared architectural decisions and their rationale |
| [Project Foundation](shared/development/001-project-foundation.md) | Initial solution setup and verification |

## SubscriptionManagement

| Document | Description |
| --- | --- |
| [Architecture](subscriptionManagement/architecture.md) | Organisations, memberships, authorisation, subscriptions and entitlements |
| [Decisions](subscriptionManagement/decisions.md) | Subscription and organisation domain decisions |
| [Domain Design](subscriptionManagement/development/001-domain-design.md) | Initial domain design and implementation status |
| [Identity Foundation](subscriptionManagement/development/002-identity-foundation.md) | Identity entities, role scopes and persistence mappings |
| [Organisations, Permissions and Menus](subscriptionManagement/development/003-organisations-permissions-menus.md) | Tenant, permission and navigation mappings |

## Database

The [database documentation](database/README.md) records configured tables, constraints and migration status.

## QRManager

| Document | Description |
| --- | --- |
| [Architecture](qrManager/architecture.md) | QR generation, redirects, quota enforcement and analytics |
| [Decisions](qrManager/decisions.md) | QR management design decisions |
| [Domain Design](qrManager/development/001-domain-design.md) | Initial domain design and implementation status |

## Documentation Structure

Architecture documents describe system components, relationships and behaviour.

Decision documents record architectural choices and their rationale.

Development records capture milestones, implementation details and verification results.

Architecture and database guides distinguish implemented components from specified designs in their implementation status sections.
