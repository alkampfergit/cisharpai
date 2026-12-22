# Implementation Plan: Contextual Retrieval

**Spec**: [spec.md](spec.md) | **Issue**: #89

## Technical context

- Project: `src/Cisharpai.Rag` (net8.0 / net10.0). New namespace `Cisharpai.Rag.Enrichment`.
- Dependencies: only the existing `Cisharpai` core (`IChatCompletionClient`, `IPromptCachingFeature`).
- Tests: `src/Cisharpai.Tests/Rag/Enrichment/` (NUnit + `FakeChatCompletionClient`; NSubstitute for
  the concurrency test, because the fake client is not thread-safe).

## Files

| File | Change |
|------|--------|
| `Models/ChunkEnrichments.cs` | new record |
| `Models/TextChunk.cs` | add `Enrichments` init property, refresh doc comment |
| `Enrichment/EnrichmentContext.cs` | new record |
| `Enrichment/IChunkEnricher.cs` | new interface |
| `Enrichment/ContextualEnrichmentOptions.cs` | new options + `Snapshot()` validation |
| `Enrichment/ContextualChunkEnricher.cs` | new implementation |
| `Embeddings/ChunkEmbeddingText.cs` | `Default` / `TextOnly` composers |
| `Embeddings/BulkEmbeddingOptions.cs` | `EmbeddingTextComposer` |
| `Embeddings/BulkEmbeddingProcessor.cs` | use the composer for request input and token estimation |
| `RagIngestionPipeline.cs` | 3-arg ctor with `IChunkEnricher?`, enrichment per document |
| `ServiceCollectionExtensions.cs` | pipeline factory resolves optional enricher; `AddContextualEnrichment` |
| `Cisharpai.Testing/FakeChunkEnricher.cs` | new fake |
| `wiki/rag.md`, `wiki/testing.md`, `RELEASE_NOTES.md`, `memories/project_overview.md`, `llm/cisharpai-expert/SKILL.md` | docs |

## Algorithm (`ContextualChunkEnricher.EnrichAsync`)

1. Peek the first two chunks to detect single-chunk documents.
2. If `SkipSingleChunkDocuments` is set and there is at most one chunk, yield the chunks unchanged.
3. Build the document user message once: `ContextPromptTemplate.Replace("{context}", ContextText)`. The system message contains fixed trusted instructions and trust boundary.
4. Sequential (`MaxParallelEnrichments == 1`): stream chunks one at a time — enrich each eligible
   chunk and yield it in order without buffering the full document.
5. Parallel: process chunks in bounded windows of `MaxParallelEnrichments` size. Each window is
   collected from the source, enriched, and yielded before the next window is read. The first
   eligible chunk across all windows warms the prompt cache with a solo call; subsequent eligible
   chunks in the same and later windows fan out via `Parallel.ForEachAsync`. This bounds memory to
   O(MaxParallelEnrichments) and allows early disposal to skip remaining windows.
6. Each call uses the caching feature when available and enabled, otherwise `GetChatCompletionAsync`.
   A successful, non-blank response becomes `ContextSummary` (trimmed). Otherwise the chunk
   is left as it was, or an exception is thrown when `ThrowOnFailure` is set.

## Compatibility

- `TextChunk` keeps its positional signature. `Enrichments` is an additive init property.
- `RagIngestionPipeline` keeps the 2-arg constructor.
- The default embedding composer returns `Text` when there is no summary, so existing
  ingestion output does not change.
