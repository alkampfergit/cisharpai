using Cisharpai.Models;
using Cisharpai.OpenAi;
using Cisharpai.Rag;
using Microsoft.Extensions.DependencyInjection;

namespace Cisharpai.Integration.Tests.Rag;

public sealed class ChatModelRerankerIntegrationTests
{
    private static readonly string[] Documents =
    [
        "Carson City is the capital city of the American state of Nevada.",
        "Paris is the capital and most populous city of France.",
        "Photosynthesis converts sunlight into chemical energy in plants.",
        "Washington, D.C. is the capital of the United States."
    ];

    private const string Query = "What is the capital of France?";
    private const int ParisIndex = 1;

    private static ServiceProvider CreateProvider()
    {
        var apiKey = RagIntegrationClients.GetOpenAiApiKey();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOpenAiClient(options =>
        {
            options.ApiKey = apiKey;
            options.DefaultModel = RagIntegrationClients.ChatModel;
        });
        services.AddChatModelReranker();
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task RerankAsync_RanksTheMostRelevantDocumentFirst()
    {
        await using var provider = CreateProvider();
        var reranker = provider.GetRequiredService<IRerankerClient>();

        var response = await reranker.RerankAsync(new RerankRequest(
            Query: Query,
            Documents: Documents,
            IncludeRawResponse: true));

        Assert.That(response.IsSuccess, Is.True, $"Request failed: {response.ErrorMessage}");
        Assert.That(response.Results, Is.Not.Empty);
        Assert.That(response.Results[0].Index, Is.EqualTo(ParisIndex));
        Assert.That(response.Results.Select(r => r.RelevanceScore), Is.Ordered.Descending);
        Assert.That(response.Results.Select(r => r.RelevanceScore), Has.All.InRange(0.0, 1.0));
        Assert.That(response.Results.Select(r => r.Index), Is.Unique);
    }

    [Test]
    public async Task RerankAsync_TopN_LimitsResults()
    {
        await using var provider = CreateProvider();
        var reranker = provider.GetRequiredService<IRerankerClient>();

        var response = await reranker.RerankAsync(new RerankRequest(
            Query: Query,
            Documents: Documents,
            TopN: 2));

        Assert.That(response.IsSuccess, Is.True, $"Request failed: {response.ErrorMessage}");
        Assert.That(response.Results, Has.Count.EqualTo(2));
        Assert.That(response.Results[0].Index, Is.EqualTo(ParisIndex));
    }
}
