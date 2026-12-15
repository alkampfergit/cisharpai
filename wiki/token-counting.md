# Token Counting on Chat Clients

Cisharpai supports token counting as an optional chat-client feature via `ITokenCountingFeature`. This lets you count tokens using the same client you send prompts through — the counter is wired at construction and discovered via the Feature Collection pattern.

## Quick Start

```csharp
using Cisharpai.Features.Chat;

IChatCompletionClient client = /* any provider */;

// Check token counting support
var tokenFeature = client.Features.Get<ITokenCountingFeature>();
if (tokenFeature is null)
{
    Console.WriteLine("Token counting not available on this client.");
    return;
}

int tokens = await tokenFeature.CountTokensAsync("Hello, how many tokens is this?");
Console.WriteLine($"Tokens: {tokens} (approximate: {tokenFeature.IsApproximate})");
```

## How It Works

`ITokenCountingFeature` is a **chat-client feature** — it lives on the client's `Features` collection, not on the counter itself. Under the hood, each chat client accepts an optional `ITokenCounter` at construction. When one is provided, the client wraps it in a `TokenCountingFeature` adapter and registers it in its feature collection.

This means:
- **No counter registered → feature is `null`** — `Features.Get<ITokenCountingFeature>()` returns null.
- **Counter registered → feature is discoverable** — same `Get<T>()` pattern as streaming, tool calling, etc.

### IsApproximate

`ITokenCountingFeature.IsApproximate` tells you whether the count is exact or an approximation:

| Provider | Counter | IsApproximate |
|----------|---------|---------------|
| OpenAI | `TiktokenCounter` | `false` (exact for GPT models) |
| Azure OpenAI | `TiktokenCounter` | `false` (exact for GPT models) |
| Azure AI Inference | Any | `true` (default — model tokenizer unknown) |
| Anthropic | `AnthropicTokenCounter` | `false` (server-side exact count) |
| Cohere | `CohereTokenCounter` | `false` (server-side exact count) |

Azure AI Inference defaults to `isTokenCountApproximate: true` because the deployed model's tokenizer may not match tiktoken. You can override this with `isTokenCountApproximate: false` when you know the model uses a compatible tokenizer.

## DI Registration

Register a token counter before the chat client — the client picks it up automatically from the service provider.

### OpenAI / Azure OpenAI with TiktokenCounter

```csharp
using Cisharpai.Rag.Tokenizers;

// Register the local tiktoken counter
services.AddSingleton<ITokenCounter>(new TiktokenCounter("o200k_base"));

// Register the chat client — it auto-resolves ITokenCounter from DI
services.AddOpenAiClient(o =>
{
    o.ApiKey = "sk-...";
    o.DefaultModel = "gpt-4.1-mini";
});
```

### Anthropic with AnthropicTokenCounter

```csharp
// Register the Anthropic token counter (calls POST /v1/messages/count_tokens)
services.AddAnthropicTokenCounter(o =>
{
    o.ApiKey = "sk-ant-...";
    o.DefaultModel = "claude-sonnet-4-20250514";
});

// Register the chat client — it auto-resolves ITokenCounter from DI
services.AddAnthropicClient(o =>
{
    o.ApiKey = "sk-ant-...";
    o.DefaultModel = "claude-sonnet-4-20250514";
});
```

### Cohere with CohereTokenCounter

```csharp
// Register the Cohere token counter (calls POST /v1/tokenize)
services.AddCohereTokenCounter(o =>
{
    o.ApiKey = "co-...";
    o.DefaultModel = "command-a-03-2025";
});

services.AddCohereClient(o =>
{
    o.ApiKey = "co-...";
    o.DefaultModel = "command-a-03-2025";
});
```

### Keyed Services

For multi-provider setups, use keyed registrations:

```csharp
services.AddSingleton<ITokenCounter>(new TiktokenCounter("o200k_base"));
services.AddKeyedSingleton<ITokenCounter>("anthropic",
    (sp, _) => sp.GetRequiredService<AnthropicTokenCounter>());

services.AddAnthropicTokenCounter("anthropic", o =>
{
    o.ApiKey = "sk-ant-...";
    o.DefaultModel = "claude-sonnet-4-20250514";
});
services.AddAnthropicClient("anthropic", o =>
{
    o.ApiKey = "sk-ant-...";
    o.DefaultModel = "claude-sonnet-4-20250514";
});
```

## Manual Wiring (Without DI)

Pass the counter directly to the client constructor:

```csharp
using var httpClient = new HttpClient { BaseAddress = new Uri("https://api.openai.com/v1/") };
var counter = new TiktokenCounter("o200k_base");

var client = new OpenAiChatCompletionClient(httpClient, options, tokenCounter: counter);

// Now the feature is available
var feature = client.Features.Get<ITokenCountingFeature>()!;
int tokens = await feature.CountTokensAsync("Hello!");
```

## Available Token Counters

| Counter | Package | Type | Notes |
|---------|---------|------|-------|
| `TiktokenCounter` | `Cisharpai.Rag.Tokenizers` | Local | Offline, o200k_base / cl100k_base |
| `AnthropicTokenCounter` | `Cisharpai.Anthropic` | API | Server-side, requires `DefaultModel` |
| `CohereTokenCounter` | `Cisharpai.Cohere` | API | Server-side, whitespace chunking for long text |
| `FakeTokenCounter` | `Cisharpai.Testing` | Fake | Queue/default/capture pattern |

## Relationship to ITokenCounter

`ITokenCounter` is the standalone counting interface (in core `Cisharpai`). `ITokenCountingFeature` is the chat-client feature wrapper. They serve different roles:

- Use `ITokenCounter` directly when you need counting outside of a chat client (e.g., in RAG pipelines, `ContextPacker`, `BulkEmbeddingOptions.TokenEstimator`).
- Use `ITokenCountingFeature` when you want to count tokens through a chat client you already have, with feature-discovery semantics.

## Testing

Use `FakeChatCompletionClient` with `FakeChatFeatures.TokenCounting`:

```csharp
var fake = new FakeChatCompletionClient(FakeChatFeatures.TokenCounting)
{
    DefaultTokenCount = 10
};

var feature = fake.Features.Get<ITokenCountingFeature>()!;
int count = await feature.CountTokensAsync("test");

Assert.That(count, Is.EqualTo(10));
Assert.That(fake.ReceivedTokenCountTexts[0], Is.EqualTo("test"));
```

Or use `FakeResponses.ChatWithTokenCounting()`:

```csharp
var (fake, _) = FakeResponses.ChatWithTokenCounting(defaultTokenCount: 25);
```

See [Testing with Cisharpai](testing.md) for the full testing guide.
