# Implementation Plan: Bounded Correction

**Branch**: `feature/133-bounded-correction` | **Date**: 2026-12-26 | **Spec**: [spec.md](spec.md)

## Summary

Add a `CorrectionOrchestrator` that wraps the single-attempt executor in a bounded loop. On correctable failure, it appends diagnostic feedback (validation path + message) as an assistant→user exchange without mutating the caller's messages. Stops on success, terminal outcome, cancellation, or exhaustion. Returns ordered attempts with aggregated usage.

## Technical Context

**Language/Version**: C# / .NET 8.0 + .NET 10

**Primary Dependencies**: System.Text.Json (no third-party schema library)

**Testing**: NUnit + `SingleAttemptSubstitute` (scripted test double)

**Project Type**: Library

## Constitution Check

- Single new static class — no new projects, no new dependencies.
- Builds on existing `StructuredOutputAttemptExecutor`, `ErrorPrecedence`, `StructuredOutputResult<T>`, `SingleAttemptSubstitute`.
- Provider-independent.

## Project Structure

### Source Code

```text
src/Cisharpai.StructuredOutput/
└── Correction/
    └── CorrectionOrchestrator.cs     # Bounded correction loop

src/Cisharpai.Tests/StructuredOutput/
└── Correction/
    └── CorrectionOrchestratorTests.cs # NUnit tests
```

No new projects. No changes to existing files beyond this feature's folder.

## Design Decisions

1. **Delegate-based executor injection**: The orchestrator accepts a `Func<ChatCompletionRequest, StructuredOutputOptions, CancellationToken, Task<StructuredOutputResult<T>>>` delegate rather than depending directly on the sealed `StructuredOutputAttemptExecutor`. This enables testing with `SingleAttemptSubstitute` without extracting interfaces or using mocking frameworks on sealed types.

2. **Static class**: No instance state needed — the entire correction loop is a pure function of its inputs plus the executor delegate.

3. **Feedback as conversation exchange**: Each correctable failure appends `assistant(rawJson) + user(diagnostics)` to the conversation. The original caller messages are never mutated — a new `ChatCompletionRequest` is built each time from the original plus accumulated feedback.
