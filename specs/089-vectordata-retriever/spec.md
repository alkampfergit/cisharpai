# Feature Specification: Microsoft.Extensions.VectorData → IRetriever Adapter

**Feature Branch**: `089-vectordata-retriever`

**Created**: 2026-12-18

**Status**: Draft

**Input**: User description: "An adapter that turns any Microsoft.Extensions.VectorData (MEVD) collection into an IRetriever. This keeps storage firmly out of Cisharpai's scope while instantly giving users Qdrant, pgvector, Azure AI Search, Elasticsearch, and every other MEVD provider."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Retrieve chunks from any MEVD-backed vector store (Priority: P1)

A developer who has already registered a Microsoft.Extensions.VectorData collection (e.g. Qdrant, pgvector, Elasticsearch) wants to use it as the retrieval backend in a Cisharpai RAG pipeline. They wrap their existing MEVD collection with the adapter and immediately get an `IRetriever` they can plug into the pipeline — no storage code, no provider-specific retrieval logic.

**Why this priority**: This is the core value proposition — bridging the MEVD ecosystem to Cisharpai's retrieval abstraction. Without this, users must write custom adapter code for every vector store.

**Independent Test**: Can be fully tested by creating a mock MEVD collection, wrapping it with the adapter, calling `RetrieveAsync` with a query, and verifying that ranked `ScoredChunk` results are returned with correct text, metadata, and scores.

**Acceptance Scenarios**:

1. **Given** a registered MEVD collection containing embedded documents, **When** the developer calls `RetrieveAsync` with a natural-language query and `RetrievalOptions`, **Then** the adapter returns `ScoredChunk` results ranked by relevance in descending order.
2. **Given** a registered MEVD collection, **When** the developer specifies `TopK` and `MinScore` in `RetrievalOptions`, **Then** only the top-K results above the minimum score threshold are returned.
3. **Given** a registered MEVD collection, **When** the MEVD search returns no results, **Then** the adapter returns an empty list without error.

---

### User Story 2 - Map MEVD records to TextChunks via user-supplied or convention-based mapping (Priority: P1)

A developer's MEVD records have domain-specific schemas (custom fields, different property names). The adapter accepts a user-supplied mapping function that extracts `TextChunk` fields from each MEVD record. For common cases, a convention-based default mapping is available so users with standard schemas can get started without writing any mapping code.

**Why this priority**: Without record-to-TextChunk mapping, the adapter cannot produce `ScoredChunk` results. This is essential for the adapter to function.

**Independent Test**: Can be tested by providing a custom mapping function that extracts text and metadata from a mock record, verifying the resulting `TextChunk` has correct `DocumentId`, `Text`, and `Metadata` values.

**Acceptance Scenarios**:

1. **Given** MEVD records with non-standard field names, **When** the developer provides a custom mapping function, **Then** the adapter uses that function to convert each search result into a `TextChunk`.
2. **Given** MEVD records following the default convention (a text property and a key property), **When** no custom mapping is provided, **Then** the adapter applies a convention-based default mapping to produce `TextChunk` results.

---

### User Story 3 - Register the adapter via dependency injection (Priority: P2)

A developer using `Microsoft.Extensions.DependencyInjection` wants to register the MEVD-backed retriever with a single extension method call, so it integrates seamlessly with their existing DI-configured RAG pipeline.

**Why this priority**: DI registration is the standard Cisharpai pattern for all services. Without it, the adapter is usable but doesn't follow the established convention.

**Independent Test**: Can be tested by calling the DI extension method, resolving `IRetriever` from the service provider, and verifying it is an instance of the adapter backed by the registered MEVD collection.

**Acceptance Scenarios**:

1. **Given** a service collection with a registered MEVD collection, **When** the developer calls `AddVectorDataRetriever`, **Then** an `IRetriever` backed by that collection is registered and resolvable.
2. **Given** a service collection, **When** the developer provides a custom record mapping function during registration, **Then** the resolved `IRetriever` uses that mapping.

---

### User Story 4 - Apply metadata filters to MEVD searches (Priority: P2)

A developer wants to filter retrieval results by metadata (e.g. only chunks from a specific document or category). The adapter maps `RetrievalOptions.MetadataEquals` filters to the MEVD search, so filtering happens at the vector store level where possible.

**Why this priority**: Metadata filtering is a core `RetrievalOptions` capability. The adapter must honour it to be a conforming `IRetriever` implementation.

