# Project Structure Reference

This is the detailed structural reference for the Cisharpai project. For principles and rules, see `AGENTS.md`.

## Core Library — `src/Cisharpai/`

The only dependency needed by consuming applications.

- **`IChatCompletionClient.cs`** — Primary chat interface. Inherits `IHasFeatures`.
- **`IEmbeddingClient.cs`** — Primary embedding interface. Inherits `IHasFeatures`.
- **`IRerankerClient.cs`** — Primary reranking interface (`RerankAsync`). Inherits `IHasFeatures`. Implementations: `CohereRerankerClient` (dedicated API), `ChatModelReranker` (universal fallback using any chat client with `IJsonOutputFeature`).
- **`ITokenCounter.cs`** — Token counting interface (`CountAsync`). One instance per model. Implementations: `TiktokenCounter` (local, in `Cisharpai.Rag.Tokenizers`), `CohereTokenCounter` (API-backed, in `Cisharpai.Cohere`), `AnthropicTokenCounter` (API-backed, in `Cisharpai.Anthropic`).
- **`Features/`** — Feature Collection Pattern for optional capabilities:
  - `IFeatureCollection.cs` / `FeatureCollection.cs` — Thread-safe `Get<T>()`/`Set<T>()` backed by `ConcurrentDictionary`.
  - `Chat/IJsonOutputFeature.cs` — JSON Mode + Structured Outputs.
  - `Chat/IToolCallingFeature.cs` — Tool/function calling.
  - `Chat/IStreamingChatFeature.cs` — Token-by-token streaming via `IAsyncEnumerable<ChatCompletionChunk>`.
  - `Chat/IGroundedChatFeature.cs` — RAG with document citations (native or synthesized via prompt-injection fallback).
  - `Chat/IPromptCachingFeature.cs` — Explicit cache breakpoints (Anthropic only).
  - `Chat/IWebSearchFeature.cs` — Provider-hosted server-side web search with cited answers (Anthropic, OpenAI GPT-5).
  - `Chat/ITokenCountingFeature.cs` — Token counting as an optional chat-client feature; wraps `ITokenCounter` with `IsApproximate` flag.
  - `Chat/TokenCountingFeature.cs` — Default adapter from `ITokenCounter` to `ITokenCountingFeature`.
  - `Embeddings/IImageEmbeddingFeature.cs` — Single image embedding.
  - `Embeddings/IMultimodalEmbeddingFeature.cs` — Mixed text+image embedding (Cohere Embed v4).
- **`Models/`** — Unified DTOs (all immutable records):
  - `ChatCompletionRequest` (Messages, Model?, Temperature, MaxTokens, ExtraParameters)
  - `ChatCompletionResponse` (Content, Usage, Status/IncompleteReason, IsSuccess/ErrorMessage, RawResponseJson/RawRequestJson, Refusal, CachedInputTokens, CacheCreationInputTokens, WebSearchCount `init`)
  - `EmbeddingRequest` / `EmbeddingResponse`
  - Reranking: `RerankRequest` (Query, Documents, Model?, TopN, MaxTokensPerDocument, ExtraParameters), `RerankResponse` (Results, Model, SearchUnits/InputTokens, IsSuccess/ErrorMessage, raw payloads), `RerankResult` (Index into the request documents, RelevanceScore)
  - `LlmMessage` (Role, Content, ContentParts, ToolCallId, ToolCalls) + factory methods `WithImage()`, `WithBase64Image()`
  - `MessageContentPart` hierarchy: `TextContentPart`, `ImageFileContentPart`, `ImageBase64ContentPart`
  - `DocumentChunk(Id, Data, Text, Source, Title)` — `Source` and `Title` are optional, required for `CitationMode.SearchResult`
  - `ChatCompletionChunk` (streaming) with `ToolCallDelta`
  - Tool calling: `ToolDefinition`, `ToolCall`, `ToolResult`, `ToolChoice` (Auto/None/Required/Specific), `ToolCallingOptions`, `ToolCallingResponse`
  - JSON output: `JsonOutputMode`, `JsonOutputOptions`
  - Grounded chat: `DocumentChunk`, `Citation`, `CitationSource`, `CitationMode` (Accurate, Fast, Enabled, SearchResult), `GroundingKind` (Native, Synthesized, WebSearch), `GroundedChatOptions`, `GroundedChatCompletionResponse`
  - Web search: `WebSearchOptions` (Enabled)
  - Prompt caching: `PromptCachingOptions` (CacheSystemMessage, MessageBreakpoints, ToolBreakpoints)
  - Multimodal: `MultimodalEmbeddingInput`, `EmbeddingContentPart`, `TextEmbeddingContent`, `ImageEmbeddingContent`
