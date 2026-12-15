# Prompt Caching

Prompt caching reduces cost and latency by reusing previously processed input tokens. Cisharpai surfaces cache usage universally and provides explicit cache control for Anthropic.

## Provider Support

| Provider | Type | Control | Reporting |
|----------|------|---------|-----------|
| Anthropic | Explicit breakpoints | `IPromptCachingFeature` | `CachedInputTokens`, `CacheCreationInputTokens` |
| OpenAI | Automatic | None needed | `CachedInputTokens` |
| Azure OpenAI | Automatic | None needed | `CachedInputTokens` |
| Azure AI Inference | None | -- | -- |
| Cohere | None | -- | -- |

## Universal Reporting

Every `ChatCompletionResponse` and `ChatCompletionChunk` carries:

| Field | Meaning |
|-------|---------|
| `PromptTokens` | Total input tokens (includes cached + cache-creation) |
| `CachedInputTokens` | Tokens served from cache |
| `CacheCreationInputTokens` | Tokens written to cache (Anthropic only) |

```csharp
var response = await client.GetChatCompletionAsync(request);
if (response.CachedInputTokens is { } cached)
{
    var freshTokens = response.PromptTokens - cached;
    Console.WriteLine($"Cache hit: {cached} cached, {freshTokens} fresh");
}
```

For streaming, cache fields appear on the final usage-bearing chunk.

## Anthropic: Explicit Cache Control

Discover via feature collection:

```csharp
var cachingFeature = client.Features.Get<IPromptCachingFeature>();
if (cachingFeature is null) return; // automatic or no caching
```

### PromptCachingOptions

| Property | Type | Description |
|----------|------|-------------|
| `CacheSystemMessage` | `bool` | Breakpoint on system message |
| `MessageBreakpoints` | `IReadOnlyList<int>` | Zero-based message indices to cache |
| `ToolBreakpoints` | `IReadOnlyList<int>` | Zero-based tool definition indices to cache |

### Cache System Prompt + Document Context

```csharp
var request = new ChatCompletionRequest(
    Messages:
    [
        new LlmMessage(LlmRole.System, longSystemPrompt),
        new LlmMessage(LlmRole.User, documentContext),
        new LlmMessage(LlmRole.User, userQuestion)
    ],
    Model: "claude-sonnet-4-20250514");

var cachingOptions = new PromptCachingOptions
{
    CacheSystemMessage = true,
    MessageBreakpoints = [0]
};

var response = await cachingFeature.GetChatCompletionWithCachingAsync(request, cachingOptions);
```

`MessageBreakpoints` indices refer to the **provider message list** (after system extraction). Index 0 = first non-system message. Out-of-range indices are silently ignored.

### Grounded Chat with Caching

```csharp
var response = await cachingFeature.GetGroundedChatCompletionWithCachingAsync(
    request, new GroundedChatOptions(documents), cachingOptions);
```

### Tool Calling with Caching

```csharp
var response = await cachingFeature.GetChatCompletionWithToolsAndCachingAsync(
    request, toolOptions, new PromptCachingOptions
    {
        CacheSystemMessage = true,
        ToolBreakpoints = [tools.Count - 1]
    });
```

## OpenAI / Azure OpenAI

Caching is automatic — no control surface:

```csharp
var response = await client.GetChatCompletionAsync(request);
if (response.CachedInputTokens.HasValue)
    Console.WriteLine($"OpenAI cached {response.CachedInputTokens} tokens");
```

`CacheCreationInputTokens` is always `null` for OpenAI/Azure.

## Testing

```csharp
var fake = new FakeChatCompletionClient();

fake.EnqueuePromptCachingResponse(FakeResponses.CachedChat(
    "first call", cacheCreationInputTokens: 1000));

fake.DefaultPromptCachingResponse = FakeResponses.CachedChat(
    "cached response", cachedInputTokens: 500, cacheCreationInputTokens: 200);

var feature = fake.Features.Get<IPromptCachingFeature>()!;
var first = await feature.GetChatCompletionWithCachingAsync(request, options);
// first.CacheCreationInputTokens == 1000, first.CachedInputTokens == null
```

Disable with `FakeChatFeatures.All & ~FakeChatFeatures.PromptCaching`.
