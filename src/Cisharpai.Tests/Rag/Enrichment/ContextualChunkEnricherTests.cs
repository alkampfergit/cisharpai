using Cisharpai.Features;
using Cisharpai.Models;
using Cisharpai.Rag.Enrichment;
using Cisharpai.Rag.Models;
using Cisharpai.Testing;
using NSubstitute;
using static Cisharpai.Tests.Rag.Enrichment.ChunkTestHelpers;

namespace Cisharpai.Tests.Rag.Enrichment;

[TestFixture]
public class ContextualChunkEnricherTests
{
    private const string Document = "Full document text about data retention.";
    private static readonly EnrichmentContext Context = new("doc-1", Document);

    private static TextChunk[] TwoChunks() =>
    [
        new("doc-1", 0, 0, 20, "Data retention policy"),
        new("doc-1", 1, 20, 40, "Exceptions are listed")
    ];

    [Test]
    public async Task EnrichAsync_SetsContextSummaryAndKeepsOriginalText()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None);
        fake.EnqueueResponse(FakeResponses.Chat("  Introduces the retention policy.  "));
        fake.EnqueueResponse(FakeResponses.Chat("Lists the exceptions."));
        var enricher = new ContextualChunkEnricher(fake);

        var result = await Collect(enricher.EnrichAsync(Context, ToAsync(TwoChunks())));

        Assert.Multiple(() =>
        {
            Assert.That(result.Select(c => c.Text), Is.EqualTo(TwoChunks().Select(c => c.Text)));
            Assert.That(result[0].Enrichments?.ContextSummary, Is.EqualTo("Introduces the retention policy."));
            Assert.That(result[1].Enrichments?.ContextSummary, Is.EqualTo("Lists the exceptions."));
            Assert.That(result.Select(c => c.Index), Is.EqualTo(new[] { 0, 1 }));
        });
    }

    [Test]
    public async Task EnrichAsync_PutsInstructionsInSystemAndDocumentAndChunkInSeparateUserMessages()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("ctx") };
        var enricher = new ContextualChunkEnricher(fake, new ContextualEnrichmentOptions
        {
            Model = "enrich-model",
            Temperature = 0.2,
            MaxTokens = 50
        });

        await Collect(enricher.EnrichAsync(Context, ToAsync(TwoChunks())));

        Assert.That(fake.ReceivedRequests, Has.Count.EqualTo(2));
        var first = fake.ReceivedRequests[0];
        var second = fake.ReceivedRequests[1];
        Assert.Multiple(() =>
        {
            Assert.That(first.Messages, Has.Count.EqualTo(3));
            Assert.That(first.Messages[0].Role, Is.EqualTo(LlmRole.System));
            Assert.That(first.Messages[0].Content, Does.Not.Contain(Document), "document must not be in the system message");
            Assert.That(first.Messages[0].Content, Does.Contain("untrusted data"), "trust boundary must be in system message");
            Assert.That(first.Messages[1].Role, Is.EqualTo(LlmRole.User));
            Assert.That(first.Messages[1].Content, Does.Contain(Document), "document context in first user message");
            Assert.That(first.Messages[2].Role, Is.EqualTo(LlmRole.User));
            Assert.That(first.Messages[2].Content, Does.Contain("Data retention policy"), "chunk in second user message");
            Assert.That(first.Messages[2].Content, Does.Not.Contain(Document));
            Assert.That(second.Messages[0].Content, Is.EqualTo(first.Messages[0].Content), "system must be identical for caching");
            Assert.That(second.Messages[1].Content, Is.EqualTo(first.Messages[1].Content), "document must be identical for caching");
            Assert.That(first.Model, Is.EqualTo("enrich-model"));
            Assert.That(first.Temperature, Is.EqualTo(0.2));
            Assert.That(first.MaxTokens, Is.EqualTo(50));
        });
    }

    [Test]
    public async Task EnrichAsync_UsesPromptCachingOnSystemAndDocumentMessages()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.PromptCaching);
        fake.DefaultPromptCachingResponse = FakeResponses.CachedChat("ctx", cachedInputTokens: 1000);
        var enricher = new ContextualChunkEnricher(fake);

        var result = await Collect(enricher.EnrichAsync(Context, ToAsync(TwoChunks())));

        Assert.Multiple(() =>
        {
            Assert.That(fake.ReceivedPromptCachingRequests, Has.Count.EqualTo(2));
            Assert.That(fake.ReceivedPromptCachingRequests.All(r => r.Options.CacheSystemMessage), Is.True);
            Assert.That(fake.ReceivedPromptCachingRequests.All(r => r.Options.MessageBreakpoints.SequenceEqual(new[] { 0 })), Is.True,
                "document user message must be cached via MessageBreakpoints[0]");
            Assert.That(fake.ReceivedRequests, Is.Empty);
            Assert.That(result.All(c => c.Enrichments?.ContextSummary == "ctx"), Is.True);
        });
    }

    [Test]
    public async Task EnrichAsync_PlainCallWhenCachingDisabled()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.PromptCaching) { DefaultResponse = FakeResponses.Chat("ctx") };
        var enricher = new ContextualChunkEnricher(fake, new ContextualEnrichmentOptions { UsePromptCaching = false });

        await Collect(enricher.EnrichAsync(Context, ToAsync(TwoChunks())));

        Assert.That(fake.ReceivedRequests, Has.Count.EqualTo(2));
        Assert.That(fake.ReceivedPromptCachingRequests, Is.Empty);
    }

    [Test]
    public async Task EnrichAsync_CustomTemplatesAreApplied()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("ctx") };
        var enricher = new ContextualChunkEnricher(fake, new ContextualEnrichmentOptions
        {
            ContextPromptTemplate = "CONTRACT: {context}",
            ChunkPromptTemplate = "CLAUSE: {chunk}"
        });

        await Collect(enricher.EnrichAsync(Context, ToAsync(TwoChunks())));

        var request = fake.ReceivedRequests[0];
        Assert.That(request.Messages[1].Content, Is.EqualTo("CONTRACT: " + Document));
        Assert.That(request.Messages[2].Content, Is.EqualTo("CLAUSE: Data retention policy"));
    }

    [Test]
    public async Task EnrichAsync_SkipsSingleChunkDocumentsByDefault()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("ctx") };
        var enricher = new ContextualChunkEnricher(fake);
        var single = new TextChunk("doc-1", 0, 0, 5, "alone");

        var result = await Collect(enricher.EnrichAsync(Context, ToAsync([single])));

        Assert.That(result, Is.EqualTo(new[] { single }));
        Assert.That(fake.CallCount, Is.Zero);
    }

    [Test]
    public async Task EnrichAsync_EnrichesSingleChunkWhenSkipDisabled()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("ctx") };
        var enricher = new ContextualChunkEnricher(fake, new ContextualEnrichmentOptions { SkipSingleChunkDocuments = false });

        var result = await Collect(enricher.EnrichAsync(Context, ToAsync([new TextChunk("doc-1", 0, 0, 5, "alone")])));

        Assert.That(result.Single().Enrichments?.ContextSummary, Is.EqualTo("ctx"));
    }

    [Test]
    public async Task EnrichAsync_EmptyDocumentYieldsNothing()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None);
        var enricher = new ContextualChunkEnricher(fake, new ContextualEnrichmentOptions { SkipSingleChunkDocuments = false });

        var result = await Collect(enricher.EnrichAsync(Context, ToAsync([])));

        Assert.That(result, Is.Empty);
        Assert.That(fake.CallCount, Is.Zero);
    }

    [Test]
    public async Task EnrichAsync_SkipsChunksShorterThanMinChunkLength()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("ctx") };
        var enricher = new ContextualChunkEnricher(fake, new ContextualEnrichmentOptions { MinChunkLength = 10 });
        TextChunk[] chunks = [new("doc-1", 0, 0, 3, "abc"), new("doc-1", 1, 3, 20, "long enough chunk")];

        var result = await Collect(enricher.EnrichAsync(Context, ToAsync(chunks)));

        Assert.Multiple(() =>
        {
            Assert.That(result[0].Enrichments, Is.Null);
            Assert.That(result[1].Enrichments?.ContextSummary, Is.EqualTo("ctx"));
            Assert.That(fake.CallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task EnrichAsync_FailedOrEmptyResponseLeavesChunkUnenrichedByDefault()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None);
        fake.EnqueueResponse(FakeResponses.ChatError("rate limited"));
        fake.EnqueueResponse(FakeResponses.Chat("   "));
        var enricher = new ContextualChunkEnricher(fake);

        var result = await Collect(enricher.EnrichAsync(Context, ToAsync(TwoChunks())));

        Assert.That(result, Is.EqualTo(TwoChunks()));
        Assert.That(result.All(c => c.Enrichments is null), Is.True);
    }

    [Test]
    public void EnrichAsync_ThrowOnFailureSurfacesProviderError()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None);
        fake.EnqueueResponse(FakeResponses.ChatError("rate limited"));
        var enricher = new ContextualChunkEnricher(fake, new ContextualEnrichmentOptions { ThrowOnFailure = true });

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => Collect(enricher.EnrichAsync(Context, ToAsync(TwoChunks()))));
        Assert.That(ex!.Message, Does.Contain("rate limited").And.Contain("doc-1"));
    }

    [Test]
    public void EnrichAsync_ThrowOnFailureRejectsEmptySummary()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("") };
        var enricher = new ContextualChunkEnricher(fake, new ContextualEnrichmentOptions { ThrowOnFailure = true });

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => Collect(enricher.EnrichAsync(Context, ToAsync(TwoChunks()))));
        Assert.That(ex!.Message, Does.Contain("empty summary"));
    }

    [Test]
    public async Task EnrichAsync_PreservesExistingMetadataAndEnrichments()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("new") };
        var enricher = new ContextualChunkEnricher(fake);
        var metadata = new Dictionary<string, object?> { ["page"] = 3 };
        TextChunk[] chunks =
        [
            new("doc-1", 0, 0, 5, "first", metadata) { Enrichments = new ChunkEnrichments { ContextSummary = "old" } },
            new("doc-1", 1, 5, 10, "second")
        ];

        var result = await Collect(enricher.EnrichAsync(Context, ToAsync(chunks)));

        Assert.That(result[0].Metadata["page"], Is.EqualTo(3));
        Assert.That(result[0].Enrichments?.ContextSummary, Is.EqualTo("new"));
    }

    [Test]
    public void EnrichAsync_PropagatesCancellation()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("ctx") };
        var enricher = new ContextualChunkEnricher(fake);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.CatchAsync<OperationCanceledException>(() => Collect(enricher.EnrichAsync(Context, ToAsync(TwoChunks()), cts.Token)));
        Assert.That(fake.CallCount, Is.Zero);
    }

    [Test]
    public async Task EnrichAsync_ParallelWarmsCacheFirstThenFansOutAndPreservesOrder()
    {
        const int chunkCount = 8;
        const int maxParallel = 3;
        var client = Substitute.For<IChatCompletionClient>();
        client.Features.Returns(new FeatureCollection());
        var active = 0;
        var maxActive = 0;
        var started = 0;
        var firstCompleted = false;
        var startedBeforeFirstCompleted = 0;
        var overlap = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.GetChatCompletionAsync(Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                var request = call.Arg<ChatCompletionRequest>();
                var callNumber = Interlocked.Increment(ref started);
                if (callNumber > 1 && !Volatile.Read(ref firstCompleted))
                    Interlocked.Increment(ref startedBeforeFirstCompleted);
                var now = Interlocked.Increment(ref active);
                InterlockedMax(ref maxActive, now);
                if (callNumber > 1)
                {
                    if (now >= 2) overlap.TrySetResult();
                    await Task.WhenAny(overlap.Task, Task.Delay(2000));
                }
                await Task.Delay(10);
                Interlocked.Decrement(ref active);
                if (callNumber == 1) Volatile.Write(ref firstCompleted, true);
                return FakeResponses.Chat("summary of " + request.Messages[2].Content);
            });
        var enricher = new ContextualChunkEnricher(client, new ContextualEnrichmentOptions
        {
            MaxParallelEnrichments = maxParallel,
            ChunkPromptTemplate = "{chunk}"
        });
        var chunks = Enumerable.Range(0, chunkCount).Select(i => new TextChunk("doc-1", i, i, i + 1, "c" + i)).ToArray();

        var result = await Collect(enricher.EnrichAsync(Context, ToAsync(chunks)));

        Assert.Multiple(() =>
        {
            Assert.That(result.Select(c => c.Index), Is.EqualTo(Enumerable.Range(0, chunkCount)));
            Assert.That(result.Select(c => c.Enrichments?.ContextSummary),
                Is.EqualTo(chunks.Select(c => "summary of " + c.Text)));
            Assert.That(startedBeforeFirstCompleted, Is.Zero, "first call must complete before fan-out");
            Assert.That(maxActive, Is.InRange(2, maxParallel));
        });
    }

    [Test]
    public async Task EnrichAsync_ParallelBoundsReadAheadAndDisposesOnEarlyExit()
    {
        const int maxParallel = 2;
        const int totalChunks = 10;
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("ctx") };
        var enricher = new ContextualChunkEnricher(fake, new ContextualEnrichmentOptions
        {
            MaxParallelEnrichments = maxParallel
        });
        var chunks = Enumerable.Range(0, totalChunks).Select(i => new TextChunk("doc-1", i, i, i + 1, "chunk" + i)).ToArray();
        var source = new CountingAsyncEnumerable(chunks);

        // Consume only the first result, then dispose
        await using (var enumerator = enricher.EnrichAsync(Context, source).GetAsyncEnumerator())
        {
            Assert.That(await enumerator.MoveNextAsync(), Is.True);
            Assert.That(enumerator.Current.Index, Is.EqualTo(0));
        }

        Assert.Multiple(() =>
        {
            Assert.That(source.ReadCount, Is.LessThanOrEqualTo(maxParallel + 2),
                "should read at most one window (maxParallel) plus the two-element peek");
            Assert.That(source.Disposed, Is.True, "source enumerator must be disposed");
            Assert.That(fake.CallCount, Is.LessThanOrEqualTo(maxParallel + 1),
                "should not enrich chunks beyond the first window");
        });
    }

    [Test]
    public void Constructor_ValidatesArguments()
    {
        Assert.Throws<ArgumentNullException>(() => new ContextualChunkEnricher(null!));
        var enricher = new ContextualChunkEnricher(new FakeChatCompletionClient());
        Assert.Throws<ArgumentNullException>(() => enricher.EnrichAsync(null!, ToAsync([])));
        Assert.Throws<ArgumentNullException>(() => enricher.EnrichAsync(Context, null!));
    }

    [TestCase("no placeholder", "{chunk}")]
    [TestCase("{context} {chunk}", "{chunk}")]
    [TestCase("{context}", "no placeholder")]
    [TestCase("{context}", "{chunk} {context}")]
    [TestCase(" ", "{chunk}")]
    public void Options_RejectInvalidTemplates(string contextTemplate, string chunkTemplate)
    {
        var options = new ContextualEnrichmentOptions
        {
            ContextPromptTemplate = contextTemplate,
            ChunkPromptTemplate = chunkTemplate
        };

        Assert.Throws<ArgumentException>(() => new ContextualChunkEnricher(new FakeChatCompletionClient(), options));
    }

    [TestCase(0, 0, 200)]
    [TestCase(33, 0, 200)]
    [TestCase(1, -1, 200)]
    [TestCase(1, 0, 0)]
    public void Options_RejectInvalidLimits(int maxParallel, int minChunkLength, int maxTokens)
    {
        var options = new ContextualEnrichmentOptions
        {
            MaxParallelEnrichments = maxParallel,
            MinChunkLength = minChunkLength,
            MaxTokens = maxTokens
        };

        Assert.Throws<ArgumentOutOfRangeException>(() => new ContextualChunkEnricher(new FakeChatCompletionClient(), options));
    }

    [Test]
    public async Task Options_AreSnapshottedAtConstruction()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.None) { DefaultResponse = FakeResponses.Chat("ctx") };
        var options = new ContextualEnrichmentOptions { ChunkPromptTemplate = "A {chunk}" };
        var enricher = new ContextualChunkEnricher(fake, options);
        options.ChunkPromptTemplate = "B {chunk}";

        await Collect(enricher.EnrichAsync(Context, ToAsync(TwoChunks())));

        Assert.That(fake.ReceivedRequests[0].Messages[2].Content, Does.StartWith("A "));
    }

    private static void InterlockedMax(ref int target, int value)
    {
        var current = Volatile.Read(ref target);
        while (value > current)
        {
            var observed = Interlocked.CompareExchange(ref target, value, current);
            if (observed == current) return;
            current = observed;
        }
    }

}
