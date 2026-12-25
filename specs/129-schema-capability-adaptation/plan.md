# Implementation Plan: Schema Capability Adaptation

**Branch**: `feature/129-schema-capability-adaptation` | **Date**: 2026-12-25 | **Spec**: [spec.md](spec.md)

## Summary

Add `SchemaCapabilityProfile` (immutable record) and `SchemaAdapter` (implements `ISchemaAdapter`)
to `src/Cisharpai.StructuredOutput/Adaptation/`. The adapter receives the profile via constructor
injection and walks a deep-cloned schema, performing equivalent rewrites or reporting incompatibilities.
Tests in `src/Cisharpai.Tests/StructuredOutput/Adaptation/` exercise canonical fixtures against
multiple profiles.

## Technical Context

**Language/Version**: C# / .NET 8.0 + .NET 10.0

**Primary Dependencies**: System.Text.Json (no third-party schema library)

**Testing**: NUnit, NSubstitute

## Files

### New files

| File | Purpose |
|------|---------|
| `src/Cisharpai.StructuredOutput/Adaptation/SchemaCapabilityProfile.cs` | Immutable capability flags |
| `src/Cisharpai.StructuredOutput/Adaptation/SchemaAdapter.cs` | `ISchemaAdapter` implementation |
| `src/Cisharpai.Tests/StructuredOutput/Adaptation/SchemaAdapterTests.cs` | Unit tests |

### Existing files (no changes)

| File | Reason |
|------|--------|
| `src/Cisharpai.StructuredOutput/Contracts/ISchemaAdapter.cs` | Contract stays unchanged per #131 |
| `src/Cisharpai.StructuredOutput/Contracts/EnforcementPlan.cs` | Unchanged per #131 |

## Implementation Steps

1. Create `SchemaCapabilityProfile` sealed record with boolean capability flags.
2. Create `SchemaAdapter` implementing `ISchemaAdapter`:
   - Constructor takes `SchemaCapabilityProfile`.
   - `Adapt()` deep-clones input, walks all nodes, checks each construct against profile.
   - Performs equivalent rewrites (`const` → single-value `enum`).
   - Reports incompatible constructs with schema path via `ValidationDiagnostic`.
3. Write NUnit tests exercising all canonical fixtures against permissive and restrictive profiles.
4. Verify tests pass on both target frameworks.
