using Cisharpai.Models;
using Cisharpai.Rag;
using Cisharpai.Rag.Chunking;
using Cisharpai.Rag.Embeddings;
using Cisharpai.Rag.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Cisharpai.Integration.Tests.Rag;

/// <summary>
/// End-to-end ingestion against real embeddings: chunk → bulk embed → in-memory retrieval.
/// </summary>
public sealed class RagIngestionIntegrationTests
{
    private ServiceProvider _provider = null!;
    private IEmbeddingClient _embeddingClient = null!;

    [OneTimeSetUp]
    public void SetUp()
    {
        _provider = RagIntegrationClients.CreateOpenAiProvider();
        _embeddingClient = _provider.GetRequiredService<IEmbeddingClient>();
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _provider.DisposeAsync();

    [Test]
    public async Task IngestAsync_EmbedsEveryChunkInSmallBatches()
    {
        var pipeline = new RagIngestionPipeline(
            new FixedSizeChunker(new FixedSizeChunkerOptions { ChunkSize = 60, Overlap = 10 }),
            new BulkEmbeddingProcessor(_embeddingClient, new BulkEmbeddingOptions
            {
                Model = RagIntegrationClients.EmbeddingModel,
                MaxBatchItems = 3,
            }));

        var batches = new List<EmbeddingBatchResult>();
        await foreach (var batch in pipeline.IngestAsync(RagIntegrationClients.Corpus))
            batches.Add(batch);

        Assert.That(batches, Has.Count.GreaterThan(1));
        Assert.That(batches, Has.All.Matches<EmbeddingBatchResult>(b => b.IsSuccess), batches.FirstOrDefault(b => !b.IsSuccess)?.ErrorMessage);
        Assert.That(batches.Select(b => b.BatchIndex), Is.Ordered.Ascending);

        var items = batches.SelectMany(b => b.Items).ToList();
        Assert.That(items.Select(i => i.Chunk.DocumentId).Distinct(),
            Is.EquivalentTo(RagIntegrationClients.Corpus.Select(d => d.Id)));
        var dimensions = items[0].Vector.Length;
        Assert.That(dimensions, Is.GreaterThan(0));
        Assert.That(items, Has.All.Matches<ChunkEmbedding>(i => i.Vector.Length == dimensions));
    }

    [Test]
    public async Task IngestThenRetrieve_FindsTheRelevantDocument()
    {
        var pipeline = new RagIngestionPipeline(
            new FixedSizeChunker(new FixedSizeChunkerOptions { ChunkSize = 200, Overlap = 0 }),
            new BulkEmbeddingProcessor(_embeddingClient, new BulkEmbeddingOptions
            {
                Model = RagIntegrationClients.EmbeddingModel,
            }));

        var retriever = new InMemoryRetriever(_embeddingClient, RagIntegrationClients.EmbeddingModel);
        await foreach (var batch in pipeline.IngestAsync(RagIntegrationClients.Corpus))
        {
            Assert.That(batch.IsSuccess, Is.True, batch.ErrorMessage);
            retriever.AddRange(batch.Items);
        }

        var results = await retriever.RetrieveAsync(
            "How do plants make glucose?", new RetrievalOptions { TopK = 2 });

        Assert.That(results, Has.Count.EqualTo(2));
        Assert.That(results[0].Chunk.DocumentId, Is.EqualTo("photosynthesis"));
        Assert.That(results.Select(r => r.Score), Is.Ordered.Descending);
    }

    [Test]
    public async Task Retrieve_MinScoreFilterAppliesWithRealEmbeddings()
    {
        var retriever = await RagIntegrationClients.CreatePopulatedRetrieverAsync(_embeddingClient);

        var results = await retriever.RetrieveAsync(
            "What is the capital of France?", new RetrievalOptions { TopK = 4, MinScore = 0.3 });

        Assert.That(results, Is.Not.Empty);
        Assert.That(results[0].Chunk.DocumentId, Is.EqualTo("france"));
        Assert.That(results, Has.All.Matches<Cisharpai.Rag.Packing.ScoredChunk>(r => r.Score >= 0.3));
    }

    [Test]
    public async Task SemanticChunker_SplitsUnrelatedTopicsWithRealEmbeddings()
    {
        var processor = new BulkEmbeddingProcessor(_embeddingClient, new BulkEmbeddingOptions
        {
            Model = RagIntegrationClients.EmbeddingModel,
            InputType = EmbeddingInputType.Document,
        });
        var chunker = new SemanticChunker(processor, new SemanticChunkerOptions
        {
            Strategy = SemanticThresholdStrategy.Percentile,
            BreakPercentile = 25f,
        });

        const string text =
            "Paris is the capital of France. The city hosts the French parliament. " +
            "Paris is famous for the Eiffel Tower. " +
            "Photosynthesis happens in plant leaves. Chlorophyll absorbs sunlight. " +
            "Plants release oxygen as a by-product.";

        var chunks = new List<TextChunk>();
        await foreach (var chunk in chunker.ChunkAsync(new RagDocument("mixed", text)))
            chunks.Add(chunk);

        Assert.That(chunks, Has.Count.GreaterThan(1));
        Assert.That(chunks, Has.All.Matches<TextChunk>(c => text.Substring(c.StartOffset, c.EndOffset - c.StartOffset) == c.Text));
        Assert.That(chunks[^1].Text, Does.Contain("oxygen"));
        Assert.That(chunks[0].Text, Does.Not.Contain("Chlorophyll"));
    }
}