- **`Helpers/`** — Shared utilities: `JsonOutputHelper`, `RoleMapper`, `ContentPartHelper`, `ToolCallingHelper`, `EmbeddingHelper`, `GroundedChatHelper`, `GroundedChatFallbackHelper`
- **`JsonDeepMerge.cs`** — Deep-merges ExtraParameters JSON into request payloads.
- **`ImageDataUriHelper.cs`** — Converts image files to data URIs (PNG, JPEG, WebP, GIF).
- **`LlmHttpClient.cs`** — Internal HTTP helper with deep merge, raw request/response capture, SSE streaming.
- **Client Factory**:
  - `CisharpaiProvider.cs` — Enum identifying supported providers (OpenAi, AzureOpenAi, AzureAiInference, Anthropic, Cohere).
  - `CisharpaiClientConfiguration.cs` — Abstract base record (Provider + ApiKey); each provider defines a concrete subclass.
  - `CisharpaiClientFactoryResult<T>.cs` — Result wrapper (IsSuccess, Client, ErrorMessage) with static Success/Failure factories.
  - `IClientFactoryProvider.cs` — Provider descriptor interface; implemented per provider. `SupportsReranking` / `CreateRerankerClient` are **default interface members** (false / failure result) so existing implementations stay source-compatible.
  - `ICisharpaiClientFactory.cs` — Consumer-facing factory interface (CreateChatCompletionClient, CreateEmbeddingClient, CreateRerankerClient, GetRegisteredProviders).
  - `ICisharpaiClientFactoryBuilder.cs` — Fluent builder for registering providers.
  - `CisharpaiClientFactory.cs` — Default implementation; routes on Provider enum.
  - `CisharpaiClientFactoryExtensions.cs` — `services.AddCisharpaiClientFactory()` extension method.

## Providers

### `src/Cisharpai.OpenAi/`
- `OpenAiChatCompletionClient` — Implements chat + JSON output + tool calling + streaming + grounded chat (GPT-5 only via Responses API `input_file`) + web search (GPT-5 only via Responses API `web_search` tool). Hosted retrieval support via `Cisharpai.Rag.OpenAi` bridge package (injected externally). Reports `CachedInputTokens` from `prompt_tokens_details.cached_tokens` (Chat Completions) and `input_tokens_details.cached_tokens` (Responses API). Routes by model: legacy (GPT-4), reasoning (o1/o3/o4), Responses API (GPT-5). Vision via data URI `image_url`. Static `Create(IHttpMessageHandlerFactory, options, ...)` for runtime construction.
- `OpenAiEmbeddingClient` — Text embeddings. Static `Create(IHttpMessageHandlerFactory, options, ...)` for runtime construction.
- `OpenAiChatCompletionClient` no longer implements `IHostedRetrievalFeature` directly; the feature is injected externally by the `Cisharpai.Rag.OpenAi` bridge package via `Features.Set<IHostedRetrievalFeature>(...)`.
- `OpenAiVectorStoreClient` — Provider-specific CRUD client for OpenAI Vector Stores and Files APIs. Create/get/list/delete stores, upload files (multipart), add/get/list/delete files in stores, delete files. `PollFileUntilProcessedAsync` with configurable timeout (default 5min) and poll interval (default 1s). Static `Create` factory and DI-friendly `HttpClient` constructor.
- `VectorStoreResult<T>` — Generic result record for management operations: `IsSuccess`, `Value`, `ErrorMessage` with `Success`/`Error` factory methods.
- `Models/OpenAiVectorStoreModels.cs` — DTOs: `OpenAiVectorStoreCreateRequest`, `OpenAiExpiresAfter`, `OpenAiVectorStore`, `OpenAiFileCounts`, `OpenAiVectorStoreListResponse`, `OpenAiVectorStoreFile`, `OpenAiLastError`, `OpenAiVectorStoreFileListResponse`, `OpenAiUploadedFile`, `OpenAiDeleteResponse`.
- `OpenAiModels` — Constants: `Chat.Gpt4_1`, `Chat.O3`, `Chat.O4Mini`, `Embedding.TextEmbedding3Small`, etc.
- `OpenAiClientOptions` — BaseUrl, ApiKey, Organization, ReasoningEffort, TextVerbosity, DefaultModel.
- `OpenAiClientConfiguration` — Factory config record (extends CisharpaiClientConfiguration).
- `OpenAiClientFactoryProvider` / `OpenAiFactoryBuilderExtensions` — Factory support.

### `src/Cisharpai.Azure/`
Consolidated package for all Azure AI services. Uses HttpClient directly (no SDK deps except Azure.Identity).

- **`Common/`** — `AzureClientOptionsBase`, `AzureAuthenticationHandler` (API key + Azure AD), `AzureErrorMapper`.
- **`AzureOpenAi/`** — `AzureOpenAiChatCompletionClient` (chat + JSON + tools + streaming + grounded chat for GPT-5 deployments), `AzureOpenAiEmbeddingClient`. Endpoint: `openai/deployments/{deployment}/...`. Three-way model routing (Legacy / Reasoning / Gpt5): gpt-5 deployments use the Responses API at `.../responses?api-version=...`; o-series uses Chat Completions with `reasoning_effort`; everything else is standard Chat Completions. Options: `DeploymentName`, `DefaultModel`, `ReasoningEffort`, `TextVerbosity` (gpt-5 Responses API), `ModelName` (explicit routing hint when the deployment name is opaque). Learned route mismatches are cached in-process per `(Endpoint, DeploymentName, ApiVersion)` so new client instances reuse the discovered route. Both have static `Create(IHttpMessageHandlerFactory, options, TokenCredential?, ...)`.
- **`AzureAiInference/`** — `AzureAiInferenceChatCompletionClient` (chat + JSON + tools + streaming + grounded chat via prompt-injection fallback), `AzureAiInferenceEmbeddingClient` (+ `IImageEmbeddingFeature`). Endpoint: `models/...`. Options: `ModelId`. Both have static `Create(IHttpMessageHandlerFactory, options, TokenCredential?, ...)`.
- **`Extensions/`** — DI registration with keyed service overloads. `AzureFactoryBuilderExtensions` for factory support.
- **Factory configs**: `AzureOpenAiClientConfiguration`, `AzureAiInferenceClientConfiguration` + corresponding factory providers.

