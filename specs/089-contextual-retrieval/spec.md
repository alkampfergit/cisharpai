# Specification: Contextual Retrieval — Model-Generated Chunk Summaries

**Issue**: #89 | **Date**: 2026-12-20 | **Phase**: RAG 4.5

## Summary

Anthropic-style contextual retrieval. For each chunk, a chat model writes a short summary
that places the chunk within its source document. The summary is stored next to the
original chunk text in a typed field, never mixed into it. At embedding time it is combined
with the chunk text, so the embedding model gets document-level context that an isolated
chunk lacks.

## Deliverables

1. **`ChunkEnrichments`**: an immutable record of model-generated content for a chunk.
   It starts with `ContextSummary`. It uses init-only properties so that later additions
   such as `GeneratedQuestions` don't break callers.
2. **`TextChunk.Enrichments`**: an optional init-only property, `null` by default.
   `TextChunk.Text` always remains the original chunk text.
3. **`EnrichmentContext`**: the document-level input to an enricher (`DocumentId`, `ContextText`).
4. **`IChunkEnricher`**: `EnrichAsync(EnrichmentContext, IAsyncEnumerable<TextChunk>, CancellationToken)`.
5. **`ContextualChunkEnricher`**: an implementation over any `IChatCompletionClient`.
6. **`ContextualEnrichmentOptions`**: two prompt templates, concurrency, thresholds, model,
   temperature, max tokens, caching toggle and failure behaviour.
7. **Pipeline integration**: `RagIngestionPipeline` takes an optional `IChunkEnricher` and
   runs it on each document's chunks between chunking and embedding.
8. **Embedding composition**: `BulkEmbeddingOptions.EmbeddingTextComposer`
   (`Func<TextChunk, string>`). The default, `ChunkEmbeddingText.Default`, embeds
   `ContextSummary + "\n\n" + Text` when a summary is present and `Text` otherwise.
   `ChunkEmbeddingText.TextOnly` ignores enrichments.
9. **DI**: `AddContextualEnrichment(...)` overloads, following the same pattern as `AddChatModelReranker`.
10. **Testing**: `FakeChunkEnricher` in `Cisharpai.Testing`.

## Design decisions (agreed on the issue)

- **Context and chunk are separate inputs and separate prompt segments.**
  - The **system** message contains fixed trusted instructions and a trust boundary. It never
    includes untrusted document text.
  - `ContextPromptTemplate` builds the **first user** message (document context). Its only
    placeholder is `{context}`.
  - `ChunkPromptTemplate` builds the **second user** message (per-chunk). Its only placeholder
    is `{chunk}`.
  - Validation rejects a template that is missing its own placeholder or that contains the
    other segment's placeholder. This stops chunk-specific text from ending up in the cached prefix.
- **Prompt caching**: when the client exposes `IPromptCachingFeature` (Anthropic) and
  `UsePromptCaching` is true, each call uses `PromptCachingOptions { CacheSystemMessage = true,
  MessageBreakpoints = [0] }` to cache both the system message and the document user message.
  Providers that cache automatically (OpenAI and Azure) benefit from the identical prefix
  without any special call.
- **Cache warm-up under parallelism**: chunks are processed one document at a time. When
  `MaxParallelEnrichments > 1`, the first eligible chunk is sent alone to write the cache, and
  the remaining chunks then run in parallel. Output order always matches input order.
- **Skips**: a document with a single chunk is not enriched by default
  (`SkipSingleChunkDocuments = true`). Chunks shorter than `MinChunkLength` are not enriched either.
  Skipped chunks pass through unchanged.
- **Failures**: by default an unsuccessful or empty model response leaves the chunk
  unenriched and ingestion continues (`ThrowOnFailure = false`). When `ThrowOnFailure` is true,
  an `InvalidOperationException` carrying the provider error is thrown. Cancellation and
  transport exceptions always propagate.
- **Untrusted data**: the system message contains only trusted instructions and a trust boundary.
  Document text is placed in a user message (lower trust priority) to mitigate prompt injection.
- Records stay immutable. The enricher returns `chunk with { Enrichments = ... }`.

## Acceptance criteria

- [x] `IChunkEnricher` interface
- [x] `ContextualChunkEnricher` implementation
- [x] Integration with ingestion pipeline (optional stage, DI wired)
- [x] Tests with `FakeChatCompletionClient`
- [x] `wiki/rag.md`, `RELEASE_NOTES.md` updated

## Out of scope

- Generated questions (future `ChunkEnrichments` property).
- A document windowing strategy. Callers can supply a window via `EnrichmentContext.ContextText`
  when they call the enricher directly. The pipeline always passes the full document.
