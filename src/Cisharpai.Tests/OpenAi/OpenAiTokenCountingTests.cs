using Cisharpai.Features.Chat;
using Cisharpai.OpenAi;
using Cisharpai.Testing;

namespace Cisharpai.Tests.OpenAi;

[TestFixture]
public sealed class OpenAiTokenCountingTests
{
    [Test]
    public void Feature_IsDiscoverable_WhenTokenCounterProvided()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.openai.com/v1/") };
        var client = new OpenAiChatCompletionClient(httpClient, new OpenAiClientOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void Feature_IsNotDiscoverable_WhenNoTokenCounterProvided()
    {
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.openai.com/v1/") };
        var client = new OpenAiChatCompletionClient(httpClient, new OpenAiClientOptions());

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Null);
    }

    [Test]
    public void Feature_IsNotApproximate()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.openai.com/v1/") };
        var client = new OpenAiChatCompletionClient(httpClient, new OpenAiClientOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>()!;

        Assert.That(feature.IsApproximate, Is.False);
    }

    [Test]
    public async Task Feature_DelegatesToTokenCounter()
    {
        var counter = new FakeTokenCounter { DefaultCount = 15 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.openai.com/v1/") };
        var client = new OpenAiChatCompletionClient(httpClient, new OpenAiClientOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>()!;
        var result = await feature.CountTokensAsync("test prompt");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(15));
            Assert.That(counter.ReceivedTexts[0], Is.EqualTo("test prompt"));
        });
    }
}
