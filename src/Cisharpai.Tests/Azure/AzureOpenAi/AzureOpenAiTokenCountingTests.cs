using Cisharpai.Features.Chat;
using Cisharpai.Azure.AzureOpenAi;
using Cisharpai.Testing;

namespace Cisharpai.Tests.Azure.AzureOpenAi;

[TestFixture]
public sealed class AzureOpenAiTokenCountingTests
{
    private static AzureOpenAiClientOptions CreateOptions() => new()
    {
        Endpoint = "https://myresource.openai.azure.com/",
        DeploymentName = "gpt-4",
        ApiVersion = "2024-10-21",
        ApiKey = "test-key"
    };

    [Test]
    public void Feature_IsDiscoverable_WhenTokenCounterProvided()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://myresource.openai.azure.com/") };
        var client = new AzureOpenAiChatCompletionClient(httpClient, CreateOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void Feature_IsNotDiscoverable_WhenNoTokenCounterProvided()
    {
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://myresource.openai.azure.com/") };
        var client = new AzureOpenAiChatCompletionClient(httpClient, CreateOptions());

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Null);
    }

    [Test]
    public void Feature_IsNotApproximate()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://myresource.openai.azure.com/") };
        var client = new AzureOpenAiChatCompletionClient(httpClient, CreateOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>()!;

        Assert.That(feature.IsApproximate, Is.False);
    }

    [Test]
    public async Task Feature_DelegatesToTokenCounter()
    {
        var counter = new FakeTokenCounter { DefaultCount = 25 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://myresource.openai.azure.com/") };
        var client = new AzureOpenAiChatCompletionClient(httpClient, CreateOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>()!;
        var result = await feature.CountTokensAsync("test prompt");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(25));
            Assert.That(counter.ReceivedTexts[0], Is.EqualTo("test prompt"));
        });
    }
}
