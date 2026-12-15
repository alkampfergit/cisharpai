# RAG (Retrieval-Augmented Generation)

`Cisharpai.Rag` provides ingestion, retrieval, context packing, query transformation, evaluation, and a composable pipeline. Install `Cisharpai.Rag` alongside a provider package. For token-based chunking, also install `Cisharpai.Rag.Tokenizers`. For OpenAI hosted retrieval, also install `Cisharpai.Rag.OpenAi`.

## Chunking

Three built-in chunkers implement `ITextChunker`:

### FixedSizeChunker

Splits by Unicode scalar count with overlap:

```csharp
var chunker = new FixedSizeChunker(new FixedSizeChunkerOptions { ChunkSize = 1024, Overlap = 128 });
await foreach (var chunk in chunker.ChunkAsync(new RagDocument("doc1", text))) { }
```

### RecursiveChunker

Splits along structural boundaries (paragraph, line, sentence, word, hard cut):

```csharp
var chunker = new RecursiveChunker(new RecursiveChunkerOptions
{
    MaxChunkSize = 512,
    ChunkOverlap = 64,
    Separators = ["\n\n", "\n", ". ", " ", ""]
});
```

Supports token-based sizing with `TiktokenCounter`:

```csharp
var counter = new TiktokenCounter("gpt-4o");
var chunker = new RecursiveChunker(new RecursiveChunkerOptions
{
    MaxChunkSize = 256,
    ChunkOverlap = 32,
    TokenCounter = counter,
    TokenSlicerFromStart = counter.ToTokenSlicerFromStart(),
    TokenSlicerFromEnd = counter.ToTokenSlicerFromEnd()
});
```

### SemanticChunker

Splits where meaning shifts using embedding similarity:

```csharp
var chunker = new SemanticChunker(bulkProcessor, new SemanticChunkerOptions
{
    Strategy = SemanticThresholdStrategy.Percentile,
    BreakPercentile = 10f,
    MaxChunkCharacters = 8000
});
```

**Cost warning:** embeds the entire document at chunking time.

## Bulk Embedding

```csharp
var processor = new BulkEmbeddingProcessor(embeddingClient, new BulkEmbeddingOptions
{
    Model = "text-embedding-3-small",
    MaxBatchItems = 96,
    MaxBatchTokens = 8000,
    MaxConcurrency = 3
});

await foreach (var batch in processor.EmbedAsync(chunks))
{
    if (!batch.IsSuccess) { continue; }
    foreach (var item in batch.Items)
        Console.WriteLine($"{item.Chunk.DocumentId}:{item.Chunk.Index}");
}
```

Per-provider presets: `BulkEmbeddingOptions.ForProvider(EmbeddingProviderProfile.OpenAi)`.

## Ingestion Pipeline

Composes chunking + embedding:

```csharp
var pipeline = new RagIngestionPipeline(chunker, processor);
await foreach (var batch in pipeline.IngestAsync(documents)) { }
```

DI registration:

```csharp
services.AddCisharpaiRag(o => {
    o.Chunking.ChunkSize = 1024;
    o.Embedding.MaxBatchItems = 96;
    o.Embedding.ApplyProfile(EmbeddingProviderProfile.OpenAi);
});
```

## Retrieval

`IRetriever` is backend-agnostic — dense, sparse, hybrid, or hosted:

```csharp
IReadOnlyList<ScoredChunk> results = await retriever.RetrieveAsync(
    "What is the refund policy?",
    new RetrievalOptions { TopK = 5 });
```

`InMemoryRetriever` is a brute-force cosine-similarity demo/testing aid.

### Rank Fusion

Merge multiple retriever results:

```csharp
var fused = RankFusion.ReciprocalRank(new[] { denseResults, lexicalResults });
```

### Hosted Retrieval (OpenAI file_search)

Requires `Cisharpai.Rag.OpenAi`. Register after the OpenAI client:

```csharp
services.AddOpenAiClient(o => { o.ApiKey = "sk-..."; o.DefaultModel = "gpt-4.1"; });
services.AddOpenAiHostedRetrieval(o => { o.ApiKey = "sk-..."; });
```

Then retrieve via the feature:

```csharp
var feature = client.Features.Get<IHostedRetrievalFeature>()!;
IRetriever retriever = feature.ForStore("vs_my_store_id");
```

## Context Packing

Fits ranked chunks within a token budget:

```csharp
var packer = new ContextPacker(new TiktokenCounter("gpt-4o"));
var result = await packer.PackAsync(rankedChunks, new ContextPackingOptions
{
    TokenBudget = 4096,
    ReservedTokens = 500,
    UseLostInMiddleOrdering = true
});
```

## Query Transformation

LLM-powered query rewriting/expansion:

| Transformer | Purpose |
|------------|---------|
| `QueryRewriter` | Clean up conversational queries |
| `MultiQueryExpander` | Generate N variant queries |
| `HydeTransformer` | Hypothetical Document Embeddings |
| `StepBackTransformer` | Broader abstract questions |
| `CompositeQueryTransformer` | Chain multiple transformers |

```csharp
var rewriter = new QueryRewriter(chatClient);
var queries = await rewriter.TransformAsync("hey what about refunds?");
```

## RAG Pipeline

Composable orchestrator wiring the full flow:

```csharp
var pipeline = new RagPipelineBuilder()
    .WithQueryTransformer(new MultiQueryExpander(chatClient, variantCount: 3))
    .WithRetriever(vectorRetriever)
    .WithRetriever(bm25Retriever)
    .WithReranker(cohereReranker)
    .WithContextPacker(packer)
    .WithChatClient(chatClient)
    .Build();

var result = await pipeline.AskAsync("What is the refund policy?", new RagPipelineOptions
{
    TopK = 10, RerankerTopN = 5,
    PackingOptions = new ContextPackingOptions { TokenBudget = 4096 }
});

Console.WriteLine(result.Answer);
```

Supports conversation-aware rewriting and streaming via `AskStreamingAsync`.

## Evaluation

### LLM-as-Judge Scorers

```csharp
var groundedness = new GroundednessEvaluator(judgeClient);
var score = await groundedness.EvaluateAsync(question, answer, contexts);
// score.Score in [0, 1], score.Rationale
```

Four evaluators: `GroundednessEvaluator`, `AnswerRelevanceEvaluator`, `ContextPrecisionEvaluator`, `ContextRecallEvaluator`.

### Ranking Metrics (no model calls)

```csharp
double ndcg = RankingMetrics.Ndcg(retrieved, relevant);
double mrr = RankingMetrics.Mrr(retrieved, relevant);
double recall = RankingMetrics.RecallAtK(retrieved, relevant, k: 3);
```

## Testing

Use `FakeRetriever`, `FakeRagPipeline`, `FakeQueryTransformer`, `FakeTokenCounter`, `FakeHostedRetrievalFeature` from `Cisharpai.Testing`:

```csharp
var fakeRetriever = FakeResponses.Retriever(scoredChunks);
var fakePipeline = new FakeRagPipeline
{
    DefaultResponse = FakeResponses.RagAnswer("The answer.")
};
```

## See Also

- [Embeddings](embeddings.md) — provider embedding setup
- [Reranking](reranking.md) — `IRerankerClient` and `ChatModelReranker`
- [Grounded Chat](grounded-chat.md) — document grounding with citations
- [Testing](testing.md) — full fake client reference
