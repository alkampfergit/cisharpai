using Cisharpai.Features.Chat;
using Cisharpai.Testing;

namespace Cisharpai.Tests.Features;

[TestFixture]
public sealed class TokenCountingFeatureTests
{
    [Test]
    public async Task CountTokensAsync_DelegatesToITokenCounter()
    {
        var counter = new FakeTokenCounter { DefaultCount = 42 };
        var feature = new TokenCountingFeature(counter);

        var result = await feature.CountTokensAsync("hello world");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(42));
            Assert.That(counter.CallCount, Is.EqualTo(1));
            Assert.That(counter.ReceivedTexts[0], Is.EqualTo("hello world"));
        });
    }

    [Test]
    public void IsApproximate_DefaultsToFalse()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        var feature = new TokenCountingFeature(counter);

        Assert.That(feature.IsApproximate, Is.False);
    }

    [Test]
    public void IsApproximate_CanBeSetToTrue()
    {
        var counter = new FakeTokenCounter { DefaultCount = 1 };
        var feature = new TokenCountingFeature(counter, isApproximate: true);

        Assert.That(feature.IsApproximate, Is.True);
    }

    [Test]
    public void Constructor_NullCounter_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new TokenCountingFeature(null!));
    }

    [Test]
    public async Task CountTokensAsync_PassesThroughToCounter()
    {
        var counter = new FakeTokenCounter();
        counter.EnqueueCount(10);
        counter.EnqueueCount(20);

        var feature = new TokenCountingFeature(counter);

        var first = await feature.CountTokensAsync("first");
        var second = await feature.CountTokensAsync("second");

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(10));
            Assert.That(second, Is.EqualTo(20));
            Assert.That(counter.ReceivedTexts[0], Is.EqualTo("first"));
            Assert.That(counter.ReceivedTexts[1], Is.EqualTo("second"));
        });
    }
}
