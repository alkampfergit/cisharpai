# Feature Collection Pattern

Cisharpai uses the Feature Collection pattern (inspired by ASP.NET Core's `HttpContext.Features`) to expose optional, provider-specific capabilities without polluting the core interfaces.

## Core Interfaces

```csharp
public interface IHasFeatures
{
    IFeatureCollection Features { get; }
}

public interface IFeatureCollection : IEnumerable<KeyValuePair<Type, object>>
{
    T? Get<T>();
    void Set<T>(T instance);
}
```

Both `IChatCompletionClient` and `IEmbeddingClient` inherit `IHasFeatures`. The `FeatureCollection` is backed by `ConcurrentDictionary` and is thread-safe.

## Feature Discovery

Call `Features.Get<T>()` — returns `null` when unsupported:

```csharp
if (client.Features.Get<IStreamingChatFeature>() is { } streaming)
{
    await foreach (var chunk in streaming.GetChatCompletionStreamAsync(request))
        Console.Write(chunk.Content);
}
```

## Available Features

### Chat Features (on `IChatCompletionClient`)

| Feature Interface | Description | Providers |
|------------------|-------------|-----------|
| `IJsonOutputFeature` | JSON Mode and Structured Outputs | All 5 |
| `IToolCallingFeature` | Function/tool calling | All 5 |
| `IStreamingChatFeature` | Token-by-token streaming via `IAsyncEnumerable` | All 5 |
| `IGroundedChatFeature` | RAG with document citations | OpenAI (GPT-5), Azure OpenAI (GPT-5), Azure AI Inference (fallback), Anthropic, Cohere |
| `IWebSearchFeature` | Server-side web search | Anthropic, OpenAI (GPT-5) |
| `IHostedRetrievalFeature` | Provider-hosted vector store retrieval | OpenAI (GPT-5) |
| `IPromptCachingFeature` | Explicit cache breakpoints | Anthropic only |

### Embedding Features (on `IEmbeddingClient`)

| Feature Interface | Description | Providers |
|------------------|-------------|-----------|
| `IImageEmbeddingFeature` | Single image embedding | Azure AI Inference, Cohere |
| `IMultimodalEmbeddingFeature` | Mixed text + image embedding | Cohere only |

Chat feature interfaces live in the `Cisharpai.Features.Chat` namespace. Embedding feature interfaces (`IImageEmbeddingFeature`, `IMultimodalEmbeddingFeature`) live in the `Cisharpai.Features.Embeddings` namespace.

## Checking Multiple Features

```csharp
var jsonFeature    = client.Features.Get<IJsonOutputFeature>();
var toolFeature    = client.Features.Get<IToolCallingFeature>();
var streamFeature  = client.Features.Get<IStreamingChatFeature>();
var groundedFeature = client.Features.Get<IGroundedChatFeature>();

Console.WriteLine($"JSON output:   {jsonFeature is not null}");
Console.WriteLine($"Tool calling:  {toolFeature is not null}");
Console.WriteLine($"Streaming:     {streamFeature is not null}");
Console.WriteLine($"Grounded chat: {groundedFeature is not null}");
```

## Provider-Agnostic Code

```csharp
public static async Task<string> GetCompletionAsync(
    IChatCompletionClient client, ChatCompletionRequest request)
{
    if (client.Features.Get<IStreamingChatFeature>() is { } streaming)
    {
        var sb = new StringBuilder();
        await foreach (var chunk in streaming.GetChatCompletionStreamAsync(request))
            sb.Append(chunk.Content);
        return sb.ToString();
    }

    var response = await client.GetChatCompletionAsync(request);
    return response.IsSuccess
        ? response.Content
        : throw new InvalidOperationException(response.ErrorMessage);
}
```

## Testing

Control which features `FakeChatCompletionClient` exposes via `FakeChatFeatures` flags:

```csharp
var fake = new FakeChatCompletionClient(
    FakeChatFeatures.Streaming | FakeChatFeatures.ToolCalling);

Assert.NotNull(fake.Features.Get<IStreamingChatFeature>());
Assert.NotNull(fake.Features.Get<IToolCallingFeature>());
Assert.Null(fake.Features.Get<IJsonOutputFeature>()); // not registered

// No features at all:
var fake2 = new FakeChatCompletionClient(FakeChatFeatures.None);
```

## See Also

- [Provider Feature Matrix](provider-features.md) — which providers support which features
- [Tool Calling](tool-calling.md) — `IToolCallingFeature` guide
- [Streaming](streaming.md) — `IStreamingChatFeature` guide
- [JSON Output](json-output.md) — `IJsonOutputFeature` guide
- [Grounded Chat](grounded-chat.md) — `IGroundedChatFeature` guide
- [Prompt Caching](prompt-caching.md) — `IPromptCachingFeature` guide
