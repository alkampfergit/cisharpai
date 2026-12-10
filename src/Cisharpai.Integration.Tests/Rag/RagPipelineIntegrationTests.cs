using Cisharpai.Models;
using Cisharpai.Rag;
using Cisharpai.Rag.Pipeline;
using Cisharpai.Rag.QueryTransformation;
using Cisharpai.Rag.Reranking;
using Microsoft.Extensions.DependencyInjection;

namespace Cisharpai.Integration.Tests.Rag;

/// <summary>
/// Full retrieve → rerank → grounded chat flow against real OpenAI models.
/// </summary>
public sealed class RagPipelineIntegrationTests
{
    private ServiceProvider _provider = null!;
    private IChatCompletionClient _chatClient = null!;
    private InMemoryRetriever _retriever = null!;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        _provider = RagIntegrationClients.CreateOpenAiProvider();
        _chatClient = _provider.GetRequiredService<IChatCompletionClient>();
        _retriever = await RagIntegrationClients.CreatePopulatedRetrieverAsync(
            _provider.GetRequiredService<IEmbeddingClient>());
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _provider.DisposeAsync();

    [Test]
    public async Task AskAsync_AnswersFromRetrievedContext()
    {
        var pipeline = new RagPipelineBuilder()
            .WithRetriever(_retriever)
            .WithChatClient(_chatClient)
            .Build();

        var result = await pipeline.AskAsync(
            "Which museum houses the Mona Lisa?", new RagPipelineOptions { Model = RagIntegrationClients.GroundedChatModel, TopK = 2 });

        Assert.That(result.IsSuccess, Is.True, result.ErrorMessage);
        Assert.That(result.Answer, Does.Contain("Louvre").IgnoreCase);
        Assert.That(result.RetrievedChunks.Select(c => c.Chunk.DocumentId), Does.Contain("louvre"));
        Assert.That(result.PackedChunks, Is.Not.Empty);
    }

    [Test]
    public async Task AskAsync_WithRerankerAndQueryTransformer_RunsEveryStage()
    {
        var pipeline = new RagPipelineBuilder()
            .WithRetriever(_retriever)
            .WithQueryTransformer(new MultiQueryExpander(_chatClient, variantCount: 2))
            .WithReranker(new ChatModelReranker(_chatClient))
            .WithChatClient(_chatClient)
            .Build();

        var result = await pipeline.AskAsync(
            "What is the capital of France?", new RagPipelineOptions { Model = RagIntegrationClients.GroundedChatModel, TopK = 3, RerankerTopN = 2 });

        Assert.That(result.IsSuccess, Is.True, result.ErrorMessage);
        Assert.That(result.Answer, Does.Contain("Paris"));
        Assert.That(result.ExpandedQueries, Is.Not.Null.And.Count.GreaterThan(1));
        Assert.That(result.PackedChunks, Has.Count.LessThanOrEqualTo(2));
        Assert.That(result.PackedChunks[0].Chunk.DocumentId, Is.EqualTo("france"));
    }

    [Test]
    public async Task AskAsync_WithConversationHistory_RewritesFollowUpQuestion()
    {
        var pipeline = new RagPipelineBuilder()
            .WithRetriever(_retriever)
            .WithConversationRewriter(new ConversationQueryRewriter(_chatClient))
            .WithChatClient(_chatClient)
            .Build();

        var result = await pipeline.AskAsync("What painting is kept there?", new RagPipelineOptions
        {
            Model = RagIntegrationClients.GroundedChatModel,
            TopK = 2,
            ConversationHistory =
            [
                new LlmMessage(LlmRole.User, "Tell me about the Louvre."),
                new LlmMessage(LlmRole.Assistant, "The Louvre is a museum in Paris."),
            ],
        });

        Assert.That(result.IsSuccess, Is.True, result.ErrorMessage);
        Assert.That(result.RewrittenQuery, Does.Contain("Louvre").IgnoreCase);
        Assert.That(result.Answer, Does.Contain("Mona Lisa").IgnoreCase);
    }

    [Test]
    public async Task AskStreamingAsync_StreamsDeltasAndEndsWithFinalResult()
    {
        var pipeline = new RagPipelineBuilder()
            .WithRetriever(_retriever)
            .WithChatClient(_chatClient)
            .Build();

        var deltas = new System.Text.StringBuilder();
        RagResult? final = null;
        await foreach (var chunk in pipeline.AskStreamingAsync(
            "What is the capital of Nevada?", new RagPipelineOptions { Model = RagIntegrationClients.GroundedChatModel, TopK = 2 }))
        {
            deltas.Append(chunk.ContentDelta);
            if (chunk.FinalResult is not null)
                final = chunk.FinalResult;
        }

        Assert.That(final, Is.Not.Null);
        Assert.That(final!.IsSuccess, Is.True, final.ErrorMessage);
        Assert.That(deltas.ToString(), Does.Contain("Carson City"));
        Assert.That(final.RetrievedChunks.Select(c => c.Chunk.DocumentId), Does.Contain("nevada"));
    }
}
