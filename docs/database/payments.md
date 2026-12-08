# Payments

## Overview

Payments records invoices issued for subscriptions and the payment attempts against them. All four models use [shared tracking properties](README.md#shared-tracking-properties). Provider identifiers are stored on payments. Invoice items, payment methods, provider catalogues and refunds have no separate mappings in this checkout.

## Tables

Business IDs and their foreign keys use `varchar(36)`. Status IDs use `bigint`.

| Entity and table | Purpose and columns | Keys, indexes and constraints |
| --- | --- | --- |
| `Invoice`, `Invoices` | Billing record with `Number` (`varchar(64)`), `Amount` (`decimal(19,4)`), `CurrencyCode` (`char(3)`), `IssuedAt` and optional `DueAt` (`datetimeoffset`). | PK `Id`. Required FKs `SubscriptionId` and `InvoiceStatusId`. Unique number. `CK_Invoices_Amount` requires a nonnegative amount. `CK_Invoices_DueAt` requires any due date to be on or after issue. |
| `Payment`, `Payments` | Attempt against an invoice. Amount and currency use the invoice column types. `Provider` (`varchar(64)`), optional `ProviderReference` (`varchar(128)`), `AttemptedAt` and optional `CompletedAt` (`datetimeoffset`). | PK `Id`. Required FKs `InvoiceId` and `PaymentStatusId`. Filtered unique index on `(Provider, ProviderReference)` where a reference exists. `CK_Payments_Amount` requires a positive amount. `CK_Payments_CompletedAt` requires any completion time to be on or after the attempt. |
| `InvoiceStatus`, `InvoiceStatuses` | Status lookup with `Name` (`nvarchar(50)`). Seeds Open, Paid and Void. | PK `Id`, unique `Name`. |
| `PaymentStatus`, `PaymentStatuses` | Status lookup with `Name` (`nvarchar(50)`). Seeds Pending, Succeeded and Failed. | PK `Id`, unique `Name`. |

## Business rules

All foreign keys restrict deletion. A subscription can have multiple invoices. Each payment attempt references an existing invoice, and an invoice can have multiple attempts. Payment processing validates invoice and attempt amounts and currency, and reconciles invoice status against successful attempts.

## Entity relationship diagram

```mermaid
erDiagram
    Subscriptions {
        varchar(36) Id PK
    }
    Invoices {
        varchar(36) Id PK
        varchar(36) SubscriptionId FK
        bigint InvoiceStatusId FK
        varchar(64) Number UK
    }
    InvoiceStatuses {
        bigint Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    Payments {
        varchar(36) Id PK
        varchar(36) InvoiceId FK
        bigint PaymentStatusId FK
    }
    PaymentStatuses {
        bigint Id PK
        varchar(64) Code UK
        bit IsSystemDefined
        bit Active
        varchar(36) CreatedBy
        varchar(36) UpdatedBy
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    Subscriptions ||..o{ Invoices : billed_through
    InvoiceStatuses ||..o{ Invoices : classifies
    Invoices ||..o{ Payments : receives
    PaymentStatuses ||..o{ Payments : classifies
```

## Flowchart

Workflow for invoice and payment attempt.

```mermaid
flowchart TD
    A[Issue invoice for subscription] --> B[Create pending payment attempt]
    B --> C[Process payment]
    C --> D{Payment confirmed?}
    D -->|Yes| E[Record success and reconcile invoice]
    D -->|No| F[Record failed attempt]
```

## Sequence diagram

Interaction for invoice and payment attempt.

```mermaid
sequenceDiagram
    participant Billing as Billing service
    participant Provider as Payment provider
    participant DB as SQL Server
    Billing->>DB: Create invoice
    DB-->>Billing: Return invoice ID
    Billing->>DB: Record pending attempt for invoice
    Billing->>Provider: Submit payment attempt
    Provider-->>Billing: Return outcome and reference
    Billing->>DB: Record outcome and reconcile invoice
```

## Implementation status

| Component | Status |
| --- | --- |
| Entity definitions and Fluent API mappings | Implemented |
| Execution flow | Design specified |
| Payment execution, provider integration and reconciliation | Not implemented |

Schema deployment status is recorded in the [database index](README.md#implementation-status).