### `src/Cisharpai.Anthropic/`
- `AnthropicChatCompletionClient` — Chat + JSON output (via `output_config.format`) + tool calling (`tool_use`/`tool_result` blocks) + streaming (event-based SSE) + grounded chat (RAG via `document` content blocks with native citations; `CitationMode.SearchResult` switches to `search_result` blocks with pass-through `Source`/`Title`) + web search (server-side `web_search` tool with configurable version). Vision uses raw base64 (NOT data URIs). Static `Create(IHttpMessageHandlerFactory, options, ...)` for runtime construction.
- `AnthropicModels` — Constants: `Chat.ClaudeOpus5_5`, `Chat.ClaudeSonnet5_5`, `Chat.ClaudeHaiku5_5`, `Chat.ClaudeOpus5`, `Chat.ClaudeSonnet5`, `Chat.ClaudeOpus4_5`, `Chat.ClaudeHaiku4_5`, etc.
- `AnthropicClientOptions` — BaseUrl, ApiKey, ApiVersion, DefaultModel, WebSearchToolVersion (default `web_search_20260209`).
- `AnthropicClientConfiguration` — Factory config record (chat only, no embedding).
- `AnthropicClientFactoryProvider` / `AnthropicFactoryBuilderExtensions` — Factory support.

### `src/Cisharpai.Cohere/`
- `CohereChatCompletionClient` — Chat + JSON + grounded chat (RAG) + tool calling + streaming. Vision: image parts silently skipped. Static `Create(IHttpMessageHandlerFactory, options, ...)` for runtime construction.
- `CohereEmbeddingClient` — Text + image + multimodal (Embed v4) embeddings. Images sent as data URIs. Static `Create(IHttpMessageHandlerFactory, options, ...)` for runtime construction.
- `CohereRerankerClient` — Reranking via `POST {BaseUrl}rerank`. Model from request or `DefaultModel` (throws if neither). `priority` reachable through `ExtraParameters`. Static `Create(IHttpMessageHandlerFactory, options, ...)` for runtime construction.
- `CohereTokenCounter` — Token counting via `POST /v1/tokenize`. Constructed for one model. Chunk-and-sum for text over 65,536 characters (upper-bound approximation, splits on whitespace). Static `Create(IHttpMessageHandlerFactory, options, model, ...)` for runtime construction.
- `CohereModels` — Constants: `Chat.CommandA`, `Embedding.EmbedV4`, `Rerank.RerankV3_5`, etc.
- `CohereClientOptions` — BaseUrl, ApiKey, DefaultModel.
- `CohereClientConfiguration` — Factory config record.
- `CohereClientFactoryProvider` / `CohereFactoryBuilderExtensions` — Factory support.
- `CohereServiceCollectionExtensions` — DI with keyed overloads.

## RAG Ingestion — `src/Cisharpai.Rag/`

