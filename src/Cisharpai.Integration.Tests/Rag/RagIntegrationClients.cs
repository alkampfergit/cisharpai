using Cisharpai.Models;
using Cisharpai.OpenAi;
using Cisharpai.Rag;
using Cisharpai.Rag.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Cisharpai.Integration.Tests.Rag;

/// <summary>
/// Shared real-provider clients and corpus for the RAG integration tests.
/// OpenAI is the backend: the RAG components are provider-agnostic, and
/// OpenAI supports JSON output, grounded chat, embeddings and hosted retrieval.
/// </summary>
internal static class RagIntegrationClients
{
    public const string ChatModel = "gpt-4.1-mini";
    /// <summary>OpenAI native grounded chat (used by the RAG pipeline) requires a GPT-5 model.</summary>
    public const string GroundedChatModel = "gpt-5-mini";
    public const string EmbeddingModel = "text-embedding-3-small";

    public static readonly RagDocument[] Corpus =
    [
        new("nevada", "Carson City is the capital city of the American state of Nevada. It is named after the frontiersman Kit Carson."),
        new("france", "Paris is the capital and most populous city of France. The city hosts the French government and parliament."),
        new("louvre", "The Louvre is the world's most-visited museum. It is located in Paris and houses the Mona Lisa."),
        new("photosynthesis", "Photosynthesis is the process by which green plants use sunlight, water and carbon dioxide to produce glucose and oxygen."),
    ];

    public static string GetOpenAiApiKey()
    {
        DotEnv.Load();
        var apiKey = Environment.GetEnvironmentVariable(DotEnv.OpenAiTestApiKey);
        Assert.That(apiKey, Is.Not.Null.And.Not.Empty,
            $"Environment variable {DotEnv.OpenAiTestApiKey} must be set.");
        return apiKey!;
    }

    /// <summary>Builds a provider with an OpenAI chat client (default model set) and embedding client.</summary>
    public static ServiceProvider CreateOpenAiProvider()
    {
        var apiKey = GetOpenAiApiKey();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOpenAiClient(options =>
        {
            options.ApiKey = apiKey;
            options.DefaultModel = ChatModel;
        });
        services.AddOpenAiEmbeddingClient(options => { options.ApiKey = apiKey; });
        return services.BuildServiceProvider();
    }

    /// <summary>Embeds the corpus (one chunk per document) into a fresh <see cref="InMemoryRetriever"/>.</summary>
    public static async Task<InMemoryRetriever> CreatePopulatedRetrieverAsync(IEmbeddingClient embeddingClient)
    {
        var response = await embeddingClient.GetEmbeddingsAsync(new EmbeddingRequest(
            Input: Corpus.Select(d => d.Text).ToList(),
            Model: EmbeddingModel,
            InputType: EmbeddingInputType.Document));

        Assert.That(response.IsSuccess, Is.True, $"Embedding failed: {response.ErrorMessage}");

        var retriever = new InMemoryRetriever(embeddingClient, EmbeddingModel);
        for (var i = 0; i < Corpus.Length; i++)
        {
            var doc = Corpus[i];
            retriever.Add(new TextChunk(doc.Id, 0, 0, doc.Text.Length, doc.Text), response.Embeddings[i]);
        }

        return retriever;
    }
}
