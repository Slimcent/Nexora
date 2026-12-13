# Application responses and exception handling

## Application results

`Result<T>` in `Nexora.Models.Results` carries a value or a business failure independently of HTTP. `ResultStatus` identifies the outcome and `IsSuccess` identifies successful, created and no-content results. `FromFailure` propagates a failure's status, message and field errors across result types and rejects successful results.

## HTTP responses

`ResultActionResultExtensions` in `Nexora.Api` converts application results into MVC action results. Responses with data use `SuccessResponse<T>` with `success` and `data` JSON properties. An existing success envelope is reused. For paginated results, `data` contains the existing `items` and `metaData` properties.

| Result status | HTTP status | Response |
| --- | --- | --- |
| `Success` | 200 OK | Success envelope |
| `Created` | 201 Created | Success envelope and a `Location` header when a URI is supplied |
| `NoContent` | 204 No Content | Empty body |
| `ValidationError` | 400 Bad Request | `ValidationProblemDetails` with field errors when supplied, otherwise `ProblemDetails` |
| `Unauthorized` | 401 Unauthorized | `ProblemDetails` |
| `Forbidden` | 403 Forbidden | `ProblemDetails` |
| `NotFound` | 404 Not Found | `ProblemDetails` |
| `Conflict` | 409 Conflict | `ProblemDetails` |

Error documents use `application/problem+json` and include `type`, `title`, `status`, `detail` and `instance`. The instance is the request path with the query string omitted. The `traceId` extension uses the current W3C Activity trace ID and falls back to `HttpContext.TraceIdentifier`. The `correlationId` extension uses the value resolved by `CorrelationIdMiddleware` and returned in `X-Correlation-ID`. Application failure messages and field errors are public response content.

## Exception handling

`GlobalExceptionHandler` translates exceptions raised before the response starts. Exception mappings use fixed public messages.

| Exception | HTTP status |
| --- | --- |
| `BadHttpRequestException` with status 400 | 400 Bad Request |
| `InvalidCredentialsException` | 401 Unauthorized |
| `ForbiddenException` | 403 Forbidden |
| `NotFoundException` | 404 Not Found |
| `ConflictException` | 409 Conflict |
| Unmapped exception | 500 Internal Server Error |

Unexpected errors return a generic detail. The handler records the exception type and request identifiers in one structured `ILogger<GlobalExceptionHandler>` event through NLog. The event excludes the raw exception, request body, SQL, credentials and stack trace. ASP.NET Core suppresses duplicate exception-handler diagnostics for handled exceptions. Request cancellation terminates processing without a problem body. Once a response starts, ASP.NET Core retains responsibility for terminating a failed response.

Status-code pages supply problem documents for otherwise empty application error responses. Existing response bodies remain intact.

```mermaid
flowchart TD
    Request --> Correlation["Correlation and security headers"]
    Correlation --> Handler["Exception handler"]
    Handler --> StatusPages["Status-code pages"]
    StatusPages --> Endpoint["HTTP pipeline and endpoint"]
    Endpoint -->|Application result| Conversion["Result conversion"]
    Endpoint -->|Empty error status| StatusProblem["Status-code problem document"]
    Endpoint -->|Exception| ExceptionProblem["Exception problem document"]
    Conversion --> Response["HTTP response"]
    StatusProblem --> Response
    ExceptionProblem --> Response
```

```mermaid
sequenceDiagram
    participant Client
    participant Correlation as Correlation middleware
    participant Handler as Exception handler
    participant Endpoint
    participant Log as NLog
    Client->>Correlation: HTTP request
    Correlation->>Handler: Request with correlation scope
    Handler->>Endpoint: Execute downstream pipeline
    Endpoint-->>Handler: Unexpected exception
    Handler->>Log: Record exception type and request identifiers
    Handler-->>Client: 500 ProblemDetails with correlation header
```


## Controller request validation

`AddNexoraApi` registers `ValidationFilter` globally for MVC controllers. The filter resolves the validator registered for each bound request DTO and runs it asynchronously with `HttpContext.RequestAborted`. Invalid arguments short-circuit action execution and return HTTP 400 `ValidationProblemDetails` directly. The filter uses `HttpContext.TraceIdentifier`. MVC handles malformed request bodies through its model-state validation.

