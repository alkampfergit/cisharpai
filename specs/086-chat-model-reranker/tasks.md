# Tasks: Chat-Model Reranker

**Feature**: `feature/086-chat-model-reranker` | **Spec**: [spec.md](./spec.md) | **Plan**: [plan.md](./plan.md)

## Phase 1 — Implementation

- [x] **T001** Add `src/Cisharpai.Rag/Reranking/ChatModelRerankerOptions.cs` — immutable options.
- [x] **T002** Add `src/Cisharpai.Rag/Reranking/ChatModelReranker.cs` — `IRerankerClient` impl.
- [x] **T003** Add `AddChatModelReranker` DI extension to `ServiceCollectionExtensions.cs`.

## Phase 2 — Tests

- [x] **T004** Add `src/Cisharpai.Tests/Rag/Reranking/ChatModelRerankerTests.cs`.
- [x] **T005** Add DI registration tests for `ChatModelReranker`.

## Phase 3 — Documentation

- [x] **T006** Update `wiki/reranking.md` with ChatModelReranker usage.
- [x] **T007** Update `wiki/rag.md` with reranker fallback info.
- [x] **T008** Update `RELEASE_NOTES.md`.
- [x] **T009** Update `memories/project_overview.md`.

## Phase 4 — Verification

- [x] **T010** `dotnet build` and `dotnet test` green on .NET 8.0 and .NET 10.
