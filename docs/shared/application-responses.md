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
