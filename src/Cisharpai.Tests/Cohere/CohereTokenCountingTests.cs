using Cisharpai.Features.Chat;
using Cisharpai.Cohere;
using Cisharpai.Testing;

namespace Cisharpai.Tests.Cohere;

[TestFixture]
public sealed class CohereTokenCountingTests
{
    [Test]
    public void Feature_IsDiscoverable_WhenTokenCounterProvided()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.cohere.com/v2/") };
        var client = new CohereChatCompletionClient(httpClient, new CohereClientOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void Feature_IsNotDiscoverable_WhenNoTokenCounterProvided()
    {
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.cohere.com/v2/") };
        var client = new CohereChatCompletionClient(httpClient, new CohereClientOptions());

        var feature = client.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Null);
    }

    [Test]
    public void Feature_IsNotApproximate()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.cohere.com/v2/") };
        var client = new CohereChatCompletionClient(httpClient, new CohereClientOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>()!;

        Assert.That(feature.IsApproximate, Is.False);
    }

    [Test]
    public async Task Feature_DelegatesToTokenCounter()
    {
        var counter = new FakeTokenCounter { DefaultCount = 18 };
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.cohere.com/v2/") };
        var client = new CohereChatCompletionClient(httpClient, new CohereClientOptions(), tokenCounter: counter);

        var feature = client.Features.Get<ITokenCountingFeature>()!;
        var result = await feature.CountTokensAsync("test prompt");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(18));
            Assert.That(counter.ReceivedTexts[0], Is.EqualTo("test prompt"));
        });
    }
}