- Independently consumable library targeting .NET 8 and .NET 10; depends on core abstractions, not a specific provider.
- `Models/` — `RagDocument`, `TextChunk(DocumentId, Index, StartOffset, EndOffset, Text, Metadata)` (+ optional init `Enrichments: ChunkEnrichments?` holding model-generated `ContextSummary`; `Text` always stays original), `ChunkEnrichments`, `ChunkEmbedding`, `EmbeddingBatchResult`; chunk identities, UTF-16 source offsets (start and exclusive end), and chunker-specific metadata survive embedding.
- `Chunking/` — `ITextChunker` (async-streaming: `ChunkAsync` returns `IAsyncEnumerable<TextChunk>`), `FixedSizeChunker`, `FixedSizeChunkerOptions`; lazy scalar-aware chunks (size 1024, overlap 128). `SemanticChunker`, `SemanticChunkerOptions`, `SemanticThresholdStrategy` — similarity-based chunking with percentile/absolute threshold modes, size and sentence backstops. `RecursiveChunker`, `RecursiveChunkerOptions` — structure-aware recursive chunking with a configurable separator ladder (paragraph → line → sentence → word → hard cut), character-based (default) or token-based sizing via `ITokenCounter`, and overlap in the same unit as the size measure. `ISentenceSplitter`, `RegexSentenceSplitter` — pluggable sentence splitting for the semantic chunker. All chunkers are covered by `src/Cisharpai.Tests/Rag/ChunkerInvariantPropertyTests.cs`, which enforces four invariants: verbatim text, gap-free coverage of `[0, Text.Length)`, size bound in the chunker's own unit, and sane contiguous offsets. Documented exceptions: `SemanticChunker` emits zero chunks for non-empty documents when the sentence splitter finds no sentences (whitespace-only input); `RecursiveChunker` configurations without the terminal empty separator may emit oversized chunks, but only genuinely unsplittable atomic units (verified per-chunk). A new chunker joins the suite by adding one entry to its scenario table.
- `Embeddings/` — `IBulkEmbeddingProcessor`, `BulkEmbeddingProcessor`, `BulkEmbeddingOptions`, `EmbeddingProviderProfile`; dual-constraint batching (item count + token budget) with per-provider presets via `ForProvider`/`ApplyProfile`, bounded concurrency (1–32 parallel requests with ordered output) and a bounded reordering window (`MaxPendingBatches`, default `MaxConcurrency * 2`) so read-ahead never grows with corpus size, transient failure retry (429 and the full 5xx range) with exponential backoff, `IProgress<BulkEmbeddingProgress>` observability, and continue-on-failure semantics.
- `VectorMath` — Static brute-force vector operations: `CosineSimilarity`, `DotProduct`, `Normalize` (pure, returns new array), `NormalizeInPlace` (mutates `Span<float>`), `TopK` (returns index+score pairs). `ReadOnlySpan<float>` primary API with `float[]`/`IReadOnlyList<float>` overloads. Mismatched dimensions throw; zero-vector normalization returns zero vector unchanged.
- `.Packing`: `IContextPacker` / `ContextPacker` — selects and orders ranked `ScoredChunk`(s) within a token budget. Constructor-injects `ITokenCounter`; greedy selection with `OverflowStrategy` (SkipAndContinue default, StopAtFirstMisfit); lost-in-the-middle ordering (on by default); per-call validated `ContextPackingOptions`; `ContextPackingResult` with `Selected`, `Dropped` (with `DropReason`), `TotalTokensUsed`, `BudgetRemaining`.
- `IRetriever` — backend-agnostic retrieval contract: `RetrieveAsync(string query, RetrievalOptions options)` returns ranked `ScoredChunk` results. Portable options are `TopK`, `MinScore`, and `MetadataEquals` (AND-equality filters), plus optional provider-specific `ProviderQuery` (`IRetrievalQueryExtension`). Unsupported provider-query types must fail clearly instead of being ignored.
- `InMemoryRetriever` — brute-force cosine-similarity demo/testing retriever. Takes `IEmbeddingClient` + pre-loaded `(TextChunk, float[])` pairs; applies `MetadataEquals` + `MinScore` + `TopK` in retrieval and rejects provider-specific query extensions. Not for production.
- `RankFusion.ReciprocalRank()` — fuses multiple ranked `ScoredChunk` lists into one via `1/(k+rank)` scoring. Enables hybrid retrieval without the library implementing either search strategy.
- `IHostedRetrievalFeature` — Factory interface returning `IRetriever` per vector store via `ForStore(string vectorStoreId)`. Lives in `Cisharpai.Rag` (not core) to avoid circular dependency since it references `IRetriever`.
- `Models/BulkEmbeddingProgress` — progress record: `CompletedBatches`, `TotalChunksProcessed`, `FailedBatches`.
- `Enrichment/` — `IChunkEnricher.EnrichAsync(EnrichmentContext, IAsyncEnumerable<TextChunk>, ct)` (per-document stage between chunking and embedding), `EnrichmentContext(DocumentId, ContextText)`, `ContextualChunkEnricher` (contextual retrieval: document in cached system segment via `ContextPromptTemplate`/`{context}`, chunk in user segment via `ChunkPromptTemplate`/`{chunk}`; uses `IPromptCachingFeature` with `CacheSystemMessage` when available; cache warm-up call before parallel fan-out; skips single-chunk docs and chunks under `MinChunkLength`; failures leave chunk unenriched unless `ThrowOnFailure`), `ContextualEnrichmentOptions`. DI: `AddContextualEnrichment()` (scoped `IChunkEnricher`, picked up by the pipeline). Embedded string built by `BulkEmbeddingOptions.EmbeddingTextComposer` (`ChunkEmbeddingText.Default` = summary + "\n\n" + text, `TextOnly`). Tests in `src/Cisharpai.Tests/Rag/Enrichment/`.
- `IRagIngestionPipeline` / `RagIngestionPipeline` — compose document chunking (optionally followed by an `IChunkEnricher`) with bulk embedding; collection and async-stream overloads, cancellation, progress pass-through, and partial batch results.
- `RagOptions` and `AddCisharpaiRag` — validated option snapshots, callback configuration and embedding-client factory for keyed DI; scoped processors/pipelines.
- Token estimation uses a pluggable `Func<string, int>` seam (default: `s.Length / 4`); real counting available via `TiktokenCounter.ToTokenEstimator()` from the separate `Cisharpai.Rag.Tokenizers` package.
- `QueryTransformation/` — `IQueryTransformer` interface (`TransformAsync(string query) → IReadOnlyList<string>`), four LLM-based implementations: `QueryRewriter` (clean up filler, clarify intent; returns 1 query), `MultiQueryExpander` (generate N variants for independent retrieval + RRF fusion), `HydeTransformer` (Hypothetical Document Embeddings — embed a generated answer instead of the raw question), `StepBackTransformer` (broader abstract question for supporting context). All take `IChatCompletionClient` + optional `QueryTransformerOptions` (model, temperature) + optional custom system prompt. `CompositeQueryTransformer` chains transformers sequentially with deduplication.
- `Pipeline/` — `IRagPipeline` / `ConversationalRagPipeline` — composable orchestrator wiring query transform → retrieve → RRF fusion → rerank → context pack → grounded chat. `RagPipelineBuilder` fluently configures each stage; every stage is optional (degenerate pipelines valid). `ConversationQueryRewriter` wraps `IChatCompletionClient` to rewrite follow-up queries into standalone search queries given conversation history. `RagResult` carries answer, citations, retrieved/packed/dropped sets, and rewritten query for debugging. `RagStreamingChunk` for streaming. `RagPipelineOptions` per-call knobs (conversation history, topK, optional `Retrieval` options passthrough, reranker topN, packing, system prompt, model, temperature, citation mode). DI: `AddCisharpaiRagPipeline()`. Grounded chat via `IGroundedChatFeature` when available; fallback via `GroundedChatFallbackHelper`.
- `Evaluation/` — RAG quality measurement. `IRagEvaluator` interface for swappable LLM-as-judge scorers. Four implementations: `GroundednessEvaluator`, `AnswerRelevanceEvaluator`, `ContextPrecisionEvaluator`, `ContextRecallEvaluator` — each takes `IChatCompletionClient` with `IJsonOutputFeature`, returns `EvaluationScore(Score [0,1], Rationale)`. `RankingMetrics` static class: `Ndcg`, `Mrr`, `RecallAtK` — pure-function ranking metrics (no model calls).
- `Reranking/` — `ChatModelReranker` — `IRerankerClient` implementation using any `IChatCompletionClient` with `IJsonOutputFeature` to score document relevance via structured JSON prompt. Universal fallback for providers without a dedicated rerank API. `ChatModelRerankerOptions` configures system prompt, temperature, and model override. DI: `AddChatModelReranker()` with optional chat client factory and options callback. Tests in `src/Cisharpai.Tests/Rag/Reranking/`.
- No storage drivers (Qdrant, pgvector, Pinecone, Redis). Existing embedding fakes, `FakeRetriever`, `FakeRagPipeline`, and `FakeQueryTransformer` support offline tests without core interface changes.
- Consumer guide: `wiki/rag.md`; unit tests: `src/Cisharpai.Tests/Rag/` — example-based per chunker, plus `ChunkerInvariantPropertyTests` running every chunker over a deterministic seeded corpus (ASCII, emoji, CJK, mixed scripts, whitespace-heavy, whitespace-free, surrogate-only, empty) across a sweep of size/overlap settings. Query transformation tests in `src/Cisharpai.Tests/Rag/QueryTransformation/`. Pipeline tests in `src/Cisharpai.Tests/Rag/Pipeline/`. Evaluation tests in `src/Cisharpai.Tests/Rag/Evaluation/`.

