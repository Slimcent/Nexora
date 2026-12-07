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

Application code composes a mapped EF Core entity query using `GetQueryable`, applies domain-specific filters and calls `query.GetPagedItems(request)`. The extension preserves tracking and includes from the source query. `SearchTerm` has no implicit mapping to entity properties.

A non-blank `OrderBy` value must match a caller-approved sort key. A mapped primary key breaks ties in an approved sort or an existing query order, and provides the default order for an unordered query. The extension supports composed entity queries with filters and includes. Keyless queries and DTO projections are outside that contract.

The extension counts the filtered matches, then applies sorting, `Skip` and `Take` before materialising the page. Both queries receive the caller's cancellation token. Both repository overloads delegate to the extension and preserve their return types.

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
    Caller->>Paging: Pass filtered query and request parameters
    Paging->>DB: Count matching rows
    DB-->>Paging: Total count
    Paging->>DB: Retrieve ordered page window
    DB-->>Paging: Page items
    Paging-->>Caller: PagedList with metadata
```

## Response mapping

The response mapping contract copies `PagedList<TEntity>.MetaData` and maps the page items to DTOs in `PagedResponse<TDto>.Items`, preserving their order. In the reference application this is an AutoMapper collection conversion. Nexora currently supplies the response model and verifies the contract with explicit projection. AutoMapper profiles and API response integration are not implemented.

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