Role listings, role operations and bulk claim edits have DTO validators. Direct application-service calls bypass the HTTP filter. Single and bulk role creation, updates, status toggles and deletion are implemented in Shared.Application. Platform role assignment is implemented through `AddUserToRole` and `AddUsersToRole`. Claim retrieval is implemented in Shared.Application. Additive role claim updates are implemented in Shared.Application.

### Menu-based user claim payload

`UpdateUserClaimsRequest` contains `userId` and `menus`. Each menu contains `menuId` and a complete `claims` collection. Each claim contains `claim` and an explicit `blackListed` boolean. The grouped user claim response uses the same flag and includes the menu display name. Role menu responses return the permission codes for each menu.

### Claim retrieval

`GetRoleClaims` returns assigned claims grouped under active menus. It matches active menu associations by claim value and role type. Platform grants come from Identity role claims and respect their optional menu scope. Organisation grants require an active organisation and match the specified organisation and role. The unfiltered claim catalogue returns claim values grouped under active menus.

`GetUserClaims` accepts a user ID, role type ID and an organisation ID for Organisation requests. It returns distinct active direct permission values from Identity user claims or the selected active organisation membership.

### Role claim updates

`UpdateRoleClaims` accepts a role ID, its role type ID, the organisation ID for an Organisation role, and menu IDs with claim values. Repeated selections are consolidated. The operation adds missing assignments and reactivates inactive scoped assignments. Existing grants omitted from the request remain in place. An active global Platform claim satisfies the same claim selected under any menu. An inactive global claim remains inactive when a menu grant is requested.

The service validates menu associations and, for Organisation roles, resolves the selected values to active permissions. It persists changes in one serializable transaction. Concurrent requests that encounter a database conflict can be retried with the same payload. Organisation grants retain the database uniqueness constraint on organisation, role and permission.

### Role creation

`CreateRoleRequest` requires `Name`, `Code` and a positive `RoleTypeId`. The name is limited to 256 characters. The code accepts letters, digits and underscores up to 64 characters. An optional `Description` accepts up to 500 characters. The API validation filter applies the registered FluentValidation rules when a controller binds the DTO.

Single and bulk creation and updates share request normalisation. The service trims the display name, trims and uppercases the role code, and uses ASP.NET Core Identity to normalise the name for duplicate checks.

`CreateRole` requires an active role type and rejects reserved foundation names and codes, including Customer. Identity normalises the name and persists a custom role. Unique indexes on `NormalizedName` and `Code` prevent concurrent duplicates. A duplicate yields a conflict, and an unavailable role type or Identity validation failure yields a validation result.

`CreateRoles` accepts a `CreateRolesRequest` with a non-empty `Roles` list of `CreateRoleRequest` items. The validation filter applies the existing rules to each item.

The service reads existing role names and codes in one query. It uses Identity name normalisation and case-insensitive comparison to skip reserved roles, including Customer, and existing names or codes. It keeps the first eligible item when subsequent items repeat its name or code. A second query loads the role types for eligible items only. An unknown role type returns a validation error with its ID. An inactive role type returns a validation error with its name and code. Validation completes before any roles are written.

`AddRangeAsync` stages and saves the eligible roles in one operation within a Unit of Work transaction. A failed write rolls back the batch. A concurrent unique-index violation returns a conflict. After commit, the service invalidates the role cache tag once.

`CreateRolesResponse` contains `Created` (`RoleResponse` items), `Skipped` (submitted names and reasons), `CreatedCount` and `SkippedCount`. Both collections preserve request order. An entirely skipped batch returns success with zero created roles and preserves the cache.

Successful creation returns a `RoleResponse` containing the role ID, name, code, description, role-type ID and code, active status and system-defined flag. The service invalidates the role cache tag after persistence. Failed creation leaves that cache intact.

### Role updates