## RAG OpenAI Bridge — `src/Cisharpai.Rag.OpenAi/`

- Bridge package connecting `Cisharpai.OpenAi` hosted retrieval with `Cisharpai.Rag`'s `IRetriever` contract. Install this package only when using OpenAI `file_search` retrieval — `Cisharpai.OpenAi` alone does not depend on `Cisharpai.Rag`.
- `OpenAiHostedRetrievalFeature` — `IHostedRetrievalFeature` implementation backed by OpenAI `file_search` on the Responses API. Each `ForStore(vectorStoreId)` call returns an independent `IRetriever`.
- `OpenAiFileSearchRetriever` — Internal `IRetriever` that queries an OpenAI hosted vector store via the Responses API `file_search` tool. Maps `OpenAiFileSearchResult` → `ScoredChunk` with passage-relative `TextChunk` offsets. Honors common `RetrievalOptions` (`TopK` sent natively; `MinScore`/`MetadataEquals` applied post-search), rejects unsupported provider-query extensions, and treats final `TopK` as best-effort when post-filters remove items from the provider window. Returns empty list on API errors (logs warning), and propagates config errors (`DefaultModel` missing) + cancellation.
- `OpenAiRagServiceCollectionExtensions.AddOpenAiHostedRetrieval` — DI extension that registers `IHostedRetrievalFeature` and injects it into an existing `OpenAiChatCompletionClient`'s feature collection so `Features.Get<IHostedRetrievalFeature>()` resolves it.

## RAG Tokenizers — `src/Cisharpai.Rag.Tokenizers/`

- Opt-in local token counting for RAG pipelines, separate from `Cisharpai.Rag` so consumers who only need bulk embeddings avoid the multi-megabyte tokenizer data files.
- `Tokenization/TiktokenCounter` — local, synchronous, `Microsoft.ML.Tokenizers`-backed, supports o200k_base (gpt-4o) and cl100k_base (gpt-4, gpt-3.5-turbo). OpenAI-compatible tokenizers only. Also provides `GetIndexByTokenCount` / `GetIndexByTokenCountFromEnd` for O(n) single-pass token-boundary slicing.
- `Tokenization/TokenCounterExtensions` — `ToTokenEstimator()` returns `Func<string, int>` for `BulkEmbeddingOptions.TokenEstimator`. `ToTokenSlicerFromStart()` / `ToTokenSlicerFromEnd()` return `Func<string, int, int>` for `RecursiveChunkerOptions`. All defined on `TiktokenCounter` (not `ITokenCounter`) to prevent blocking on async/remote counters.
- References `Microsoft.ML.Tokenizers`, `Microsoft.ML.Tokenizers.Data.O200kBase`, `Microsoft.ML.Tokenizers.Data.Cl100kBase`.

