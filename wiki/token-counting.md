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

**When using DI, token counting is automatic.** Each provider's `Add*Client()` extension auto-creates the appropriate token counter when no explicit `ITokenCounter` is registered in the service provider. You don't need to wire up counters manually — just set `DefaultModel` in your options and the feature is discoverable on the resolved client.

### IsApproximate

`ITokenCountingFeature.IsApproximate` tells you whether the count is exact or an approximation:

| Provider | Counter | IsApproximate |
|----------|---------|---------------|
| OpenAI | `TiktokenCounter` | `false` (exact for GPT models) |
| Azure OpenAI | `TiktokenCounter` | `false` (exact for GPT models) |
| Azure AI Inference | Any | `true` (default — model tokenizer unknown) |
| Anthropic | `AnthropicTokenCounter` | `true` (server-side estimate) |
| Cohere | `CohereTokenCounter` | `false` (server-side; approximate for text > 65K chars due to chunking) |

Anthropic defaults to `IsApproximate = true` because the server-side `/v1/messages/count_tokens` endpoint returns estimates per [Anthropic's documentation](https://docs.anthropic.com/en/docs/build-with-claude/token-counting). Azure AI Inference also defaults to `isTokenCountApproximate: true` because the deployed model's tokenizer may not match tiktoken. You can override Azure AI Inference with `isTokenCountApproximate: false` when you know the model uses a compatible tokenizer.

## DI Registration (Zero-Config)

Token counting is automatic when using DI — just set `DefaultModel` in your options. No separate token counter registration is needed.

### OpenAI

```csharp
// That's it — tiktoken counter is auto-created from DefaultModel
services.AddOpenAiClient(o =>
{
    o.ApiKey = "sk-...";
    o.DefaultModel = "gpt-4o";
});

// Resolve and use
var client = provider.GetRequiredService<IChatCompletionClient>();
var feature = client.Features.Get<ITokenCountingFeature>()!;
int tokens = await feature.CountTokensAsync("How many tokens is this?");
Console.WriteLine($"Tokens: {tokens}"); // exact count via tiktoken
```

### Anthropic

```csharp
// Token counter auto-created — calls POST /v1/messages/count_tokens
services.AddAnthropicClient(o =>
{
    o.ApiKey = "sk-ant-...";
    o.DefaultModel = "claude-sonnet-4-20250514";
});

var client = provider.GetRequiredService<IChatCompletionClient>();
var feature = client.Features.Get<ITokenCountingFeature>()!;
int tokens = await feature.CountTokensAsync("Count my tokens");
// Server-side estimate, IsApproximate = true
```

### Azure OpenAI

```csharp
services.AddAzureOpenAiClient(o =>
{
    o.ApiKey = "...";
    o.Endpoint = "https://myresource.openai.azure.com";
    o.DeploymentName = "gpt-4o";
    // Optional: set ModelName when deployment name is opaque
    // o.ModelName = "gpt-4o";
});
// Tiktoken counter auto-created from ModelName ?? DefaultModel ?? DeploymentName
```

### Azure AI Inference

```csharp
services.AddAzureAiInferenceChatCompletion(o =>
{
    o.ApiKey = "...";
    o.Endpoint = "https://myendpoint.inference.ai.azure.com";
    o.ModelId = "Llama-3-8B-Instruct";
});
// Tiktoken counter auto-created as approximation (IsApproximate = true)
// Falls back to gpt-4o encoding for non-GPT models
```

### Cohere

```csharp
// Token counter auto-created — calls POST /v2/tokenize
services.AddCohereChatClient(o =>
{
    o.ApiKey = "co-...";
    o.DefaultModel = "command-a-03-2025";
});
```

### Overriding the Default Counter

If you register your own `ITokenCounter` in DI, it takes precedence over the auto-created one:

```csharp
// Your custom counter wins
services.AddSingleton<ITokenCounter>(myCustomCounter);
services.AddOpenAiClient(o => { ... });
```

### Keyed Services

For multi-provider setups, each keyed client auto-creates its own counter:

```csharp
services.AddOpenAiClient("openai", o =>
{
    o.ApiKey = "sk-...";
    o.DefaultModel = "gpt-4o";
});

services.AddAnthropicClient("anthropic", o =>
{
    o.ApiKey = "sk-ant-...";
    o.DefaultModel = "claude-sonnet-4-20250514";
});

// Each gets the right tokenizer — no cross-contamination
var openai = provider.GetRequiredKeyedService<IChatCompletionClient>("openai");
var anthropic = provider.GetRequiredKeyedService<IChatCompletionClient>("anthropic");
```

You can still override per key with `AddKeyedSingleton<ITokenCounter>(key, ...)` if needed.

## Manual Wiring (Without DI)

Pass the counter directly to the client constructor:

```csharp
using var httpClient = new HttpClient { BaseAddress = new Uri("https://api.openai.com/v1/") };
var counter = new TiktokenCounter("gpt-4o");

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
var fake = FakeResponses.ChatWithTokenCounting(defaultTokenCount: 25);
```

See [Testing with Cisharpai](testing.md) for the full testing guide.
