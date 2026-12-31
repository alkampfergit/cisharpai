# Implementation Plan: Enforcement Request Modes

**Branch**: `feature/132-enforcement-modes` | **Date**: 2026-12-26 | **Spec**: [spec.md](spec.md)

## Summary

Implement `EnforcementPlanResolver` in `src/Cisharpai.StructuredOutput/Enforcement/`.
The resolver is scoped to a client instance: it receives `SchemaCapabilityProfile` and
the nullable `IJsonOutputFeature` at construction (approach B). The `IEnforcementPlanResolver`
interface and its `Resolve(SchemaEnforcement, SchemaAdaptationResult)` signature stay unchanged.
Add `SupportsNativeStrict` to `SchemaCapabilityProfile`. Add `response_format` conflict
detection in the executor's preflight path.

## Technical Context

**Language/Version**: C# / .NET 8.0 + .NET 10.0

**Primary Dependencies**: System.Text.Json (no third-party schema library)

**Testing**: NUnit, NSubstitute

## Files

### New files

| File | Purpose |
|------|---------|
| `src/Cisharpai.StructuredOutput/Enforcement/EnforcementPlanResolver.cs` | Concrete `IEnforcementPlanResolver` scoped to client capabilities |
| `src/Cisharpai.Tests/StructuredOutput/Enforcement/EnforcementPlanResolverTests.cs` | Unit tests for all enforcement modes and edge cases |

### Modified files

| File | Change |
|------|--------|
| `src/Cisharpai.StructuredOutput/Adaptation/SchemaCapabilityProfile.cs` | Add `SupportsNativeStrict` property |
| `src/Cisharpai.StructuredOutput/Attempts/StructuredOutputAttemptExecutor.cs` | Add `response_format` conflict check in preflight |
| `src/Cisharpai.Tests/StructuredOutput/Attempts/StructuredOutputAttemptExecutorTests.cs` | Add conflict-detection tests |

### Unchanged files

| File | Reason |
|------|--------|
| `src/Cisharpai.StructuredOutput/Contracts/IEnforcementPlanResolver.cs` | Interface stays unchanged per owner direction |
| `src/Cisharpai.StructuredOutput/Contracts/EnforcementPlan.cs` | Record stays unchanged |

## Implementation Steps

1. Add `SupportsNativeStrict` boolean property to `SchemaCapabilityProfile`.
2. Create `EnforcementPlanResolver` implementing `IEnforcementPlanResolver`:
   - Constructor takes `SchemaCapabilityProfile` and `IJsonOutputFeature?`.
   - `Resolve()` applies the enforcement policy table:
     - **Strict**: requires `SupportsNativeStrict`, `IsCompatible`, and non-null JSON feature.
     - **JsonMode**: requires non-null JSON feature; sets `ProviderEnforcesSchema = false`.
     - **Prompt**: always supported; `ProviderEnforcesSchema = false`.
     - **Auto**: tries Strict → JsonMode → Prompt among available paths; rejects if none qualify.
3. Add `response_format` conflict detection in `StructuredOutputAttemptExecutor` preflight.
4. Write NUnit tests covering:
   - All four modes with enabled/disabled features.
   - Unknown strict support with JSON feature present.
   - Restricted Auto fallback.
   - Zero calls on rejection.
   - Conflicting ExtraParameters.
   - Provider-route profiles (OpenAI, Azure, Anthropic, Cohere).
5. Verify tests pass on both target frameworks.
