using Cisharpai.Models;
using Cisharpai.Rag;
using Cisharpai.Rag.Chunking;
using Cisharpai.Rag.Embeddings;
using Cisharpai.Rag.Enrichment;
using Cisharpai.Rag.Models;
using Cisharpai.Testing;
using Microsoft.Extensions.DependencyInjection;
using static Cisharpai.Tests.Rag.Enrichment.ChunkTestHelpers;

namespace Cisharpai.Tests.Rag.Enrichment;

[TestFixture]
public class ContextualEnrichmentPipelineTests
{
    private static readonly string[] ExpectedComposedInput = ["sum-ab\n\nab", "sum-cd\n\ncd"];
    private static readonly string[] ExpectedPlainInput = ["ab", "cd"];

    [Test]
    public async Task Pipeline_EnrichesPerDocumentAndEmbedsSummaryPlusText()
    {
        var embeddings = new FakeEmbeddingClient { DefaultResponse = Response(2) };
        var enricher = new FakeChunkEnricher { SummaryFactory = (_, chunk) => "sum-" + chunk.Text };
        var pipeline = new RagIngestionPipeline(
            new FixedSizeChunker(new() { ChunkSize = 2, Overlap = 0 }),
            new BulkEmbeddingProcessor(embeddings, new() { MaxBatchItems = 2 }),
            enricher);

        var batches = await CollectBatches(pipeline.IngestAsync(new[] { new RagDocument("a", "abcd") }));

        Assert.Multiple(() =>
        {
            Assert.That(enricher.ReceivedContexts, Is.EqualTo(new[] { new EnrichmentContext("a", "abcd") }));
            Assert.That(embeddings.ReceivedRequests.Single().Input, Is.EqualTo(ExpectedComposedInput));
            var chunks = batches.SelectMany(b => b.Chunks).ToList();
            Assert.That(chunks.Select(c => c.Text), Is.EqualTo(ExpectedPlainInput), "original text is preserved");
            Assert.That(chunks.Select(c => c.Enrichments?.ContextSummary), Is.EqualTo(new[] { "sum-ab", "sum-cd" }));
        });
    }

    [Test]
    public async Task Pipeline_CallsEnricherOncePerDocument()
    {
        var embeddings = new FakeEmbeddingClient { DefaultResponse = Response(4) };
        var enricher = new FakeChunkEnricher();
        var pipeline = new RagIngestionPipeline(
            new FixedSizeChunker(new() { ChunkSize = 2, Overlap = 0 }),
            new BulkEmbeddingProcessor(embeddings, new() { MaxBatchItems = 4 }),
            enricher);

        await CollectBatches(pipeline.IngestAsync(new[] { new RagDocument("a", "abcd"), new RagDocument("b", "efgh") }));

        Assert.That(enricher.ReceivedContexts.Select(c => c.DocumentId), Is.EqualTo(new[] { "a", "b" }));
        Assert.That(embeddings.ReceivedRequests.Single().Input, Is.EqualTo(new[] { "ab", "cd", "ef", "gh" }));
    }

    [Test]
    public async Task Processor_TextOnlyComposerIgnoresEnrichments()
    {
        var embeddings = new FakeEmbeddingClient { DefaultResponse = Response(2) };
        var processor = new BulkEmbeddingProcessor(embeddings, new()
        {
            EmbeddingTextComposer = ChunkEmbeddingText.TextOnly
        });

        await CollectBatches(processor.EmbedAsync(EnrichedChunks()));

        Assert.That(embeddings.ReceivedRequests.Single().Input, Is.EqualTo(ExpectedPlainInput));
    }

    [Test]
    public async Task Processor_CustomComposerIsUsedForInputAndTokenEstimation()
    {
        var embeddings = new FakeEmbeddingClient { DefaultResponse = Response(1) };
        var estimated = new List<string>();
        var processor = new BulkEmbeddingProcessor(embeddings, new()
        {
            EmbeddingTextComposer = c => $"[{c.Enrichments?.ContextSummary}] {c.Text}",
            MaxBatchTokens = 100,
            TokenEstimator = s => { estimated.Add(s); return 1; }
        });

        await CollectBatches(processor.EmbedAsync(EnrichedChunks().Take(1)));

        Assert.That(embeddings.ReceivedRequests.Single().Input, Is.EqualTo(new[] { "[sum-ab] ab" }));
        Assert.That(estimated, Is.EqualTo(new[] { "[sum-ab] ab" }));
    }