`UpdateRoleRequest` identifies an existing role by `RoleId` and supplies its name, code, description and role-type ID. The service preserves the role ID, active status, system-defined flag and creation metadata. AutoMapper applies the editable fields. Identity maintains the normalised name and concurrency stamp for a single update.

System-defined roles and reserved names and codes are protected. A role-type change requires an active destination type and a role without user assignments, organisation memberships or role claims. Single updates return a validation, forbidden, conflict or not-found result as appropriate. A successful update returns `RoleResponse` and invalidates the role cache tag.

`UpdateRolesRequest` contains a non-empty list of `UpdateRoleRequest` items. The API filter validates each item. The service processes the first occurrence of each role ID and reports repeated IDs, missing roles, conflicts, protected roles and invalid role-type changes in `Skipped`. Names and codes held by other roles at the start of the batch remain reserved throughout the batch. The response includes `Updated`, `Skipped`, `UpdatedCount` and `SkippedCount`.

The bulk path uses one repository range save in a serializable Unit of Work transaction. It normalises names through Identity and advances the concurrency stamp on each updated role. A failed write rolls back the batch. Cache invalidation follows a successful commit. An entirely skipped batch returns success and preserves the cache.

### Role deletion

`DeleteRole` accepts a `RoleIdRequest` and returns `true` after hard deletion through Identity. A missing role returns a not-found result. System-defined and reserved roles are protected. Roles with user assignments, organisation memberships or role claims cannot be deleted. These records remain intact.

`DeleteRolesRequest` contains a non-empty list of GUIDs. `DeleteRoles` reports missing, repeated, protected and referenced roles in `Skipped` with the submitted ID and reason. It returns `DeletedRoleIds`, `DeletedCount` and `SkippedCount`. An entirely skipped batch returns success with zero deletions.

Both paths hold the dependency checks and deletion in a serializable transaction to prevent a concurrent assignment or claim from being removed by a cascading foreign key. Bulk deletion uses one repository range save. A persistence conflict rolls back the eligible batch. The service invalidates the role cache once after a successful commit that deletes roles.

### Role status toggles

`ToggleRole` accepts a `RoleIdRequest`. `ToggleRoles` accepts a non-empty list of GUIDs. Each accepted role reverses its stored `Active` value. The single operation returns the new `Active` value as a Boolean. The bulk response includes each toggled role and its new status. Repeating the operation in a separate request reverses that status again.

System-defined and reserved roles are protected. Activation conflicts with an inactive role type. A single toggle returns a conflict, and a bulk toggle reports the role as skipped. Deactivation is blocked by an active assignment to an active user or by an active organisation membership. Role claims alone do not block deactivation.

Bulk toggles apply each role ID at most once and return `Toggled`, `Skipped`, `ToggledCount` and `SkippedCount`. Skipped entries include the submitted ID and reason. Both paths use a serializable transaction to protect the checks and write. The bulk path saves once through the repository. Cache invalidation follows a successful commit that toggles roles. An entirely skipped batch preserves the cache.

### User role assignment

`AddUserToRole` accepts a user ID and a role ID for internal assignment through Identity. Existing assignments return success. A new assignment requires an active role and role type.

`AddUsersToRole` takes one role ID and a non-empty list of user IDs. It loads the role and type, requested user IDs and existing assignments in three queries. It reports newly added users, existing assignments and skipped IDs with reasons. The repository saves new Identity join records in one call through the tracked and audited context. The bulk path changes the join records without running Identity user-update validation or rewriting user concurrency stamps. A write conflict returns a failure result for the caller to roll back.

The role type routes Platform assignments to Identity and Organisation assignments to the membership identified by the supplied organisation ID. Organisation writes preserve the membership ID and its direct grants. Assignment methods join any active caller transaction. The service starts a serializable transaction for Owner demotions and mixed insert/update batches when the caller has no transaction. A caller-owned transaction must be serializable for Owner demotion. Single-write assignments use the existing persistence pipeline. The caller owns transaction completion and post-commit cache invalidation.