## Structured Output — `src/Cisharpai.StructuredOutput/`

- Provider-independent JSON Schema export from .NET types using `System.Text.Json`'s `JsonSchemaExporter`.
- `SchemaExporter` — Static helper: `GetJsonSchema<T>()` and `GetJsonSchema(Type)` delegate to the internal `JsonSchemaGenerator` for a single export path.
- **`Generation/`** — Schema generation from CLR types:
  - `JsonSchemaGenerator` (internal) — Implements `ISchemaGenerator`. Wraps `JsonSchemaExporter.GetJsonSchemaAsNode()` with automatic `TypeInfoResolver` provisioning, caller-options protection (copies options before export), and `NotSupportedException` wrapping for unsupported CLR contracts. Each call returns a fresh, independently owned `JsonNode` tree. `InternalsVisibleTo: Cisharpai.Tests`.
- Targets `$(LibraryTargetFrameworks)` (net8.0, net10.0). On .NET 10 uses framework-bundled `System.Text.Json`; on .NET 8 references `System.Text.Json` NuGet 10.0.16 (conditional).
- Depends only on core `Cisharpai` among solution libraries.
- **`Contracts/`** — Shared immutable contracts for the structured-output pipeline:
  - `SchemaEnforcement` enum — Strict, JsonMode, Prompt, Auto enforcement modes.
  - `AttemptOutcome` enum — Success, ProviderFailure, Refusal, IncompleteResponse, JsonSyntaxError, SchemaMismatch, BindingFailure.
  - `ValidationDiagnostic` record — InstancePath, Message, SchemaPath, Keyword.
  - `StructuredOutputOptions` record — Enforcement, MaxCorrectionAttempts, SchemaName, SerializerOptions, ExplicitSchema.
  - `StructuredOutputAttempt` record — Outcome, EffectiveMode, RawJson, Diagnostics, SourceResponse, token usage.
  - `StructuredOutputResult<T>` record — IsSuccess, Value, Outcome, EffectiveMode, Diagnostics, Attempts, usage, ErrorMessage, Refusal. Factory methods: `Successful`, `Failed`.
  - `EnforcementPlan` record — RequestedMode, EffectiveMode, ProviderEnforcesSchema, LibraryValidatesSchema, LibraryDeserializes, IsSupported, RejectionReason.
  - `ErrorPrecedence` static class — Higher(), IsTerminal(), IsCorrectable(), GetPrecedenceOrder().
  - `SupportedKeywords` static class — Structural and Annotation keyword sets for Phase 1 JSON Schema subset.
  - `ISchemaGenerator` interface — GenerateSchema(Type, JsonSerializerOptions?).
  - `IOutputValidator` interface — Validate(JsonElement, JsonNode).
  - `ISchemaAdapter` interface + `SchemaAdaptationResult` record — Adapt(JsonNode, EnforcementPlan).
  - `IEnforcementPlanResolver` interface — Resolve(SchemaEnforcement, SchemaAdaptationResult, string? effectiveTarget) → EnforcementPlan. Policy collaborator; Strict/Auto selection and model binding rules owned by concrete implementations.
  - `StructuredOutputDefaults` record — Integration connection point for SchemaGenerator, OutputValidator, SchemaAdapter, DefaultOptions.
- Unit tests: `src/Cisharpai.Tests/StructuredOutput/PurchaseOrderSchemaTests.cs` — schema export and deserialization with a nested purchase order model.
- Generation tests: `src/Cisharpai.Tests/StructuredOutput/Generation/JsonSchemaGeneratorTests.cs` — comprehensive tests: generic/runtime parity, nested objects/arrays, repeated types, enum wire values, renames/ignored members, presence vs nullability, unsupported converters, immutability proof, caller-options preservation, naming policies, canonical fixture comparison.
- Generation fixtures: `src/Cisharpai.Tests/StructuredOutput/Generation/GenerationFixtureModels.cs` — test-only models for rename/ignore, nested arrays, multi-address, enum, unsupported/supported converters.
- **`Adaptation/`** — Schema capability adaptation:
  - `SchemaCapabilityProfile` — Immutable sealed record declaring provider schema constraints: `RequiresAdditionalPropertiesFalse`, `RequiresAllPropertiesRequired`, `SupportsAnyOf`, `SupportsRef`, `SupportsConst`, `SupportsNullableAnyOf`, `SupportsNativeStrict`, `DeclaredModelIdentifier`. Static `Permissive` default.
  - `SchemaAdapter` — Implements `ISchemaAdapter`. Constructor-injected `SchemaCapabilityProfile`; separate instances per profile. Deep-clones input, walks the tree, performs equivalent rewrites (const→enum, $ref inlining, nullable anyOf flattening, additionalProperties injection), detects unsupported keywords via `SupportedKeywords`, and reports incompatible constructs with escaped JSON Pointer paths and explanations. JSON Schema value equality for const/enum intersection.
