# Tasks: Contextual Retrieval

- [x] T001 `ChunkEnrichments` record and `TextChunk.Enrichments` property
- [x] T002 `EnrichmentContext` record and `IChunkEnricher` interface
- [x] T003 `ContextualEnrichmentOptions` with validation of the two templates
- [x] T004 `ContextualChunkEnricher` (caching, skips, warm-up + parallel, failure modes)
- [x] T005 `ChunkEmbeddingText` + `BulkEmbeddingOptions.EmbeddingTextComposer` used by `BulkEmbeddingProcessor`
- [x] T006 `RagIngestionPipeline` optional enricher stage
- [x] T007 DI: `AddContextualEnrichment` overloads; pipeline picks up registered enricher
- [x] T008 `FakeChunkEnricher` in `Cisharpai.Testing`
- [x] T009 Unit tests (enricher, options, composer, pipeline, DI, fake)
- [x] T010 Docs: `wiki/rag.md`, `wiki/testing.md`, `RELEASE_NOTES.md`, `memories/project_overview.md`, expert skill
