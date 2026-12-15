using Cisharpai.Features.Chat;
using Cisharpai.Testing;

namespace Cisharpai.Tests.Testing;

[TestFixture]
public sealed class FakeTokenCountingTests
{
    [Test]
    public void Feature_IsDiscoverable_WhenTokenCountingEnabled()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.TokenCounting);

        var feature = fake.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void Feature_IsDiscoverable_WhenAllFeaturesEnabled()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.All);

        var feature = fake.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Not.Null);
    }

    [Test]
    public void Feature_IsNotDiscoverable_WhenTokenCountingNotInFlags()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.Streaming | FakeChatFeatures.ToolCalling);

        var feature = fake.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Null);
    }

    [Test]
    public void Feature_IsNotDiscoverable_WhenNone()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None);

        var feature = fake.Features.Get<ITokenCountingFeature>();

        Assert.That(feature, Is.Null);
    }

    [Test]
    public async Task CountTokensAsync_ReturnsDefaultTokenCount()
    {
        var fake = new FakeChatCompletionClient { DefaultTokenCount = 42 };

        var feature = fake.Features.Get<ITokenCountingFeature>()!;
        var result = await feature.CountTokensAsync("some text");

        Assert.That(result, Is.EqualTo(42));
    }

    [Test]
    public async Task CountTokensAsync_ReturnsEnqueuedCountsInOrder()
    {
        var fake = new FakeChatCompletionClient { DefaultTokenCount = 99 };
        fake.EnqueueTokenCount(10);
        fake.EnqueueTokenCount(20);

        var feature = fake.Features.Get<ITokenCountingFeature>()!;

        var first = await feature.CountTokensAsync("a");
        var second = await feature.CountTokensAsync("b");
        var third = await feature.CountTokensAsync("c");

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(10));
            Assert.That(second, Is.EqualTo(20));
            Assert.That(third, Is.EqualTo(99));
        });
    }

    [Test]
    public async Task CountTokensAsync_CapturesReceivedTexts()
    {
        var fake = new FakeChatCompletionClient { DefaultTokenCount = 5 };

        var feature = fake.Features.Get<ITokenCountingFeature>()!;
        await feature.CountTokensAsync("hello");
        await feature.CountTokensAsync("world");

        Assert.Multiple(() =>
        {
            Assert.That(fake.ReceivedTokenCountTexts, Has.Count.EqualTo(2));
            Assert.That(fake.ReceivedTokenCountTexts[0], Is.EqualTo("hello"));
            Assert.That(fake.ReceivedTokenCountTexts[1], Is.EqualTo("world"));
        });
    }

    [Test]
    public void IsApproximate_DefaultsToFalse()
    {
        var fake = new FakeChatCompletionClient();

        var feature = fake.Features.Get<ITokenCountingFeature>()!;

        Assert.That(feature.IsApproximate, Is.False);
    }

    [Test]
    public void IsApproximate_CanBeSetToTrue()
    {
        var fake = new FakeChatCompletionClient { IsApproximate = true };

        var feature = fake.Features.Get<ITokenCountingFeature>()!;

        Assert.That(feature.IsApproximate, Is.True);
    }

    [Test]
    public void CountTokensAsync_ThrowsWhenNoCountQueuedAndNoDefault()
    {
        var fake = new FakeChatCompletionClient();

        var feature = fake.Features.Get<ITokenCountingFeature>()!;

        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await feature.CountTokensAsync("test"));
    }

    [Test]
    public async Task Reset_ClearsTokenCountState()
    {
        var fake = new FakeChatCompletionClient { DefaultTokenCount = 10 };
        fake.EnqueueTokenCount(99);

        var feature = fake.Features.Get<ITokenCountingFeature>()!;
        await feature.CountTokensAsync("before reset");

        fake.Reset();

        Assert.Multiple(() =>
        {
            Assert.That(fake.ReceivedTokenCountTexts, Is.Empty);
        });
        // Queue was cleared, so default should be used
        var result = await feature.CountTokensAsync("after reset");
        Assert.That(result, Is.EqualTo(10));
    }

    [Test]
    public async Task CallCount_IncludesTokenCountCalls()
    {
        var fake = new FakeChatCompletionClient { DefaultTokenCount = 5 };

        var feature = fake.Features.Get<ITokenCountingFeature>()!;
        await feature.CountTokensAsync("test");

        Assert.That(fake.CallCount, Is.EqualTo(1));
    }

    [Test]
    public async Task FakeResponses_ChatWithTokenCounting_ReturnsConfiguredFake()
    {
        var fake = FakeResponses.ChatWithTokenCounting(defaultTokenCount: 42, isApproximate: true);

        var feature = fake.Features.Get<ITokenCountingFeature>()!;
        var count = await feature.CountTokensAsync("test");

        Assert.Multiple(() =>
        {
            Assert.That(count, Is.EqualTo(42));
            Assert.That(feature.IsApproximate, Is.True);
            Assert.That(fake.ReceivedTokenCountTexts[0], Is.EqualTo("test"));
        });
    }

    [Test]
    public async Task FakeResponses_ChatWithTokenCounting_DefaultsToExact()
    {
        var fake = FakeResponses.ChatWithTokenCounting();

        var feature = fake.Features.Get<ITokenCountingFeature>()!;
        var count = await feature.CountTokensAsync("hello");

        Assert.Multiple(() =>
        {
            Assert.That(count, Is.EqualTo(10));
            Assert.That(feature.IsApproximate, Is.False);
        });
    }
}