- Adaptation tests: `src/Cisharpai.Tests/StructuredOutput/Adaptation/SchemaAdapterTests.cs` — NUnit tests covering permissive, strict-OpenAI-like, no-anyOf, no-ref, no-const profiles, nested identifier/payload pairing, same-canonical-input independence, const/enum intersection, JSON Pointer escaping, unsupported keyword detection, array-valued type handling.
- **`Attempts/`** — Single-attempt executor:
  - `StructuredOutputAttemptExecutor` — Executes one structured-output attempt: preflight (validate model override, generate, adapt, resolve plan with effective target), dispatch (with `with {}` copy), classify, parse, validate, bind. Takes IChatCompletionClient + ISchemaGenerator + ISchemaAdapter + IOutputValidator + IEnforcementPlanResolver collaborators. Rejects non-string ExtraParameters.model overrides (null, number, object, array, boolean, blank strings) before dispatch — JsonDeepMerge would replace the wire model with an invalid value. Extracts effective target from ExtraParameters.model (precedence) or request.Model and passes it to the resolver for model binding. Three overloads: generic `<T>`, runtime `Type`, explicit `JsonNode` schema (returns `JsonElement`, no CLR binding). Rejects unsupported preflight with diagnostics and zero client calls.
- Attempt tests: `src/Cisharpai.Tests/StructuredOutput/Attempts/StructuredOutputAttemptExecutorTests.cs` — NSubstitute tests covering success, preflight rejection, provider failure, refusal, incomplete, JSON syntax error, schema mismatch, binding failure, cancellation, explicit schema, runtime type, source response preservation, original request immutability, constructor validation, polymorphic binding (missing discriminator → BindingFailure, with discriminator → Success, for both generic and runtime Type paths), and ExtraParameters `response_format` conflict detection.
- **`Correction/`** — Bounded correction orchestrator:
  - `CorrectionOrchestrator` — Static `ExecuteAsync<T>()` wraps the single-attempt primitive in a bounded retry loop. Delegate-based: accepts the executor as a `Func<>`, keeping the primitive independently callable. At most `1 + MaxCorrectionAttempts` provider calls; rejects negative budgets with `ArgumentOutOfRangeException`. On correctable failure, appends assistant (raw output) + user (diagnostic paths + messages) feedback without mutating the caller's original messages. Stops on success, terminal outcome (refusal, provider failure, incomplete, configuration failure), cancellation between attempts, or exhaustion. Uses a remaining-corrections countdown to avoid integer overflow at `int.MaxValue`. `AttemptOutcome.ConfigurationFailure = 7` distinguishes genuinely unsupported target type configuration from correctable model-output binding errors; classified as terminal and never correctable. Both binding paths (`Bind<T>` and `BindRuntime`) use contract metadata (`JsonTypeInfo.PolymorphismOptions`) to classify `NotSupportedException`: abstract types with registered polymorphic derived types produce correctable `BindingFailure` (missing discriminator), while types without polymorphic metadata produce terminal `ConfigurationFailure`.
- Correction tests: `src/Cisharpai.Tests/StructuredOutput/Correction/CorrectionOrchestratorTests.cs` — 21 NUnit tests covering invalid→valid, repeated-invalid exhaustion, zero budget, negative budget, terminal outcomes (4 cases including ConfigurationFailure), configuration failure stops with budget remaining, correctable binding failure retries, polymorphic binding failure corrected on retry, unsupported contract ConfigurationFailure with exactly one call, refusal reason preserved, cancellation before first and between attempts, caller message immutability, ordered usage aggregation, feedback content, blank/empty/null assistant message handling, and int.MaxValue budget with first-call success.
- **`Enforcement/`** — Enforcement plan resolution:
  - `EnforcementPlanResolver` — Implements `IEnforcementPlanResolver`. Scoped to a client instance: constructor receives `SchemaCapabilityProfile` and `IJsonOutputFeature?`. Uses `DeclaredModelIdentifier` from the profile for model binding — Strict requires a matching effective target when declared (null target = client default, assumed match; null declared = no check). Auto excludes Strict on model mismatch and considers only remaining caller-permitted paths. Resolves Strict (requires declared native strict + compatible schema + JSON feature + model match), JsonMode (requires JSON feature + compatible schema), Prompt (always supported), and Auto (strongest available permitted path: Strict → JsonMode → Prompt; rejects if none qualify). Never silently downgrades Strict. Never infers strict support from JSON feature presence alone.
- Enforcement tests: `src/Cisharpai.Tests/StructuredOutput/Enforcement/EnforcementPlanResolverTests.cs` — NUnit tests covering all four modes with enabled/disabled features, unknown strict support with JSON feature, restricted Auto fallback, zero calls on rejection, provider-route profiles (OpenAI, Azure OpenAI, Azure AI Inference, Anthropic, Cohere), cross-deployment isolation, and model binding (match, mismatch, case-insensitive, null declared, null target, Auto fallback with restricted permissions).
- Model binding dispatch tests: `src/Cisharpai.Tests/StructuredOutput/Enforcement/ModelBindingDispatchTests.cs` — Integration tests with concrete resolver + captured dispatch: strict-only Auto + mismatch → zero calls, Strict + Prompt allowed + mismatch → Prompt even with JSON available, matching target → Strict, late model override → same permission rules, default target handling.
- **`Validation/`** — Local JSON Schema validation:
  - `JsonSchemaValidator` — Implements `IOutputValidator`. Validates JSON responses against schemas using System.Text.Json before CLR binding. Two-phase: preflight rejects unsupported keywords, external/invalid $ref, non-progressing reference cycles, and depth > 64; validation checks type (object/array/string/number/integer/boolean/null), required, enum, const, additionalProperties, anyOf (nullable pattern shortcut), items, and local $ref resolution. Returns `ValidationDiagnostic` with instance path and failing keyword. No external schema libraries.
