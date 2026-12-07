# Idempotency

## Overview

The Shared module records tenant- and user-scoped request keys, request fingerprints and limited completion metadata for retries.

## Tables

| Entity and table | Purpose and columns | Keys, indexes and constraints |
| --- | --- | --- |
| `IdempotencyRecord`, `IdempotencyRecords` | Reserves a request key. Required `Operation` (`varchar(64)`), `Key` (`varchar(128)`, `Latin1_General_100_BIN2`), `RequestHash` (`binary(32)`), `CreatedAt` and `ExpiresAt` (`datetimeoffset`). Nullable `CompletedAt` (`datetimeoffset`), `ResponseStatusCode` (`int`) and `ResourceId` (`varchar(36)`, no FK). | PK `Id` (`varchar(36)`). Required `OrganisationId` and `UserId` FKs (`varchar(36)`), both restrict delete. Unique index on `(OrganisationId, UserId, Operation, Key)` and nonunique index on `ExpiresAt`. `CK_IdempotencyRecords_Expiry` requires expiry after creation. `CK_IdempotencyRecords_Completion` requires all result fields to be null while pending, or completion at or after creation with a status code from 100 through 599. |

## Business rules

Each user and organisation can have many records. Request processing reserves the unique key before executing the operation, rejects reuse with a different request hash and commits the operation and completion record together. The service owns result replay and expiry cleanup.

## Entity relationship diagram

```mermaid
erDiagram
    Organisations {
        varchar(36) Id PK
    }
    AspNetUsers {
        varchar(36) Id PK
    }
    IdempotencyRecords {
        varchar(36) Id PK
        varchar(36) OrganisationId FK
        varchar(36) UserId FK
    }
    Organisations ||..o{ IdempotencyRecords : scopes
    AspNetUsers ||..o{ IdempotencyRecords : owns
```

## Flowchart

Duplicate request handling.

```mermaid
flowchart TD
    A[Resolve tenant, user, operation and key] --> B{Key already claimed?}
    B -->|No| C[Claim key and execute operation atomically]
    C --> D[Record completion]
    B -->|Yes| E{Fingerprint matches?}
    E -->|No| F[Reject key reuse]
    E -->|Yes| G[Replay completed result or report pending]
```

## Sequence diagram

Duplicate request handling.

```mermaid
sequenceDiagram
    actor Client
    participant Service as Application service
    participant DB as SQL Server
    Client->>Service: Submit operation with idempotency key
    Service->>DB: Claim key or retrieve existing record
    alt New key
        Service->>DB: Execute writes and record result in same transaction
        Service-->>Client: Return result
    else Existing key and same fingerprint
        Service-->>Client: Replay result or report pending
    else Existing key and different fingerprint
        Service-->>Client: Reject key reuse
    end
```

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and Fluent API mappings | Implemented |
| Execution flow | Design specified |
| Reservation, replay and expiry cleanup services | Not implemented |

Schema deployment status is recorded in the [database index](README.md#implementation-status).