    [Test]
    public async Task Processor_ComposerCalledOncePerChunkAcrossTokenBudgetCarryover()
    {
        var embeddings = new FakeEmbeddingClient();
        embeddings.EnqueueResponse(Response(1));
        embeddings.EnqueueResponse(Response(1));
        var composerCallCount = 0;
        var processor = new BulkEmbeddingProcessor(embeddings, new()
        {
            EmbeddingTextComposer = c =>
            {
                Interlocked.Increment(ref composerCallCount);
                return $"[{c.Enrichments?.ContextSummary}] {c.Text}";
            },
            MaxBatchTokens = 15,
            TokenEstimator = s => s.Length,
            MaxBatchItems = 10
        });

        await CollectBatches(processor.EmbedAsync(EnrichedChunks()));

        Assert.Multiple(() =>
        {
            Assert.That(composerCallCount, Is.EqualTo(2), "composer must be called exactly once per chunk");
            Assert.That(embeddings.ReceivedRequests, Has.Count.EqualTo(2), "chunks split across two batches by token budget");
            Assert.That(embeddings.ReceivedRequests[0].Input, Is.EqualTo(new[] { "[sum-ab] ab" }));
            Assert.That(embeddings.ReceivedRequests[1].Input, Is.EqualTo(new[] { "[sum-cd] cd" }));
        });
    }

