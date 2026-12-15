# Getting Started

Cisharpai is a unified .NET client library that provides a single, consistent interface for multiple LLM providers. Switching providers is a configuration change — application code stays the same.

## Installation

```xml
<!-- Core abstractions — always required -->
<PackageReference Include="Cisharpai" />

<!-- Pick one or more providers -->
<PackageReference Include="Cisharpai.OpenAi" />
<PackageReference Include="Cisharpai.Azure" />
<PackageReference Include="Cisharpai.Anthropic" />
<PackageReference Include="Cisharpai.Cohere" />

<!-- For unit testing -->
<PackageReference Include="Cisharpai.Testing" />
```

## Register a Provider

Use DI extension methods:

```csharp
// OpenAI
services.AddOpenAiClient(o => { o.ApiKey = "sk-..."; o.DefaultModel = "gpt-4.1"; });

// Azure OpenAI
services.AddAzureOpenAiClient(o => {
    o.Endpoint = "https://myresource.openai.azure.com";
    o.DeploymentName = "gpt-4o";
    o.ApiKey = "...";
});

// Azure AI Inference
services.AddAzureAiInferenceClient(o => {
    o.Endpoint = "https://myendpoint.inference.ai.azure.com";
    o.ModelId = "Phi-4";
    o.ApiKey = "...";
});

// Anthropic
services.AddAnthropicClient(o => { o.ApiKey = "sk-ant-..."; o.DefaultModel = "claude-sonnet-5-5"; });

// Cohere
services.AddCohereChatClient(o => { o.ApiKey = "..."; o.DefaultModel = "command-a-08-2025"; });
```

## Send a Request

```csharp
using Cisharpai.Models;
using Microsoft.Extensions.DependencyInjection;

var provider = services.BuildServiceProvider();
var client = provider.GetRequiredService<IChatCompletionClient>();

var request = new ChatCompletionRequest(
    Messages: [new LlmMessage(LlmRole.User, "Say hello in one sentence.")],
    Model: "gpt-4.1-mini",
    Temperature: 0.2,
    MaxTokens: 100);

var response = await client.GetChatCompletionAsync(request);

if (response.IsSuccess)
    Console.WriteLine(response.Content);
else
    Console.WriteLine($"Error: {response.ErrorMessage}");
```

## Feature Discovery

Optional capabilities are discovered at runtime via the Feature Collection pattern:

```csharp
// Streaming
if (client.Features.Get<IStreamingChatFeature>() is { } streaming)
{
    await foreach (var chunk in streaming.GetChatCompletionStreamAsync(request))
        Console.Write(chunk.Content);
}

// Tool calling
if (client.Features.Get<IToolCallingFeature>() is { } tools)
{
    var response = await tools.GetChatCompletionWithToolsAsync(request, toolOptions);
}

// JSON output
if (client.Features.Get<IJsonOutputFeature>() is { } json)
{
    var response = await json.GetChatCompletionWithJsonOutputAsync(request, jsonOptions);
}
```

## Multiple Providers

Use keyed DI for multiple providers simultaneously:

```csharp
services.AddOpenAiClient("openai", o => { o.ApiKey = "sk-..."; });
services.AddAnthropicClient("anthropic", o => { o.ApiKey = "sk-ant-..."; });

var openAi = provider.GetRequiredKeyedService<IChatCompletionClient>("openai");
var claude = provider.GetRequiredKeyedService<IChatCompletionClient>("anthropic");
```

## Design Principles

- **No exceptions for API errors** — `IsSuccess` + `ErrorMessage` on responses; exceptions only for network/config.
- **Debuggability** — set `IncludeRawResponse: true` to populate `RawRequestJson` and `RawResponseJson`.
- **Escape hatch** — `ExtraParameters` deep-merges arbitrary JSON into requests for provider-specific fields.
- **Immutable DTOs** — `ChatCompletionRequest`, `LlmMessage`, etc. are immutable records.

## See Also

- [Provider Feature Matrix](provider-features.md)
- [Feature Collection Pattern](feature-extensions.md)
- [Runtime Configuration](runtime-configuration.md) — dynamic client creation for multi-tenant apps
- [Testing](testing.md) — fake clients for unit tests
