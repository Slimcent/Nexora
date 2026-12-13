# Pagination

## Components

| Type | Responsibility |
| --- | --- |
| `RequestParameters` | Base class for domain request models. Defaults to page 1 with 10 items and clamps page size to 1–100. Page numbers below 1 become 1. `OrderBy` and `SearchTerm` are optional. |
| `MetaData` | Reports the requested page, page size, total matches and total pages. `HasPrevious` is true after page 1, and `HasNext` is true when the current page precedes the final page. |
| `PagedList<T>` | List of page items with `MetaData`. The in-memory `ToPagedList` helper preserves enumeration order and counts a streaming source in one pass. |
| `PagedResponse<T>` | Response model with separate `MetaData` and `Items` properties. |

Total counts and page counts use 64-bit integers. Empty results have zero total pages. Offsets are calculated with 64-bit arithmetic and rejected when they exceed the 32-bit range supported by LINQ `Skip`.

## Query composition and execution

Application code filters an EF Core query and calls `GetPagedItems(request, stableKey, orderBy)` from `Nexora.Data.Pagination`. The query can return entities or projected DTOs. The caller supplies a unique stable key and may supply a strongly typed sort. The stable key provides the default order or breaks ties in the supplied sort. Applications validate requested sort names and compose search filters before calling the extension.

The implementation validates the offset, counts the filtered matches and retrieves the ordered page using `Skip` and `Take`. Both SQL queries receive the caller's cancellation token. Repository overloads preserve their return types, use mapped primary-key fields for stable ordering and share the same page-reading implementation.

Count and page retrieval are separate statements. Consistency between them depends on transaction isolation when writes occur concurrently.

```mermaid
flowchart TD
    Request[Application composes and filters entity query] --> Validate[Validate sort key and offset]
    Validate --> Count[Count matching rows]
    Count --> Window[Apply deterministic order and page window]
    Window --> Result[Return items and metadata]
```

```mermaid
sequenceDiagram
    participant Caller as Application
    participant Paging as Pagination extension
    participant DB as Relational provider
    Caller->>Paging: Pass filtered query, request and stable key
    Paging->>DB: Count matching rows
    DB-->>Paging: Total count
    Paging->>DB: Retrieve ordered page window
    DB-->>Paging: Page items
    Paging-->>Caller: PagedList with metadata
```

## Response mapping

AutoMapper maps the page items into `PagedResponse<TDto>.Items` and copies the metadata without changing item order. Profiles reside in `Nexora.Models/Mappings`, including `MenuMappingProfile`, `RolesMappingProfile` and `PagedResponseProfile`. The shared registration calls `AddAutoMapper` once with `typeof(MenuMappingProfile).Assembly`. AutoMapper discovers all profiles and the generic pagination converter through assembly scanning. New profiles in the same assembly require no separate registration. Menu mappings populate claim counts and map `MenuClaim.ClaimValue` to `MenuClaimResponse.Name`.

Offset pagination supports numbered pages and total counts. The existing role cursor endpoint uses a protected continuation token and a keyset comparison. It retains its separate request and response contracts. Menu listings and paged menu claims use offset pagination.

Illustrative `PagedResponse<T>` JSON using camel-case property names.

```json
{
  "metaData": {
    "currentPage": 2,
    "totalPages": 2,
    "pageSize": 10,
    "totalCount": 11,
    "hasPrevious": true,
    "hasNext": false
  },
  "items": [{ "name": "Example organisation" }]
}
```