    [Test]
    public void Processor_RejectsNullComposerAndNullComposedText()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new BulkEmbeddingProcessor(new FakeEmbeddingClient(), new() { EmbeddingTextComposer = null! }));

        var processor = new BulkEmbeddingProcessor(new FakeEmbeddingClient(), new() { EmbeddingTextComposer = _ => null! });
        Assert.ThrowsAsync<InvalidOperationException>(() => CollectBatches(processor.EmbedAsync(EnrichedChunks())));
    }

    [Test]
    public void DefaultComposer_UsesTextWhenSummaryMissingOrEmpty()
    {
        var plain = new TextChunk("a", 0, 0, 2, "ab");
        Assert.Multiple(() =>
        {
            Assert.That(ChunkEmbeddingText.Default(plain), Is.EqualTo("ab"));
            Assert.That(ChunkEmbeddingText.Default(plain with { Enrichments = new ChunkEnrichments() }), Is.EqualTo("ab"));
            Assert.That(ChunkEmbeddingText.Default(plain with { Enrichments = new ChunkEnrichments { ContextSummary = "" } }), Is.EqualTo("ab"));
            Assert.That(ChunkEmbeddingText.Default(plain with { Enrichments = new ChunkEnrichments { ContextSummary = "s" } }), Is.EqualTo("s\n\nab"));
        });
    }

    [Test]
    public async Task AddContextualEnrichment_WiresEnricherIntoPipeline()
    {
        var chat = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("ctx") };
        var embeddings = new FakeEmbeddingClient { DefaultResponse = Response(2) };
        var services = new ServiceCollection();
        services.AddSingleton<IEmbeddingClient>(embeddings);
        services.AddSingleton<IChatCompletionClient>(chat);
        services.AddCisharpaiRag(options =>
        {
            options.Chunking.ChunkSize = 2;
            options.Chunking.Overlap = 0;
        });
        services.AddContextualEnrichment(options => options.Model = "enrich-model");
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        Assert.That(scope.ServiceProvider.GetRequiredService<IChunkEnricher>(), Is.InstanceOf<ContextualChunkEnricher>());
        await CollectBatches(scope.ServiceProvider.GetRequiredService<IRagIngestionPipeline>()
            .IngestAsync(new[] { new RagDocument("a", "abcd") }));

        Assert.That(chat.ReceivedRequests, Has.Count.EqualTo(2));
        Assert.That(chat.ReceivedRequests[0].Model, Is.EqualTo("enrich-model"));
        Assert.That(embeddings.ReceivedRequests.Single().Input, Is.EqualTo(new[] { "ctx\n\nab", "ctx\n\ncd" }));
    }

    [Test]
    public async Task AddContextualEnrichment_UsesKeyedChatClientFactory()
    {
        var selected = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("ctx") };
        var other = new FakeChatCompletionClient(FakeChatFeatures.None);
        var services = new ServiceCollection();
        services.AddSingleton<IEmbeddingClient>(new FakeEmbeddingClient { DefaultResponse = Response(2) });
        services.AddSingleton<IChatCompletionClient>(other);
        services.AddKeyedSingleton<IChatCompletionClient>("enrichment-model", selected);
        services.AddContextualEnrichment(sp => sp.GetRequiredKeyedService<IChatCompletionClient>("enrichment-model"));
        services.AddCisharpaiRag(options =>
        {
            options.Chunking.ChunkSize = 2;
            options.Chunking.Overlap = 0;
        });
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        await CollectBatches(scope.ServiceProvider.GetRequiredService<IRagIngestionPipeline>()
            .IngestAsync(new[] { new RagDocument("a", "abcd") }));

        Assert.That(selected.CallCount, Is.EqualTo(2));
        Assert.That(other.CallCount, Is.Zero);
    }

    [Test]
    public void AddContextualEnrichment_ValidatesOptionsAtRegistration()
    {
        var services = new ServiceCollection();
        Assert.Throws<ArgumentException>(() =>
            services.AddContextualEnrichment(options => options.ChunkPromptTemplate = "{context}"));
        Assert.Throws<ArgumentNullException>(() =>
            services.AddContextualEnrichment((Func<IServiceProvider, IChatCompletionClient>)null!));
    }

    [Test]
    public async Task AddCisharpaiRag_WithoutEnricherKeepsPlainIngestion()
    {
        var embeddings = new FakeEmbeddingClient { DefaultResponse = Response(2) };
        var services = new ServiceCollection();
        services.AddSingleton<IEmbeddingClient>(embeddings);
        services.AddCisharpaiRag(options =>
        {
            options.Chunking.ChunkSize = 2;
            options.Chunking.Overlap = 0;
        });
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        await CollectBatches(scope.ServiceProvider.GetRequiredService<IRagIngestionPipeline>()
            .IngestAsync(new[] { new RagDocument("a", "abcd") }));

        Assert.That(embeddings.ReceivedRequests.Single().Input, Is.EqualTo(ExpectedPlainInput));
    }

    [Test]
    public async Task FakeChunkEnricher_PassesThroughByDefaultAndCaptures()
    {
        var fake = new FakeChunkEnricher();
        var chunk = new TextChunk("a", 0, 0, 2, "ab");

        var result = await Collect(fake.EnrichAsync(new EnrichmentContext("a", "ab"), ToAsync([chunk])));

        Assert.That(result, Is.EqualTo(new[] { chunk }));
        Assert.That(fake.ReceivedChunks, Is.EqualTo(new[] { chunk }));
        Assert.That(fake.CallCount, Is.EqualTo(1));
        fake.Reset();
        Assert.That(fake.CallCount, Is.Zero);
        Assert.That(fake.ReceivedChunks, Is.Empty);
    }

    private static TextChunk[] EnrichedChunks() =>
    [
        new("a", 0, 0, 2, "ab") { Enrichments = new ChunkEnrichments { ContextSummary = "sum-ab" } },
        new("a", 1, 2, 4, "cd") { Enrichments = new ChunkEnrichments { ContextSummary = "sum-cd" } }
    ];

    private static EmbeddingResponse Response(int count) =>
        new(Enumerable.Range(0, count).Select(i => new[] { (float)i, 1f }).ToArray(), null, "fake", count);

    private static async Task<List<EmbeddingBatchResult>> CollectBatches(IAsyncEnumerable<EmbeddingBatchResult> source)
    {
        var results = new List<EmbeddingBatchResult>();
        await foreach (var result in source) results.Add(result);
        return results;
    }
}
