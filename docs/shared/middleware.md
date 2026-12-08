# HTTP middleware

## Request pipeline

`Nexora.Models.Middlewares` contains the shared ASP.NET Core implementations for request correlation and response security headers. `Nexora.Api` configures them in `ApplicationBuilderExtensions` before exception handling, status-code pages, development documentation, HTTPS redirection and authorisation. Swagger UI and OpenAPI remain development-only. The middleware also runs for redirects and for errors returned through the application pipeline. [Application responses](application-responses.md)

```mermaid
flowchart LR
    Request --> Forwarding["Forwarded client IP from configured proxies"]
    Forwarding --> Correlation["Correlation ID and logging scope"]
    Correlation --> Headers["Response security headers"]
    Headers --> Exceptions["Exception handling"]
    Exceptions --> StatusPages["Status-code pages"]
    StatusPages --> Docs{"Swagger UI request in Development?"}
    Docs -->|Yes| Swagger["Swagger response"]
    Docs -->|No| Redirect["HTTPS redirection"]
    Redirect --> Authorization["Authorisation"]
    Authorization --> Geolocation["IP geolocation when configured"]
    Geolocation --> Endpoint["Endpoint"]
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

## IP geolocation

`IpGeolocationMiddleware` resolves IP location for POST, PUT, PATCH and DELETE requests whose path starts with the `/api` segment. It reads `HttpContext.Connection.RemoteIpAddress` and converts IPv4-mapped IPv6 addresses before classification. Missing addresses and private, shared, loopback, link-local, multicast, documentation, benchmarking and other reserved addresses bypass the lookup. IPv6 lookups require global unicast addresses outside excluded special-purpose blocks. [IANA IPv4 special-purpose registry](https://www.iana.org/assignments/iana-ipv4-special-registry) · [IANA IPv6 special-purpose registry](https://www.iana.org/assignments/iana-ipv6-special-registry)

The API processes one `X-Forwarded-For` entry when the immediate connection peer matches an address in `ForwardedHeaders:KnownProxies`. This processing is disabled when the list is empty. The geolocation middleware uses the resulting connection address. Its operation does not require access to forwarding headers.

`Shared.Application` implements `IIpGeolocationService`, whose contract and response DTO are in `Nexora.Models`. The API calls `AddSharedServices`, which registers a transient typed client through `IHttpClientFactory` when `IpGeolocation:Endpoint` supplies an HTTPS base URI. The provider implements the ipwho.is request and response format. Each eligible lookup sends the public client IP to the configured endpoint. `IpGeolocation:BearerToken` supplies optional authentication. `IpGeolocation:TimeoutSeconds` accepts 1–30 seconds and defaults to 3 seconds. HTTP redirects and cookies are disabled on this client. An unset endpoint disables lookup.

Available values enter `HttpContext.Items` through the `RequestContextKeys` constants `IpCountry`, `IpRegion`, `IpCity`, `IpLatitude` and `IpLongitude`. Text fits the audit column lengths and coordinates must be within valid latitude or longitude bounds. Each field is independent. IP location describes the network address. Device location has a separate source and separate audit fields. [Audit location mapping](../database/auditing.md)

Unavailable location, provider errors, invalid responses and timeouts allow the endpoint to continue. Failure warnings contain the exception type. The lookup receives `HttpContext.RequestAborted` and propagates request cancellation.

```mermaid
sequenceDiagram
    participant Pipeline as API pipeline
    participant Middleware as IP geolocation middleware
    participant Provider as Configured HTTPS provider
    participant Endpoint
    Pipeline->>Middleware: Supply request and connection IP
    opt Eligible method, path and public address
        Middleware->>Provider: Resolve normalised IP with request cancellation
        Provider-->>Middleware: Available location or lookup failure
        Middleware->>Middleware: Store valid IP metadata in HttpContext.Items
    end
    Middleware->>Endpoint: Continue unless the request is cancelled
```

## Verification

`Nexora.IntegrationTests/Models/Middlewares` covers identifier validation, redirects, documentation responses, security headers and correlation in the configured NLog file target. Geolocation tests cover request eligibility, IP classification, metadata, cancellation and trusted forwarding through the API pipeline. Tests under `Nexora.IntegrationTests/Shared.Application/Services` resolve the typed client through shared service registration and use an isolated HTTP handler.
