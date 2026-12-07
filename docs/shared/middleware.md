# HTTP middleware

## Request pipeline

`Nexora.Models.Middlewares` contains the shared ASP.NET Core implementations for request correlation and response security headers. `Nexora.Api` registers them in `Program.cs` before exception handling, status-code pages, development documentation, HTTPS redirection and authorisation. Swagger UI and OpenAPI remain development-only. The middleware also runs for redirects and for errors returned through the application pipeline. [Application responses](application-responses.md)

```mermaid
flowchart LR
    Request --> Correlation["Correlation ID and logging scope"]
    Correlation --> Headers["Response security headers"]
    Headers --> Exceptions["Exception handling"]
    Exceptions --> StatusPages["Status-code pages"]
    StatusPages --> Docs{"Swagger UI request in Development?"}
    Docs -->|Yes| Swagger["Swagger response"]
    Docs -->|No| Redirect["HTTPS redirection"]
    Redirect --> Authorization["Authorisation"]
    Authorization --> Endpoint["Endpoint"]
```

## Request correlation

`CorrelationIdMiddleware` accepts one `X-Correlation-ID` value of 1–64 ASCII letters, digits, hyphens, underscores or periods. A missing, malformed, repeated or oversized value is replaced with a generated GUID in compact form. Downstream code reads the resolved value from `HttpContext.Items["CorrelationId"]`, and the response returns it as `X-Correlation-ID`.

The middleware tags the active Activity with `app.correlation_id` and places `CorrelationId` in the downstream `ILogger<T>` scope. NLog captures it as `correlationId` in console and rolling file records. The existing `Activity.TraceId` and `HttpContext.TraceIdentifier` retain their original values. [Logging configuration](logging.md)

## Response headers

| Header | Default value or behaviour |
| --- | --- |
| `X-Content-Type-Options` | `nosniff` |
| `Referrer-Policy` | `no-referrer` |
| `X-Frame-Options` | `DENY` |
| `Content-Security-Policy` | Denies framing and object embedding, and restricts base URLs to the same origin. Swagger UI scripts and styles remain outside these directives. |
| `Permissions-Policy` | Disables camera, microphone and browser geolocation. |

`SecurityHeadersMiddleware` supplies defaults as the response starts and preserves header values already set by downstream components. HTTPS redirection remains an ASP.NET Core responsibility. HSTS policy belongs to the TLS deployment boundary, and cross-origin policy remains independent of these headers. Responses generated before the application pipeline, such as transport-level rejections, are outside this middleware's coverage.

## Verification

`Nexora.IntegrationTests/Models/Middlewares` exercises both shared middleware components through the API pipeline. The tests cover identifier validation, redirects, documentation responses, security headers and correlation in the configured NLog file target.
