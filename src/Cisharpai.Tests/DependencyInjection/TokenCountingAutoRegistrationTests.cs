using Cisharpai.Anthropic;
using Cisharpai.Azure;
using Cisharpai.Azure.AzureAiInference;
using Cisharpai.Azure.AzureOpenAi;
using Cisharpai.Cohere;
using Cisharpai.Features.Chat;
using Cisharpai.OpenAi;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Cisharpai.Tests.DependencyInjection;

public sealed class TokenCountingAutoRegistrationTests
{
    [Test]
    public void OpenAi_AutoRegistersTokenCounting_WhenDefaultModelSet()
    {
        var services = new ServiceCollection();

        services.AddOpenAiClient(opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "gpt-4o";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.Multiple(() =>
        {
            Assert.That(feature, Is.Not.Null);
            Assert.That(feature!.IsApproximate, Is.False);
        });
    }

    [Test]
    public async Task OpenAi_AutoTokenCounter_CountsTokens()
    {
        var services = new ServiceCollection();

        services.AddOpenAiClient(opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "gpt-4o";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();
        var feature = client.Features.Get<ITokenCountingFeature>()!;

        var count = await feature.CountTokensAsync("Hello, world!");
        Assert.That(count, Is.GreaterThan(0));
    }

    [Test]
    public void OpenAi_UserTokenCounter_TakesPrecedence()
    {
        var services = new ServiceCollection();
        var mockCounter = Substitute.For<ITokenCounter>();
        services.AddSingleton(mockCounter);

        services.AddOpenAiClient(opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "gpt-4o";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void OpenAi_KeyedClient_AutoRegistersTokenCounting()
    {
        var services = new ServiceCollection();

        services.AddOpenAiClient("fast", opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "gpt-4o-mini";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredKeyedService<IChatCompletionClient>("fast");

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void OpenAi_NoTokenCounting_WhenDefaultModelNotSet()
    {
        var services = new ServiceCollection();

        services.AddOpenAiClient(opt =>
        {
            opt.ApiKey = "test-key";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.That(feature, Is.Null);
    }

    [Test]
    public void Anthropic_AutoRegistersTokenCounting_WhenDefaultModelSet()
    {
        var services = new ServiceCollection();

        services.AddAnthropicClient(opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "claude-sonnet-4-20250514";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.Multiple(() =>
        {
            Assert.That(feature, Is.Not.Null);
            Assert.That(feature!.IsApproximate, Is.True);
        });
    }

    [Test]
    public void Anthropic_NoTokenCounting_WhenDefaultModelNotSet()
    {
        var services = new ServiceCollection();

        services.AddAnthropicClient(opt =>
        {
            opt.ApiKey = "test-key";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.That(feature, Is.Null);
    }

    [Test]
    public void Anthropic_KeyedClient_AutoRegistersTokenCounting()
    {
        var services = new ServiceCollection();

        services.AddAnthropicClient("claude", opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "claude-sonnet-4-20250514";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredKeyedService<IChatCompletionClient>("claude");

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.Multiple(() =>
        {
            Assert.That(feature, Is.Not.Null);
            Assert.That(feature!.IsApproximate, Is.True);
        });
    }

    [Test]
    public void Anthropic_UserTokenCounter_TakesPrecedence()
    {
        var services = new ServiceCollection();
        var mockCounter = Substitute.For<ITokenCounter>();
        services.AddSingleton(mockCounter);

        services.AddAnthropicClient(opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "claude-sonnet-4-20250514";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.Multiple(() =>
        {
            Assert.That(feature, Is.Not.Null);
            Assert.That(feature!.IsApproximate, Is.False);
        });
    }

    [Test]
    public void AzureOpenAi_AutoRegistersTokenCounting()
    {
        var services = new ServiceCollection();

        services.AddAzureOpenAiClient(opt =>
        {
            opt.ApiKey = "test-key";
            opt.Endpoint = "https://test.openai.azure.com";
            opt.DeploymentName = "gpt-4o";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.Multiple(() =>
        {
            Assert.That(feature, Is.Not.Null);
            Assert.That(feature!.IsApproximate, Is.False);
        });
    }

    [Test]
    public void AzureOpenAi_UsesModelName_ForTokenizer()
    {
        var services = new ServiceCollection();

        services.AddAzureOpenAiClient(opt =>
        {
            opt.ApiKey = "test-key";
            opt.Endpoint = "https://test.openai.azure.com";
            opt.DeploymentName = "my-custom-deployment";
            opt.ModelName = "gpt-4o";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void AzureOpenAi_KeyedClient_AutoRegistersTokenCounting()
    {
        var services = new ServiceCollection();

        services.AddAzureOpenAiClient("azure", opt =>
        {
            opt.ApiKey = "test-key";
            opt.Endpoint = "https://test.openai.azure.com";
            opt.DeploymentName = "gpt-4o";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredKeyedService<IChatCompletionClient>("azure");

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void AzureAiInference_AutoRegistersTokenCounting_WithApproximate()
    {
        var services = new ServiceCollection();

        services.AddAzureAiInferenceChatCompletion(opt =>
        {
            opt.ApiKey = "test-key";
            opt.Endpoint = "https://test.inference.ai.azure.com";
            opt.ModelId = "gpt-4o";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.Multiple(() =>
        {
            Assert.That(feature, Is.Not.Null);
            Assert.That(feature!.IsApproximate, Is.True);
        });
    }

    [Test]
    public void AzureAiInference_UnknownModel_StillRegistersApproximateCounter()
    {
        var services = new ServiceCollection();

        services.AddAzureAiInferenceChatCompletion(opt =>
        {
            opt.ApiKey = "test-key";
            opt.Endpoint = "https://test.inference.ai.azure.com";
            opt.ModelId = "Llama-3-8B-Instruct";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();

        // tiktoken falls back to gpt-4o for unknown models, so feature is still available
        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void Cohere_AutoRegistersTokenCounting_WhenDefaultModelSet()
    {
        var services = new ServiceCollection();

        services.AddCohereChatClient(opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "command-a-03-2025";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void Cohere_NoTokenCounting_WhenDefaultModelNotSet()
    {
        var services = new ServiceCollection();

        services.AddCohereChatClient(opt =>
        {
            opt.ApiKey = "test-key";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.That(feature, Is.Null);
    }

    [Test]
    public void Cohere_KeyedClient_AutoRegistersTokenCounting()
    {
        var services = new ServiceCollection();

        services.AddCohereChatClient("cohere", opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "command-a-03-2025";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredKeyedService<IChatCompletionClient>("cohere");

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void Anthropic_ExplicitAnthropicTokenCounter_StillMarkedApproximate()
    {
        var services = new ServiceCollection();

        services.AddAnthropicTokenCounter(opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "claude-sonnet-4-20250514";
        });

        services.AddAnthropicClient(opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "claude-sonnet-4-20250514";
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IChatCompletionClient>();

        var feature = client.Features.Get<ITokenCountingFeature>();
        Assert.Multiple(() =>
        {
            Assert.That(feature, Is.Not.Null);
            Assert.That(feature!.IsApproximate, Is.True);
        });
    }

    [Test]
    public void AddAnthropicTokenCounter_RegistersStandalone()
    {
        var services = new ServiceCollection();

        services.AddAnthropicTokenCounter(opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "claude-sonnet-4-20250514";
        });

        using var provider = services.BuildServiceProvider();
        var counter = provider.GetRequiredService<ITokenCounter>();

        Assert.That(counter, Is.Not.Null);
        Assert.That(counter, Is.InstanceOf<AnthropicTokenCounter>());
    }

    [Test]
    public void AddAnthropicTokenCounter_Keyed_RegistersStandalone()
    {
        var services = new ServiceCollection();

        services.AddAnthropicTokenCounter("claude", opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "claude-sonnet-4-20250514";
        });

        using var provider = services.BuildServiceProvider();
        var counter = provider.GetRequiredKeyedService<ITokenCounter>("claude");

        Assert.That(counter, Is.Not.Null);
        Assert.That(counter, Is.InstanceOf<AnthropicTokenCounter>());
    }

    [Test]
    public void MultiProvider_EachGetsOwnTokenCounter()
    {
        var services = new ServiceCollection();

        services.AddOpenAiClient("openai", opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "gpt-4o";
        });

        services.AddAnthropicClient("anthropic", opt =>
        {
            opt.ApiKey = "test-key";
            opt.DefaultModel = "claude-sonnet-4-20250514";
        });

        using var provider = services.BuildServiceProvider();

        var openai = provider.GetRequiredKeyedService<IChatCompletionClient>("openai");
        var anthropic = provider.GetRequiredKeyedService<IChatCompletionClient>("anthropic");

        Assert.Multiple(() =>
        {
            Assert.That(openai.Features.Get<ITokenCountingFeature>(), Is.Not.Null);
            Assert.That(anthropic.Features.Get<ITokenCountingFeature>(), Is.Not.Null);
        });
    }
}
