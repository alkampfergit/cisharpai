# Client Factory

`ICisharpaiClientFactory` creates `IChatCompletionClient`, `IEmbeddingClient`, and `IRerankerClient` instances at runtime from provider-agnostic configuration objects. Factory-created clients get full DI benefits: resilience handlers, `HttpClient` pooling, retry, circuit breaker, and timeout.

## When to Use

Use the factory when the **provider is not known at startup** — multi-tenant apps, user-configurable backends, or dynamic provider selection. For fixed-at-startup providers, prefer `services.AddOpenAiClient(...)`.

## Registration

```csharp
services.AddCisharpaiClientFactory()
    .AddOpenAiSupport()
    .AddAnthropicSupport()
    .AddAzureOpenAiSupport()
    .AddAzureAiInferenceSupport()
    .AddCohereSupport();
```

Each `Add*Support()` registers a named `HttpClient` with the standard resilience handler and an `IClientFactoryProvider` for that provider.

## Creating Clients

```csharp
var factory = provider.GetRequiredService<ICisharpaiClientFactory>();

var config = new OpenAiClientConfiguration
{
    ApiKey = "sk-...",
    DefaultModel = "gpt-4o",
    Organization = "org-..."
};

var result = factory.CreateChatCompletionClient(config);
if (result.IsSuccess)
{
    var response = await result.Client!.GetChatCompletionAsync(request);
}
else
{
    Console.WriteLine(result.ErrorMessage);
}
```

## Configuration Classes

| Provider | Configuration Class | Required Fields |
|----------|-------------------|----------------|
| OpenAI | `OpenAiClientConfiguration` | `ApiKey` |
| Anthropic | `AnthropicClientConfiguration` | `ApiKey` |
| Azure OpenAI | `AzureOpenAiClientConfiguration` | `ApiKey`, `Endpoint`, `DeploymentName` |
| Azure AI Inference | `AzureAiInferenceClientConfiguration` | `ApiKey`, `Endpoint`, `ModelId` |
| Cohere | `CohereClientConfiguration` | `ApiKey` |

## Embedding and Reranker Clients

```csharp
// Embedding — not all providers support it (Anthropic returns IsSuccess=false)
var embResult = factory.CreateEmbeddingClient(new OpenAiClientConfiguration
{
    ApiKey = "sk-...", DefaultModel = "text-embedding-3-small"
});

// Reranker — Cohere only (others return IsSuccess=false)
var rerankResult = factory.CreateRerankerClient(new CohereClientConfiguration
{
    ApiKey = "...", DefaultModel = CohereModels.Rerank.RerankV3_5
});
```

## Error Handling

The factory follows the library's no-exceptions-for-API-errors pattern:

| Scenario | IsSuccess | ErrorMessage |
|----------|-----------|-------------|
| Provider not registered | `false` | `"Provider 'Cohere' is not registered..."` |
| Provider doesn't support capability | `false` | Descriptive message |
| Wrong config type | `false` | `"Expected AzureOpenAiClientConfiguration..."` |
| Success | `true` | `null` |

## Listing Providers

```csharp
var registered = factory.GetRegisteredProviders();
// IReadOnlyCollection<CisharpaiProvider>
```

## Limitations

- Factory-created Azure clients use **API key auth only**. For Azure AD / `TokenCredential`, use the standard DI registrations (`AddAzureOpenAiClient`, `AddAzureAiInferenceClient`).
- The factory is thread-safe. Concurrent calls produce independent client instances.

## Testing

Use `FakeClientFactoryProvider` from `Cisharpai.Testing`:

```csharp
var fakeEmbedding = new FakeEmbeddingClient { DefaultResponse = FakeResponses.Embedding() };
var fakeProvider = new FakeClientFactoryProvider().WithDefaultEmbeddingClient(fakeEmbedding);

services.AddCisharpaiClientFactory().AddFakeSupport(fakeProvider);
```

## See Also

- [Runtime Configuration](runtime-configuration.md) — static `Create()` factory (no DI required)
- [Testing](testing.md) — fake clients reference
