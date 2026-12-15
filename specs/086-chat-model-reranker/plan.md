# Implementation Plan: Chat-Model Reranker

**Branch**: `feature/086-chat-model-reranker` | **Date**: 2026-12-07 | **Spec**: [spec.md](./spec.md)
**Issue**: #86 | **PR base**: `develop`

## Summary

Add `ChatModelReranker` to `Cisharpai.Rag` — an `IRerankerClient` implementation that uses any
`IChatCompletionClient` with `IJsonOutputFeature` to score document relevance via a structured
prompt. This provides a universal reranking fallback for all five providers.

## Technical Context

- Language/platform: C#, .NET 8.0 and .NET 10.0.
- Dependencies: `Cisharpai` core (for `IChatCompletionClient`, `IJsonOutputFeature`, `IRerankerClient`),
  `System.Text.Json` for response parsing.
- Testing: NUnit + `FakeChatCompletionClient` from `Cisharpai.Testing`.

## Constitution Check

| Principle | Compliance |
|-----------|-----------|
| I. Unified Abstraction | Implements the existing `IRerankerClient` — works with any provider's chat client. |
| II. No Exceptions for API Errors | JSON parse failures and chat errors return `IsSuccess=false`. |
| III. Debuggability First | Model name surfaced in response. |
| IV. Immutability | Options record is immutable. |
| V. Test-Driven Quality | Full unit test coverage with `FakeChatCompletionClient`. |
| VI. Multi-Target | No framework-specific APIs. |
| VII. Documentation | Wiki updated, release notes updated. |

## Key Design Decisions

### D1 — JsonMode over JsonSchema

All five providers support `JsonMode`. `JsonSchema` offers stricter enforcement but is not
universally supported. Using `JsonMode` with a clear prompt achieves reliable JSON across all
providers.

### D2 — Prompt design

The system prompt instructs the model to return a JSON object with a `results` array. Each
element has `index` (zero-based document position) and `relevance_score` (0.0–1.0). The user
message lists the query and numbered documents. Temperature is set to 0 for deterministic output.

### D3 — Feature detection at construction time

The constructor validates that the chat client's `Features` collection contains
`IJsonOutputFeature`. This fails fast rather than at the first `RerankAsync` call.

## Project Structure

### Source changes

```text
src/Cisharpai.Rag/
├── Reranking/
│   ├── ChatModelReranker.cs          (new)
│   └── ChatModelRerankerOptions.cs   (new)
└── ServiceCollectionExtensions.cs    (+ AddChatModelReranker)

src/Cisharpai.Tests/Rag/
└── Reranking/
    └── ChatModelRerankerTests.cs     (new)
```

## Testing Strategy

| Layer | Coverage |
|-------|----------|
| Unit tests (`FakeChatCompletionClient`) | Prompt construction, JSON parsing, score sorting, TopN, error propagation, malformed JSON, options |
| DI tests | Registration, resolution, options binding |