**Independent Test**: Can be tested by setting `MetadataEquals` on `RetrievalOptions`, performing a retrieval, and verifying only matching results are returned.

**Acceptance Scenarios**:

1. **Given** MEVD records with metadata fields, **When** the developer specifies `MetadataEquals` filters in `RetrievalOptions`, **Then** only records matching all filter criteria are returned.
2. **Given** filters that match no records, **When** retrieval is performed, **Then** an empty list is returned without error.

---

### Edge Cases

- What happens when the MEVD collection is empty? The adapter returns an empty list.
- What happens when the user-supplied mapping function throws? The exception propagates to the caller (no silent swallowing).
- What happens when `RetrievalOptions.ProviderQuery` is set? The adapter either maps it to MEVD-specific options via a dedicated `IRetrievalQueryExtension` implementation, or throws `ArgumentException` if the extension type is unsupported (consistent with existing retrievers).
- What happens when `TopK` is null? The adapter uses a sensible default (consistent with existing retriever behaviour).
- What happens when the MEVD search returns scores on a different scale? Scores are passed through as-is; `ScoredChunk.Score` already documents that scales are provider-specific and not comparable across backends.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The adapter MUST accept any `VectorStoreRecordCollection<TKey, TRecord>` and expose it as an `IRetriever`.
- **FR-002**: The adapter MUST embed the query string into a vector using an `IEmbeddingClient` and pass that vector to the MEVD collection's vector search.
- **FR-003**: The adapter MUST map `RetrievalOptions.TopK` to the MEVD search's result count parameter.
- **FR-004**: The adapter MUST map `RetrievalOptions.MinScore` to post-filter results below the threshold (or delegate to MEVD if the store supports it natively).
- **FR-005**: The adapter MUST map `RetrievalOptions.MetadataEquals` to MEVD filter expressions where the store supports filtering, falling back to in-memory post-filtering using the existing `RetrievalFiltering` utility.
- **FR-006**: The adapter MUST convert each MEVD search result into a `TextChunk` using either a user-supplied mapping function or a convention-based default.
- **FR-007**: The adapter MUST return results as `IReadOnlyList<ScoredChunk>` ranked by descending relevance score.
- **FR-008**: The adapter MUST support a DI extension method `AddVectorDataRetriever<TKey, TRecord>()` for registration in `IServiceCollection`.
- **FR-009**: The adapter MUST be packaged as `Cisharpai.VectorData` and added to the build/pack pipeline.
- **FR-010**: The adapter MUST reject unsupported `ProviderQuery` extensions with `ArgumentException`, consistent with existing retrievers.

### Key Entities

- **VectorDataRetriever<TKey, TRecord>**: The adapter class that wraps a MEVD collection and implements `IRetriever`. Parameterized by the MEVD record's key type and record type.
- **Record Mapping Function**: A user-supplied `Func<TRecord, double, TextChunk>` (or similar delegate) that converts an MEVD search result and its score into a `TextChunk`.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A developer can connect any MEVD-backed vector store (Qdrant, pgvector, Elasticsearch, Azure AI Search) to a Cisharpai RAG pipeline with fewer than 5 lines of configuration code.
- **SC-002**: All `RetrievalOptions` capabilities (`TopK`, `MinScore`, `MetadataEquals`) function correctly when backed by a MEVD collection.
- **SC-003**: The adapter's retrieval results are indistinguishable in shape from those of `InMemoryRetriever` or `OpenAiFileSearchRetriever` — consumers of `IRetriever` require no changes.
- **SC-004**: All new code is covered by unit tests using mocked MEVD collections (no real vector store required).
- **SC-005**: The package builds, packs, and passes CI on both .NET 8.0 and .NET 10.

## Assumptions

- The dependency on issue #84 (`IRetriever` with `RetrievalOptions`) is fully resolved (confirmed: #84 is CLOSED).
- `Microsoft.Extensions.VectorData.Abstractions` is the only MEVD package dependency — no concrete store packages are referenced by the adapter.
- The adapter requires an `IEmbeddingClient` to embed query strings, since MEVD's vector search expects a pre-computed vector, not raw text.
- MEVD's filter expression API is sufficiently expressive to map `MetadataEquals` string-equality filters. If not, the adapter falls back to in-memory post-filtering.
- The convention-based default mapping assumes the MEVD record has identifiable text and key properties (via attributes or naming convention). Users with non-standard schemas must provide a custom mapping function.
- No breaking changes to the existing `IRetriever` interface or `RetrievalOptions` are required.