`RemoveUserFromRole` replaces an existing assignment within its role type. For Organisation roles, it changes the role ID on the active membership and protects the last active Owner. For Platform roles, it uses Identity. A request for the same assigned role or for a replacement already in place returns success. The service removes the previous assignment before adding any missing active replacement. Both Identity writes share a serializable transaction and commit together. An Identity failure leaves the original assignment intact.

`RemoveUsersFromRole` replaces one role with another for a list of users. It reports updated IDs and skips missing or repeated users and users without the previous assignment. It preserves any existing replacement assignment. Platform bulk saves remove old assignments before inserting missing replacements. Organisation bulk saves update existing memberships and reject changes that would leave the organisation without an active Owner. Both use a serializable transaction. A failed insert rolls back the removals.

## Role and claim administration API

The roles and claims endpoints are accessible without authentication pending the application-wide authorisation implementation. Role protection, role-type validation and organisation scoping remain part of the service.

The named routes supply the OpenAPI operation IDs. Nexora uses the Online Voting System documentation attribute, registry, response models and Swashbuckle operation filter. Documentation keys such as Role.CreateRole identify definitions independently of the stable named routes. The route-name catalogue reads the generated `v1` document in-process. Route-name retrieval leaves the permission catalogue unchanged.

| HTTP method | Route | Operation ID |
| --- | --- | --- |
| POST | `/api/roles/create-role` | `create-role` |
| POST | `/api/roles/create-roles` | `create-roles` |
| PUT | `/api/roles/update-role` | `update-role` |
| PUT | `/api/roles/update-roles` | `update-roles` |
| DELETE | `/api/roles/delete-role` | `delete-role` |
| DELETE | `/api/roles/delete-roles` | `delete-roles` |
| PATCH | `/api/roles/toggle-role` | `toggle-role` |
| PATCH | `/api/roles/toggle-roles` | `toggle-roles` |
| POST | `/api/roles/add-user-to-role` | `add-user-to-role` |
| POST | `/api/roles/add-users-to-role` | `add-users-to-role` |
| PUT | `/api/roles/remove-user-from-role` | `remove-user-from-role` |
| PUT | `/api/roles/remove-users-from-role` | `remove-users-from-role` |
| GET | `/api/roles/get-role-by-user-id` | `get-role-by-user-id` |
| GET | `/api/roles/get-user-roles` | `get-user-roles` |
| GET | `/api/roles/all-roles` | `all-roles` |
| GET | `/api/roles/get-roles-page` | `get-roles-page` |
| GET | `/api/claims/get-role-claims` | `get-role-claims` |
| PATCH | `/api/claims/update-role-claims` | `update-role-claims` |
| GET | `/api/claims/get-user-claims` | `get-user-claims` |
| GET | `/api/claims/get-all-user-claims` | `get-all-user-claims` |
| PUT | `/api/claims/replace-user-claims` | `replace-user-claims` |
| PATCH | `/api/claims/add-user-claims` | `add-user-claims` |
| GET | `/api/claims/get-all-claims` | `get-all-claims` |
| GET | `/api/claims/get-all-permissions` | `get-all-permissions` |
| GET | `/api/claims/get-route-names` | `get-route-names` |

### Cursor-based role listing

`GET /api/roles/get-roles-page` accepts `cursor`, `pageSize`, `orderBy`, `descending`, `searchTerm`, `active` and `roleTypeId`. Ordering supports Name and Code with the role ID as the final sort key. The response includes `items`, `nextCursor` and `hasNextPage`. Clients submit the returned cursor with the same filters and order to continue. The cursor is protected by ASP.NET Core Data Protection. Deployments with multiple API instances need a shared key ring for continuity.

The existing page-number service contract remains available to internal callers. The unique role Code index supports code sorting. The Identity role name index covers NormalizedName. For high-volume display-name paging, an index on Name and Id can be evaluated against the common filter combinations. Route names, permissions and the menu claim catalogue return complete lists.

### User claim writes

The PUT operation replaces direct assignments and reconciles the user's menu blacklist against inherited role grants. The PATCH operation adds or reactivates selected direct assignments and retains omitted grants. Both use a serializable transaction. Organisation blacklist uniqueness includes the organisation ID. Platform blacklist entries have a null organisation ID.
