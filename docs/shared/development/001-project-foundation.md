# 001 — Project Foundation

**Status:** Project structure created.

## Summary

Established the initial Nexora solution using .NET 10 and a modular monolith architecture.

The solution contains separate SubscriptionManagement and QRManager modules, shared API and data projects, and module-specific test projects.

## Solution Structure

| Area | Projects |
| --- | --- |
| SubscriptionManagement | Application, Interface, Models |
| QRManager | Application, Interface, Models |
| Shared | Nexora.Api, Nexora.Data |
| Tests | Two SubscriptionManagement, two QRManager and one shared integration test project |

The initial solution contained eight source projects and five test projects. The shared Models foundation subsequently replaced both module Models projects with `Nexora.Models`, bringing the current solution to seven source projects and five test projects. See [System Architecture](../architecture.md#3-solution-structure) for the current layout.

## API Foundation

`Nexora.Api` contains the initial ASP.NET Core application configuration, OpenAPI support and Swagger UI configuration.

The default weather-forecast example is still present.

## Architecture

The solution separates business modules while retaining shared application hosting and persistence infrastructure.

The target architecture uses SQL Server, Entity Framework Core, application services, repositories and Unit of Work.

## Verification

The project and solution files were confirmed in the repository.

No build or automated test execution results have been recorded for this milestone.

## Remaining Work

The [Identity foundation](../../subscriptionManagement/development/002-identity-foundation.md) adds Identity entities and their Fluent API mappings. Runtime Identity registration, the shared DbContext, business endpoints and automated tests remain under development.

See [System Architecture](../architecture.md) and [Architectural Decisions](../decisions.md).
