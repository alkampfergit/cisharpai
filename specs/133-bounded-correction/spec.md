# Feature Specification: Bounded Correction with Per-Attempt Diagnostics

**Feature Branch**: `feature/133-bounded-correction`

**Created**: 2026-12-26

**Status**: Approved

**Input**: Issue #133 — [Phase 1 · AG-07c] Add bounded correction with per-attempt diagnostics

## User Scenarios & Testing

### User Story 1 - Correction recovers invalid output (Priority: P1)

A caller invokes structured output with `MaxCorrectionAttempts = 1`. The model's first response fails schema validation; the orchestrator appends concise diagnostic feedback and retries. The second attempt succeeds.

**Why this priority**: This is the core value — automatic recovery from correctable model errors.

**Independent Test**: Script invalid→valid via `SingleAttemptSubstitute`, assert success with two ordered attempts and aggregated tokens.

**Acceptance Scenarios**:

1. **Given** `MaxCorrectionAttempts = 1` and the model returns invalid JSON on the first call, **When** the orchestrator retries with feedback, **Then** it succeeds on the second call with both attempts preserved in order.
2. **Given** feedback messages are appended, **When** the orchestrator builds the correction request, **Then** the caller's original `ChatCompletionRequest.Messages` are not mutated.

---

### User Story 2 - Exhaustion stops after budget (Priority: P1)

When all correction attempts are exhausted without success, the orchestrator returns failure with the full ordered attempt list.

**Why this priority**: Prevents infinite loops and reports diagnostics for debugging.

**Independent Test**: Script repeated-invalid outcomes, assert failure after exactly `1 + N` calls.

**Acceptance Scenarios**:

1. **Given** `MaxCorrectionAttempts = 2` and three consecutive correctable failures, **When** the budget is exhausted, **Then** the result is failure with exactly 3 attempts and aggregated usage.

---

### User Story 3 - Zero budget passes through (Priority: P1)

With `MaxCorrectionAttempts = 0` (default), the orchestrator makes exactly one call — equivalent to calling the single-attempt primitive directly.

**Acceptance Scenarios**:

1. **Given** `MaxCorrectionAttempts = 0`, **When** the single call fails, **Then** the result is failure with exactly 1 attempt.
2. **Given** `MaxCorrectionAttempts = 0`, **When** the single call succeeds, **Then** the result is success with exactly 1 attempt.

---

### User Story 4 - Terminal and negative-budget guards (Priority: P2)

Negative budgets are rejected before dispatch. Terminal outcomes (refusal, provider failure, incomplete response) stop the loop immediately regardless of remaining budget.

**Acceptance Scenarios**:

1. **Given** `MaxCorrectionAttempts = -1`, **When** the orchestrator is called, **Then** `ArgumentOutOfRangeException` is thrown before any provider call.
2. **Given** `MaxCorrectionAttempts = 2` and the model refuses on the first call, **When** the orchestrator receives the refusal, **Then** it stops immediately with 1 attempt.

---

### User Story 5 - Cancellation between attempts (Priority: P2)

The orchestrator checks `CancellationToken` between attempts, allowing callers to abort mid-correction.

**Acceptance Scenarios**:

1. **Given** `MaxCorrectionAttempts = 2` and the token is cancelled after the first failed attempt, **When** the orchestrator checks between attempts, **Then** `OperationCanceledException` is thrown.

---

### Edge Cases

- Preflight rejection (zero attempts from executor) with terminal outcome stops immediately.
- Feedback formatting with zero diagnostics uses a generic message per outcome type.

## Requirements

### Functional Requirements

- **FR-001**: Orchestrator MUST allow at most `1 + MaxCorrectionAttempts` provider calls.
- **FR-002**: Orchestrator MUST reject negative `MaxCorrectionAttempts` with `ArgumentOutOfRangeException`.
- **FR-003**: Orchestrator MUST stop on success, terminal outcomes, cancellation, or exhaustion.
- **FR-004**: Orchestrator MUST NOT mutate the caller's original `ChatCompletionRequest.Messages`.
- **FR-005**: Feedback MUST include validation diagnostics (instance path + message) for correctable failures.
- **FR-006**: Result MUST include all attempts in order with aggregated prompt and completion tokens.
- **FR-007**: The single-attempt primitive (`StructuredOutputAttemptExecutor.ExecuteAsync`) MUST remain independently callable.

### Key Entities

- **CorrectionOrchestrator**: Static class in `Correction/` folder that wraps the single-attempt primitive in a bounded retry loop.

## Success Criteria

- **SC-001**: All test scenarios pass on both `net8.0` and `net10.0`.
- **SC-002**: Call counts match `1 + MaxCorrectionAttempts` exactly on exhaustion.
- **SC-003**: Caller messages are unchanged after orchestrator returns.

## Assumptions

- The single-attempt primitive (AG-07a, #131) is merged and stable.
- `ErrorPrecedence.IsCorrectable()` and `IsTerminal()` correctly classify all `AttemptOutcome` values.
- Provider-independent: no provider-specific behaviour in the correction loop.
