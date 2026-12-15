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

Chain `.AddCisharpaiStreamingResilienceHandler()` on the `IHttpClientBuilder` returned by the provider's DI extension. This disables per-attempt and total request timeouts for that provider's HttpClient:

```csharp
// For static Create(...) APIs:
services.AddHttpClient("cisharpai").AddCisharpaiStreamingResilienceHandler();

// For DI-registered clients (recommended):
services.AddOpenAiClient(o => { o.ApiKey = "sk-..."; })
    .AddCisharpaiStreamingResilienceHandler();
```
