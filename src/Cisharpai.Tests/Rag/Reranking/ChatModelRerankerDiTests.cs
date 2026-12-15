using Cisharpai.Rag;
using Cisharpai.Rag.Reranking;
using Cisharpai.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Cisharpai.Tests.Rag.Reranking;

[TestFixture]
public sealed class ChatModelRerankerDiTests
{
    [Test]
    public void AddChatModelReranker_WithFactory_ResolvesAsChatModelReranker()
    {
        var services = new ServiceCollection();
        var fake = new FakeChatCompletionClient();
        services.AddChatModelReranker(_ => fake);

        var provider = services.BuildServiceProvider();
        var reranker = provider.GetRequiredService<IRerankerClient>();

        Assert.That(reranker, Is.InstanceOf<ChatModelReranker>());
    }

    [Test]
    public void AddChatModelReranker_WithOptions_AppliesConfiguration()
    {
        var services = new ServiceCollection();
        var fake = new FakeChatCompletionClient();
        services.AddChatModelReranker(_ => fake, opts =>
        {
            opts.Model = "custom-model";
            opts.Temperature = 0.5;
        });

        var provider = services.BuildServiceProvider();
        var reranker = provider.GetRequiredService<IRerankerClient>();

        Assert.That(reranker, Is.InstanceOf<ChatModelReranker>());
    }

    [Test]
    public void AddChatModelReranker_DefaultOverload_ResolvesFromContainer()
    {
        var services = new ServiceCollection();
        var fake = new FakeChatCompletionClient();
        services.AddSingleton<IChatCompletionClient>(fake);
        services.AddChatModelReranker();

        var provider = services.BuildServiceProvider();
        var reranker = provider.GetRequiredService<IRerankerClient>();

        Assert.That(reranker, Is.InstanceOf<ChatModelReranker>());
    }

    [Test]
    public void AddChatModelReranker_DoesNotOverrideExistingRegistration()
    {
        var services = new ServiceCollection();
        var explicitReranker = new FakeRerankerClient();
        services.AddSingleton<IRerankerClient>(explicitReranker);
        services.AddChatModelReranker(_ => new FakeChatCompletionClient());

        var provider = services.BuildServiceProvider();
        var reranker = provider.GetRequiredService<IRerankerClient>();

        Assert.That(reranker, Is.SameAs(explicitReranker));
    }
}
