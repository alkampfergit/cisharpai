# Feature Specification: Cross-Provider Reranker with Chat-Model Fallback

**Feature Branch**: `feature/086-chat-model-reranker`

**Created**: 2026-12-07

**Status**: Approved (issue #86)

**Input**: GitHub issue #86 — "RAG Phase 4.2: cross-provider reranker support with chat-model fallback"

## Scope Decisions

| Question | Decision |
|----------|----------|
| Which providers? | **All** — any `IChatCompletionClient` that exposes `IJsonOutputFeature` can be used as a reranker. |
| JSON output mode | **JsonMode** (not JsonSchema) for maximum provider compatibility. All five providers support it. |
| Score scale | 0.0–1.0 floating-point, matching the semantics of `RerankResult.RelevanceScore`. |
| Where does it live? | `Cisharpai.Rag` — it depends on core abstractions and logically belongs with the RAG pipeline. |

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Rerank documents with any chat model (Priority: P1)

A developer building a RAG pipeline has no access to a dedicated reranking API (e.g. Cohere)
but has a chat completion client configured for any provider. They create a `ChatModelReranker`
wrapping their chat client and use it as the pipeline's reranker. The reranker prompts the model
to score each document's relevance and returns ranked results via the standard `IRerankerClient`
contract.

**Why this priority**: Core purpose of the feature — universal reranking without a dedicated API.

**Independent Test**: Create a `ChatModelReranker` with a `FakeChatCompletionClient`, queue a
JSON response with scores, call `RerankAsync`, and assert ranked results.

**Acceptance Scenarios**:

1. **Given** a `ChatModelReranker` wrapping any chat client, **When** `RerankAsync` is called with
   a query and three documents, **Then** the response has `IsSuccess = true` and results sorted
   by descending relevance score.
2. **Given** `TopN = 2` and five documents, **When** the call completes, **Then** only the top 2
   results are returned.
3. **Given** the chat model returns malformed JSON, **When** the call completes, **Then** the
   response has `IsSuccess = false` with an `ErrorMessage` and no exception is thrown.
4. **Given** the underlying chat client returns `IsSuccess = false`, **When** the call completes,
   **Then** the error is propagated as `IsSuccess = false` on the `RerankResponse`.

---

### User Story 2 - Wire ChatModelReranker into the RAG pipeline via DI (Priority: P2)

A developer registers the `ChatModelReranker` through DI so it is automatically available to the
RAG pipeline builder.

**Why this priority**: Consistency with the existing DI patterns in the library.

**Independent Test**: Build a service collection, register `ChatModelReranker`, resolve
`IRerankerClient`, and assert the concrete type.

**Acceptance Scenarios**:

1. **Given** `AddChatModelReranker()` with a chat client factory, **When** `IRerankerClient` is
   resolved, **Then** a `ChatModelReranker` is returned.
2. **Given** `AddChatModelReranker()` without explicit options, **When** the reranker is used,
   **Then** it uses sensible defaults (temperature 0, JsonMode).

---

### User Story 3 - Use ChatModelReranker in the pipeline builder (Priority: P2)

A developer uses `RagPipelineBuilder.WithReranker()` passing a `ChatModelReranker` instance.

**Why this priority**: Builder is the primary pipeline construction path.

**Independent Test**: Build a pipeline with `ChatModelReranker`, call `AskAsync`, assert
documents are reranked.

**Acceptance Scenarios**:

1. **Given** a pipeline built with `ChatModelReranker`, **When** `AskAsync` is called, **Then**
   the reranker scores and reorders the retrieved chunks.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: `ChatModelReranker` MUST implement `IRerankerClient`.
- **FR-002**: `ChatModelReranker` MUST accept any `IChatCompletionClient` whose `Features`
  collection contains `IJsonOutputFeature`.
- **FR-003**: The reranker MUST prompt the model to score each document on a 0.0–1.0 scale
  and return results sorted by descending score.
- **FR-004**: The reranker MUST respect `TopN` from `RerankRequest`, returning at most N results.
- **FR-005**: The reranker MUST use `JsonMode` for the JSON output to maximize provider
  compatibility.
- **FR-006**: Malformed JSON from the model MUST result in `IsSuccess = false`, not an exception.
- **FR-007**: Chat client errors MUST propagate as `IsSuccess = false` on the `RerankResponse`.
- **FR-008**: The reranker MUST use temperature 0 for deterministic scoring.
- **FR-009**: `ChatModelRerankerOptions` MUST allow customizing the system prompt, temperature,
  and model override.
- **FR-010**: DI extension `AddChatModelReranker` MUST be provided in `Cisharpai.Rag`.

### Key Entities

- **ChatModelReranker** — `IRerankerClient` implementation that delegates scoring to a chat model.
- **ChatModelRerankerOptions** — configuration for prompt, temperature, and model override.

## Success Criteria *(mandatory)*

- **SC-001**: Any provider's chat client can be used for reranking without provider-specific code.
- **SC-002**: The reranker integrates seamlessly with the existing RAG pipeline and builder.
- **SC-003**: All error modes are observable without try/catch.
- **SC-004**: Tests pass using `FakeChatCompletionClient` with no real API calls.
- **SC-005**: Full unit test suite green on both .NET 8.0 and .NET 10.

## Out of Scope

- Dedicated reranking API integrations (Jina, Voyage) — future phase.
- Streaming reranking.
- Batching of large document sets across multiple chat requests.
