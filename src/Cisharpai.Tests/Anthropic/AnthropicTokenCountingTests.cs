using Cisharpai.Features.Chat;
using Cisharpai.Anthropic;
using Cisharpai.Testing;

namespace Cisharpai.Tests.Anthropic;

[TestFixture]
public sealed class AnthropicTokenCountingTests
{
    [Test]
    public void Feature_IsDiscoverable_WhenTokenCounterProvided()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.anthropic.com/v1/") };
        var client = new AnthropicChatCompletionClient(httpClient, new AnthropicClientOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void Feature_IsNotDiscoverable_WhenNoTokenCounterProvided()
    {
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.anthropic.com/v1/") };
        var client = new AnthropicChatCompletionClient(httpClient, new AnthropicClientOptions());

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Null);
    }

    [Test]
    public void Feature_IsNotApproximate_WhenCustomCounter()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.anthropic.com/v1/") };
        var client = new AnthropicChatCompletionClient(httpClient, new AnthropicClientOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>()!;

        Assert.That(feature.IsApproximate, Is.False);
    }

    [Test]
    public void Feature_IsApproximate_WhenMarkedAsApproximate()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.anthropic.com/v1/") };
        var client = new AnthropicChatCompletionClient(httpClient, new AnthropicClientOptions(), tokenCounter: counter, isTokenCountApproximate: true);

        var feature = client.Features.Get<ITokenCountingFeature>()!;

        Assert.That(feature.IsApproximate, Is.True);
    }

    [Test]
    public async Task Feature_DelegatesToTokenCounter()
    {
        var counter = new FakeTokenCounter { DefaultCount = 20 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.anthropic.com/v1/") };
        var client = new AnthropicChatCompletionClient(httpClient, new AnthropicClientOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>()!;
        var result = await feature.CountTokensAsync("test prompt");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(20));
            Assert.That(counter.ReceivedTexts[0], Is.EqualTo("test prompt"));
        });
    }
}
