using Cisharpai.Models;
using Cisharpai.Rag.Pipeline;
using Cisharpai.Rag.QueryTransformation;
using Microsoft.Extensions.DependencyInjection;

namespace Cisharpai.Integration.Tests.Rag;

public sealed class QueryTransformerIntegrationTests
{
    private ServiceProvider _provider = null!;
    private IChatCompletionClient _client = null!;

    [OneTimeSetUp]
    public void SetUp()
    {
        _provider = RagIntegrationClients.CreateOpenAiProvider();
        _client = _provider.GetRequiredService<IChatCompletionClient>();
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _provider.DisposeAsync();

    [Test]
    public async Task QueryRewriter_ReturnsSingleCleanQuery()
    {
        var transformer = new QueryRewriter(_client);

        var result = await transformer.TransformAsync(
            "um hey, so I was wondering, like, what's the capital city of France again?");

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0], Does.Contain("France").IgnoreCase);
        Assert.That(result[0], Does.Not.Contain("um hey"));
    }

    [Test]
    public async Task MultiQueryExpander_ReturnsOriginalPlusVariants()
    {
        const string query = "How do plants produce energy?";
        var transformer = new MultiQueryExpander(_client, variantCount: 3);

        var result = await transformer.TransformAsync(query);

        Assert.That(result, Does.Contain(query));
        Assert.That(result, Has.Count.InRange(2, 4));
        Assert.That(result, Has.All.Not.Empty);
        Assert.That(result, Is.Unique);
    }

    [Test]
    public async Task HydeTransformer_ReturnsHypotheticalPassage()
    {
        const string query = "What is photosynthesis?";
        var transformer = new HydeTransformer(_client);

        var result = await transformer.TransformAsync(query);

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0], Is.Not.EqualTo(query));
        Assert.That(result[0], Has.Length.GreaterThan(query.Length));
    }

    [Test]
    public async Task StepBackTransformer_ReturnsOriginalAndBroaderQuestion()
    {
        const string query = "Which museum in Paris houses the Mona Lisa?";
        var transformer = new StepBackTransformer(_client);

        var result = await transformer.TransformAsync(query);

        Assert.That(result, Has.Count.EqualTo(2));
        Assert.That(result, Does.Contain(query));
        Assert.That(result.Single(q => q != query), Is.Not.Empty);
    }

    [Test]
    public async Task CompositeQueryTransformer_ChainsRealTransformers()
    {
        var composite = new CompositeQueryTransformer(
            new QueryRewriter(_client),
            new StepBackTransformer(_client));

        var result = await composite.TransformAsync("hmm so which museum in Paris has the Mona Lisa?");

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(2));
        Assert.That(result, Has.All.Not.Empty);
    }

    [Test]
    public async Task ConversationQueryRewriter_ResolvesPronounsFromHistory()
    {
        var rewriter = new ConversationQueryRewriter(_client);
        IReadOnlyList<LlmMessage> history =
        [
            new(LlmRole.User, "Tell me about the Louvre."),
            new(LlmRole.Assistant, "The Louvre is the world's most-visited museum, located in Paris."),
        ];

        var rewritten = await rewriter.RewriteAsync("What famous painting does it house?", history);

        Assert.That(rewritten, Does.Contain("Louvre").IgnoreCase);
    }
}
