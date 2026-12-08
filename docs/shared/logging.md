# Logging

## Architecture

`ConfigureLogging` registers NLog as the sole Microsoft.Extensions.Logging provider in the `Nexora.Api` host. Components use dependency-injected `ILogger<T>`. The host owns the NLog factory and flushes its asynchronous file queue when the provider is disposed.

```mermaid
flowchart LR
    Components["API, data and module components"] --> Logger["ILogger of T"]
    Logger --> Provider["NLog provider"]
    Provider --> Console["JSON console"]
    Provider --> Queue["Bounded asynchronous queue"]
    Queue --> Files["Rolling JSON files"]
```

The host loads `Logging/nlog.config` from the application output directory and applies its file location to that host's NLog configuration. The XML configuration is included in build and publish outputs.

## Targets and filtering

| Target | Behaviour |
| --- | --- |
| Console | Writes one structured JSON record per event. |
| File | Writes newline-delimited JSON to `application.log` in the directory configured by `Logging:File:Directory`. The default `logs` directory is relative to the ASP.NET Core content root. In local development the file is `src/Shared/Nexora.Api/logs/application.log`. Environment configuration can override the directory using `Logging__File__Directory`. |
| File archive | Rolls daily or when the file reaches 10 MiB. Retention is limited to 14 days and 20 archives. |
| File queue | Buffers up to 5,000 events. The producer waits when the queue is full. |

`Logging:LogLevel` is the minimum-level policy. The NLog routing rule accepts all events admitted by that policy. Production-compatible defaults log application events at Information and above. Development includes Debug events. Framework categories default to Warning, with host lifetime messages at Information. EF Core command-category logging is disabled. EF Core sensitive-data logging remains disabled.

## Event records and scopes

Each event carries a UTC timestamp, level, logger category and rendered message. Exception details are included when an exception is supplied. Structured message templates retain named values in `properties`. Logging scopes retain values in `scope`. The current W3C Activity supplies `traceId` directly. The request correlation middleware supplies the scoped value rendered as `correlationId`. [HTTP middleware](middleware.md)

Diagnostic properties, scopes and exceptions exclude credentials, password hashes, access and refresh tokens, API keys, payment credentials, authentication headers, connection strings and sensitive request content. The targets do not capture request headers or bodies. Logging statements use named message-template values for relevant operational identifiers.

```mermaid
flowchart TD
    Event["Structured event with optional exception and scope"] --> Filter{"Category and level enabled?"}
    Filter -->|No| Dropped["Event omitted"]
    Filter -->|Yes| Render["Render JSON with UTC timestamp and trace context"]
    Render --> Console["Write to console"]
    Render --> File["Queue file write"]
    File --> Rotation["Apply rollover and retention"]
```
