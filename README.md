# Nexora

Nexora is a SaaS application that allows businesses to create, manage and track QR codes. It supports both static and dynamic QR codes, giving users the flexibility to generate simple QR codes or manage codes whose linked websites can be changed without generating new ones.

The application is designed for businesses that use QR codes for digital menus, marketing campaigns, product information and other purposes. Organisations can manage their QR codes, invite team members and access features based on their subscription plans.

The project is currently under development.

## Implementation status

The shared API implements Identity-backed Staff account creation, Organisation account and Owner membership creation, menu administration, scoped role and claim management, and queued account emails. Registration also creates the Organisation’s current FREE subscription and zeroed QR usage counters. Billing and subscription lifecycle operations remain planned.

QRManager currently provides the QR, scan and usage-counter schema. Static and dynamic QR generation, website redirects, quota enforcement and analytics are planned runtime capabilities.

## Architecture

Nexora is a .NET 10 modular monolith with one ASP.NET Core API and SQL Server database. `Nexora.Models` defines shared entities, mappings and contracts. `Nexora.Data` implements EF Core persistence, repositories, auditing and Unit of Work. `Shared.Application` contains cross-module services and their interfaces. The QRManager and SubscriptionManagement projects retain separate application and interface boundaries. The infrastructure projects provide HybridCache and Hangfire.

See the [documentation index](docs/README.md), [system architecture](docs/shared/architecture.md) and [database guide](docs/database/README.md).

## Development

Use the API's Development `.env` pattern and the sample at `src/Shared/Nexora.Api/.env.example`. SQL Server LocalDB can host the development database and isolated integration test databases. Use `NEXORA_SQLSERVER_TEST_CONNECTION` for the SQL Server test connection. Follow the [migration and data setup guide](docs/shared/data/migrations.md) before upgrading an existing database.

```powershell
dotnet build Nexora.slnx -c Release
dotnet test Nexora.slnx -c Release --no-build
```

## License

This project is licensed under the [MIT License](LICENSE.txt).
