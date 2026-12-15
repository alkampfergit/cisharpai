using Cisharpai.Features.Chat;
using Cisharpai.Azure.AzureAiInference;
using Cisharpai.Testing;

namespace Cisharpai.Tests.Azure.AzureAiInference;

[TestFixture]
public sealed class AzureAiInferenceTokenCountingTests
{
    private static AzureAiInferenceClientOptions CreateOptions() => new()
    {
        Endpoint = "https://my-resource.services.ai.azure.com/",
        ModelId = "Phi-3-mini-4k-instruct",
        ApiKey = "test-key"
    };

    [Test]
    public void Feature_IsDiscoverable_WhenTokenCounterProvided()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://my-resource.services.ai.azure.com/") };
        var client = new AzureAiInferenceChatCompletionClient(httpClient, CreateOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void Feature_IsNotDiscoverable_WhenNoTokenCounterProvided()
    {
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://my-resource.services.ai.azure.com/") };
        var client = new AzureAiInferenceChatCompletionClient(httpClient, CreateOptions());

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Null);
    }

    [Test]
    public void Feature_IsApproximate_ByDefault()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://my-resource.services.ai.azure.com/") };
        var client = new AzureAiInferenceChatCompletionClient(httpClient, CreateOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>()!;

        Assert.That(feature.IsApproximate, Is.True);
    }

    [Test]
    public void Feature_IsNotApproximate_WhenExplicitlySetToFalse()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://my-resource.services.ai.azure.com/") };
        var client = new AzureAiInferenceChatCompletionClient(httpClient, CreateOptions(),
            tokenCounter: counter, isTokenCountApproximate: false);

        var feature = client.Features.Get<ITokenCountingFeature>()!;

        Assert.That(feature.IsApproximate, Is.False);
    }

    [Test]
    public async Task Feature_DelegatesToTokenCounter()
    {
        var counter = new FakeTokenCounter { DefaultCount = 30 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://my-resource.services.ai.azure.com/") };
        var client = new AzureAiInferenceChatCompletionClient(httpClient, CreateOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>()!;
        var result = await feature.CountTokensAsync("test prompt");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(30));
            Assert.That(counter.ReceivedTexts[0], Is.EqualTo("test prompt"));
        });
    }
}
