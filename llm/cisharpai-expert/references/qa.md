# Frequently Asked Questions

## How do I construct a `CisharpaiClientFactoryResult<T>` in test code?

`CisharpaiClientFactoryResult<T>` has a private constructor. Use the static factory methods:

```csharp
// Success
CisharpaiClientFactoryResult<IEmbeddingClient>.Success(embeddingClient)

// Failure
CisharpaiClientFactoryResult<IEmbeddingClient>.Failure("Provider not registered")
```

**Preferred approach** — use `FakeClientFactoryProvider` from `Cisharpai.Testing`:

```csharp
var fakeEmbedding = new FakeEmbeddingClient { DefaultResponse = FakeResponses.Embedding() };
var fakeProvider = new FakeClientFactoryProvider().WithDefaultEmbeddingClient(fakeEmbedding);

services.AddCisharpaiClientFactory().AddFakeSupport(fakeProvider);
```

**Alternative** — mock `ICisharpaiClientFactory` with NSubstitute:

```csharp
var factory = Substitute.For<ICisharpaiClientFactory>();
factory.CreateEmbeddingClient(Arg.Any<CisharpaiClientConfiguration>())
    .Returns(CisharpaiClientFactoryResult<IEmbeddingClient>.Success(fakeEmbedding));
```

`CreateEmbeddingClient` accepts `CisharpaiClientConfiguration`, not a `string`.

## Response returns `IsSuccess = false` — how do I debug?

Set `IncludeRawResponse = true` on the request and inspect `RawResponseJson`:

```csharp
var request = new ChatCompletionRequest(
    Messages: [...],
    IncludeRawResponse: true);

var response = await client.GetChatCompletionAsync(request);
if (!response.IsSuccess)
{
    Console.WriteLine($"Error: {response.ErrorMessage}");
    Console.WriteLine($"Raw: {response.RawResponseJson}");
}
```

## Feature returns `null` from `Get<T>()` — what's wrong?

The provider doesn't support that feature. Check [Provider Feature Matrix](provider-features.md) for the full support table. Feature support depends on the provider, not the library.

## Build targets?

Projects multitarget .NET 8.0 and .NET 10. Integration tests compile only for .NET 10.

## How do I test code that uses Cisharpai?

Use `Cisharpai.Testing` — fake clients with queue/default/capture patterns:

```csharp
var fake = new FakeChatCompletionClient();
fake.EnqueueResponse(FakeResponses.Chat("Hello!"));

var response = await fake.GetChatCompletionAsync(request);
Assert.That(response.Content, Is.EqualTo("Hello!"));
Assert.That(fake.ReceivedRequests, Has.Count.EqualTo(1));
```

Do not mock `IChatCompletionClient` directly — use the fake clients. See [Testing](testing.md).

## How do I use multiple providers in one app?

Use keyed DI:

```csharp
services.AddOpenAiClient("openai", o => { o.ApiKey = "sk-..."; });
services.AddAnthropicClient("anthropic", o => { o.ApiKey = "sk-ant-..."; });

var openAi = sp.GetRequiredKeyedService<IChatCompletionClient>("openai");
var claude = sp.GetRequiredKeyedService<IChatCompletionClient>("anthropic");
```

## How do I handle streaming timeouts?

### Static `Create(...)` APIs

Register a named HttpClient with the streaming resilience handler. This sets per-attempt and total request timeouts to infinite so long-running SSE streams are not cut off:

```csharp
services.AddHttpClient("cisharpai")
    .AddCisharpaiStreamingResilienceHandler();
```

### DI-registered clients

Provider DI extensions (e.g., `AddOpenAiClient`) already call `AddCisharpaiResilienceHandler()` internally (60 s attempt / 90 s total timeouts) and set `HttpClient.Timeout` (2 minutes for OpenAI). Chaining `AddCisharpaiStreamingResilienceHandler()` on the returned builder adds a **second** resilience pipeline — it does not replace the existing one, so the original timeouts still apply.

To support long-running streams with DI clients, configure the HttpClient timeout directly and avoid stacking a second resilience handler:

```csharp
services.AddOpenAiClient(o => { o.ApiKey = "sk-..."; })
    .ConfigureHttpClient(client =>
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
    });
```

> **Note:** This extends the `HttpClient.Timeout` but does not remove the resilience handler's 60/90 s timeouts. For fully unbounded streams, the provider DI extensions would need a streaming-handler configuration path — this is a current library limitation. For now, the static `Create(...)` path with `AddCisharpaiStreamingResilienceHandler()` is the most reliable way to support unbounded streams.
