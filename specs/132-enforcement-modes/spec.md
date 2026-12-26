# Feature Specification: Enforcement Request Modes

**Feature Branch**: `feature/132-enforcement-modes`

**Created**: 2026-12-26

**Status**: Approved

**Input**: Issue #132 — Enforce strict, JSON, prompt and automatic request modes

## User Scenarios & Testing

### User Story 1 - Strict mode requires declared native strict support (Priority: P1)

A developer requests `SchemaEnforcement.Strict`. The resolver checks that
the client's `SchemaCapabilityProfile` explicitly declares native strict
support (`SupportsNativeStrict = true`), the adapted schema is compatible
(`IsCompatible = true`), and the `IJsonOutputFeature` dispatch feature is
available. If any condition fails, the plan is rejected — never silently
downgraded.

**Acceptance Scenarios**:

1. **Given** native strict support declared, compatible schema, JSON feature present,
   **When** Strict requested, **Then** plan is supported with `ProviderEnforcesSchema = true`.
2. **Given** JSON feature present but native strict NOT declared,
   **When** Strict requested, **Then** plan is rejected with reason.
3. **Given** native strict declared but schema is incompatible,
   **When** Strict requested, **Then** plan is rejected with reason.
4. **Given** native strict declared and schema compatible but no JSON feature,
   **When** Strict requested, **Then** plan is rejected with reason.

### User Story 2 - JsonMode requires JSON feature and local validation (Priority: P1)

A developer requests `SchemaEnforcement.JsonMode`. The resolver checks the
JSON output feature is available and sets `ProviderEnforcesSchema = false`,
`LibraryValidatesSchema = true`. Unsupported pipeline keywords in the adapted
schema fail preflight even in this fallback mode.

**Acceptance Scenarios**:

1. **Given** JSON feature present, **When** JsonMode requested,
   **Then** supported, provider does not enforce, library validates.
2. **Given** no JSON feature, **When** JsonMode requested,
   **Then** plan is rejected.
3. **Given** JSON feature present but schema has unsupported keywords,
   **When** JsonMode requested, **Then** plan is rejected (keyword failures are preflight errors).

### User Story 3 - Prompt mode always supported with local validation (Priority: P1)

A developer requests `SchemaEnforcement.Prompt`. The resolver always supports
it; the library validates and deserializes locally.

**Acceptance Scenarios**:

1. **Given** any client, **When** Prompt requested,
   **Then** plan is supported with `ProviderEnforcesSchema = false`, library validates.

### User Story 4 - Auto selects strongest permitted path (Priority: P1)

A developer requests `SchemaEnforcement.Auto`. The resolver tries paths in
order (Strict → JsonMode → Prompt) but only among those the caller permits
and that are available. Auto rejects if no path qualifies.

**Acceptance Scenarios**:

1. **Given** native strict, compatible schema, JSON feature,
   **When** Auto requested, **Then** resolves to Strict.
2. **Given** no native strict but JSON feature present,
   **When** Auto requested, **Then** resolves to JsonMode.
3. **Given** incompatible schema but JSON feature present,
   **When** Auto requested, **Then** resolves to JsonMode (skips Strict).
4. **Given** no JSON feature,
   **When** Auto requested, **Then** resolves to Prompt.
5. **Given** restricted Auto (only Strict permitted) but Strict not viable,
   **When** Auto requested, **Then** plan is rejected.

### User Story 5 - Conflicting ExtraParameters detected at preflight (Priority: P1)

A developer submits a request with `ExtraParameters` containing a
`response_format` key. The executor detects this conflicts with the
enforcement plan and rejects before dispatch, preserving unrelated extras.

**Acceptance Scenarios**:

1. **Given** ExtraParameters with `response_format`,
   **When** enforcement plan would set response format,
   **Then** preflight rejection with clear reason, zero provider calls.
2. **Given** ExtraParameters with unrelated keys only,
   **When** any enforcement mode, **Then** plan succeeds, extras preserved.

### User Story 6 - Provider-route coverage with offline captures (Priority: P2)

Offline tests exercise the resolver against profiles modelling OpenAI,
Azure OpenAI, Azure AI Inference, Anthropic, and Cohere capabilities.
No live credentials. Both net8.0 and net10.0 targets.
