# Logging and Tracing

Cisharpai emits structured logs via `Microsoft.Extensions.Logging.ILogger<T>` and distributed-tracing spans via `System.Diagnostics.ActivitySource`. The library never registers a sink — output depends on how the consumer configures `ILoggerFactory`.

## Log Events

Every HTTP call by `LlmHttpClient` emits entries with stable EventIds:

| EventId | Name | Level | Emitted on |
|---:|---|---|---|
| 1000 | `RequestStarted` | Information | Before sending a request |
| 1001 | `RequestCompleted` | Information | After a successful response |
| 1002 | `RequestFailed` | Warning | After a non-2xx response |
| 1003 | `StreamStarted` | Information | When an SSE stream opens |
| 1004 | `StreamChunkReceived` | Debug | For each SSE `data:` chunk |
| 1005 | `StreamCompleted` | Information | When a stream ends |

Structured properties: `HttpMethod`, `RequestUri`, `RequestBody`, `StatusCode`, `ResponseBody`, `ElapsedMilliseconds`, and (for streams) `ChunkIndex`, `ChunkCount`, `CompletionKind`.

## Setup

DI extensions inject `ILoggerFactory` automatically:

```csharp
services.AddLogging(b => b.AddSimpleConsole());
services.AddOpenAiClient(opt => { opt.ApiKey = "..."; });
```

Replace `AddSimpleConsole()` with Serilog, NLog, OpenTelemetry, or any `ILoggerFactory` sink.

## Trace Correlation

Enable `TraceId`/`SpanId` on log entries:

```csharp
services.AddLogging(b =>
{
    b.Configure(o => o.ActivityTrackingOptions =
        ActivityTrackingOptions.TraceId | ActivityTrackingOptions.SpanId);
    b.AddSimpleConsole();
});
```

## Distributed Tracing

Every HTTP call is wrapped in a `System.Diagnostics.Activity` span. The source name is a public constant:

```csharp
// In CisharpaiTelemetry class:
public const string ActivitySourceName = "Cisharpai";
```

If nobody listens, no span is allocated — zero overhead.

### Span Shape

| Property | Value |
|---|---|
| Source name | `Cisharpai` |
| Span name | `"{HTTP method} {path}"` |
| Kind | `ActivityKind.Client` |
| Status | `Ok` on success, `Error` on non-2xx or exception |

Tags follow OpenTelemetry HTTP client semantic conventions: `http.request.method`, `url.full`, `server.address`, `http.response.status_code`.

Streaming adds: `cisharpai.stream` (`true`), `cisharpai.stream.chunks` (count), `cisharpai.stream.completion_kind` (`done`, `end_of_stream`, or `incomplete`).

### OpenTelemetry Integration

```csharp
services.AddOpenTelemetry()
    .WithTracing(b => b
        .AddSource(CisharpaiTelemetry.ActivitySourceName)
        .AddOtlpExporter());
```

### BCL Listener (No NuGet)

```csharp
ActivitySource.AddActivityListener(new ActivityListener
{
    ShouldListenTo = src => src.Name == CisharpaiTelemetry.ActivitySourceName,
    Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    ActivityStopped = a => Console.WriteLine($"{a.OperationName} {a.Status} {a.Duration}")
});
```