- Validation tests: `src/Cisharpai.Tests/StructuredOutput/Validation/JsonSchemaValidatorTests.cs` — 42 NUnit tests covering valid samples (purchase order, company with $ref, nullable fields, enums, tagged choices), type mismatches (integer/number/boolean/string), required fields, additional properties (root and nested), enum mismatches, const match/mismatch, anyOf/tagged choices (root/property level), local $ref resolution (valid, missing, external rejection), reference cycle detection, depth limits, unsupported keywords, null schema, root type mismatch, annotation keywords, and cross-target valid/invalid comparison.
- Contract tests: `src/Cisharpai.Tests/StructuredOutput/Contracts/` — focused NUnit tests for each contract type.
- **`src/Cisharpai.Tests/StructuredOutput/Fixtures/`** — Hand-authored test fixtures:
  - `FixtureModels.cs` — PurchaseOrder, identical-shaped LookupOrder/CancelOrder, NullabilityFixture, Company with local $ref, enum, object/base-class properties.
  - `FixtureJsonSamples.cs` — Valid, invalid, malformed, missing, null, wrong-type, extra-property JSON samples.
  - `SingleAttemptSubstitute.cs` — Scriptable test double returning pre-configured attempt outcomes.
  - `SingleAttemptSubstituteTests.cs` — Tests for the substitute.

## Testing Package — `src/Cisharpai.Testing/`

- `FakeChatCompletionClient` — Fake for `IChatCompletionClient` + all chat features. Response queues, defaults, request capture.
- `FakeEmbeddingClient` — Fake for `IEmbeddingClient` + embedding features.
- `FakeRerankerClient` — Fake for `IRerankerClient`. Response queue, default, request capture, `Reset()`. No feature flags (no optional rerank features exist).
- `FakeTokenCounter` — Fake for `ITokenCounter`. Count queue, default, text capture, `Reset()`. No feature flags.
- `FakeRetriever` — Fake for `IRetriever`. Response queue, default, query capture `(Query, RetrievalOptions)`, `Reset()`. No feature flags.
- `FakeHostedRetrievalFeature` — Fake for `IHostedRetrievalFeature`. Per-store `FakeRetriever` dictionary; `AddStore`, `ForStore`, `GetRetriever`, `StoreIds`, `Reset`.
- `FakeRagPipeline` — Fake for `IRagPipeline`. Response queue, default, query capture for both `AskAsync` and `AskStreamingAsync`, `Reset()`.
- `FakeChunkEnricher` — Fake for `IChunkEnricher`. Pass-through by default, optional `SummaryFactory`, context/chunk capture, `Reset()`.
- `FakeQueryTransformer` — Fake for `IQueryTransformer`. Response queue, default, query capture, `Reset()`.
- `FakeResponses` — Static factories: `Chat`, `ChatError`, `ToolCall`, `ToolCalls`, `GroundedChat`, `StreamingChunks`, `Embedding`, `Rerank`, `RerankError`, `TokenCounter`, `Retriever`, `RagAnswer`, `RagError`, `RagStreamingChunks`, `RagPipeline`, `QueryTransformer`, etc.
- `FakeChatFeatures` / `FakeEmbeddingFeatures` — `[Flags]` enums for selective feature registration.
- `FakeServiceCollectionExtensions` — DI helpers.

## Console App — `src/Cisharp.Console/`

Interactive Spectre.Console demo with scenarios for each provider/capability. Entry: `Program.cs`, scenarios in `Scenarios/`.

## Tests

### `src/Cisharpai.Tests/` (Unit)
Organized by provider folder: `OpenAi/`, `Anthropic/`, `Cohere/`, `Azure/AzureOpenAi/`, `Azure/AzureAiInference/`, `Azure/Common/`.
Also: `Models/`, `Features/`, `DependencyInjection/`, `Core/`, `Testing/`, `Rag/`.

### `src/Cisharpai.Tests.Common/`
- `DotEnvLoader` — Loads `.env` files.
- `TestEnvironmentVariables` — Constants for env var names.

### `src/Cisharpai.Integration.Tests/` (Integration — .NET 10 only)
Real API tests organized by provider folder. `EnvironmentConfigurationTests` validates all required env vars.

## Wiki — `wiki/`

Pages: `index.md`, `getting-started.md`, `openai.md`, `embeddings.md`, `rag.md`, `feature-extensions.md`, `json-output.md`, `grounded-chat.md`, `provider-features.md`, `tool-calling.md`, `vision.md`, `streaming.md`, `testing.md`.

## CI/CD

- `.github/workflows/ci.yml` — Build + unit tests + integration tests. .NET 8 & 10.
- `.github/workflows/pipeline.yml` — Versioned build + NuGet publish on tags.
- `.github/workflows/codeql.yml` — CodeQL security scanning.
- `scripts/build.ps1` — PowerShell build script: restore, build, test, pack 10 projects.
- `GitVersion.yml` — ContinuousDeployment mode.
