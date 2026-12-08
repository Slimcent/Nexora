# Seed completion and migration history

`SeedHistory` records successful reference-data operations. `Id` is a database-generated `bigint` primary key. `Code` is a required `varchar(64)`, `Version` is a positive `int`, and `CompletedAt` is UTC `datetime2`. A unique composite index enforces one completion per operation code and version. [Seed execution and concurrency](../../shared/data/seeding.md)

## Schema relationships

`SeedHistory` has no foreign keys. Its code identifies an operation and is independent of the business codes stored in lookup tables. EF records applied schema migrations separately in `__EFMigrationsHistory`. Neither history table has a relationship to the lookup tables. The seed batch reads lookup codes and role-type IDs directly from the related tables shown below.

```mermaid
erDiagram
    SeedHistory {
        bigint Id PK
        varchar(64) Code "Unique with Version"
        int Version "Unique with Code"
        datetime2 CompletedAt
    }
    __EFMigrationsHistory {
        nvarchar(150) MigrationId PK
        nvarchar(32) ProductVersion
    }
    Genders {
        bigint Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        nvarchar(50) Name
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    AspNetUsers {
        varchar(36) Id PK
        bigint GenderId FK
    }
    RoleTypes {
        bigint Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        nvarchar(50) Name UK
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    AspNetRoles {
        varchar(36) Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        bigint RoleTypeId FK
        nvarchar(256) NormalizedName UK
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    PaymentStatuses {
        bigint Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        nvarchar(50) Name UK
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    Payments {
        varchar(36) Id PK
        bigint PaymentStatusId FK
    }
    Genders o|..o{ AspNetUsers : classifies
    RoleTypes ||..o{ AspNetRoles : classifies
    PaymentStatuses ||..o{ Payments : classifies
```

## Completion

A successful seed batch commits all pending lookup changes and completion rows together, including completions for catalogues whose rows were already present. A failed operation rolls back the entire pending batch. Completion rows from earlier committed batches remain intact. A completion records execution of a version. Subsequent startups skip completed versions. The ProtectSystemLookups migration marks existing foundation codes without altering completion history. [System-defined lookup protection](../../shared/data/dbcontext.md#system-defined-lookup-protection)
