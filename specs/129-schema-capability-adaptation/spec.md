# Feature Specification: Schema Capability Adaptation

**Feature Branch**: `feature/129-schema-capability-adaptation`

**Created**: 2026-12-25

**Status**: Approved

**Input**: Issue #129 — Adapt canonical schemas to declared provider capabilities

## User Scenarios & Testing

### User Story 1 - Adapt a canonical schema for a strict provider (Priority: P1)

A developer instantiates a `SchemaAdapter` with a strict capability profile
(e.g. OpenAI Strict: requires `additionalProperties: false` on every object,
all properties in `required`, no `anyOf`, no `$ref`). Calling `Adapt()` on a
canonical schema that already satisfies those constraints returns `IsCompatible = true`
with an independent deep-clone.

**Acceptance Scenarios**:

1. **Given** a PurchaseOrder schema with `additionalProperties: false` everywhere,
   **When** adapted with a strict profile, **Then** result is compatible with no issues.
2. **Given** the same canonical input, **When** adapted with two different profiles,
   **Then** each result is independent — mutating one does not affect the other or the original.

### User Story 2 - Report incompatibility for unsupported constructs (Priority: P1)

When a schema uses constructs the profile does not support (e.g. `anyOf`, `$ref`, `const`),
the adapter reports each unsupported construct with a schema path and explanation.
It never silently discards a constraint.

**Acceptance Scenarios**:

1. **Given** a schema with `anyOf` nullable pattern, **When** profile has `SupportsAnyOf = false`,
   **Then** result is incompatible with a diagnostic at the correct schema path.
2. **Given** a schema with `$ref`, **When** profile has `SupportsRef = false`,
   **Then** result is incompatible with a diagnostic naming the `$ref` path.

### User Story 3 - Equivalent rewrites (Priority: P1)

When a construct can be rewritten without data loss, the adapter performs the rewrite
(e.g. `const` → single-value `enum`). The result is compatible.

**Acceptance Scenarios**:

1. **Given** a schema with `"const": "lookup"`, **When** profile has `SupportsConst = false`
   but `SupportsAnyOf = true`, **Then** `const` is rewritten to `"enum": ["lookup"]` and
   result is compatible.

### User Story 4 - Nested identifier/payload pairing (Priority: P1)

The TaggedPropertyChoiceSchema exercises a nested `anyOf` with discriminator tags
(`const` identifiers) paired with payload properties. The adapter correctly handles
each branch.

**Acceptance Scenarios**:

1. **Given** TaggedPropertyChoiceSchema, **When** adapted with a permissive profile,
   **Then** result is compatible with no issues.
2. **Given** TaggedPropertyChoiceSchema, **When** adapted with a profile that lacks
   `anyOf` support, **Then** incompatibility is reported at the nested `payment/anyOf` path.

## Requirements

### Functional Requirements

- **FR-001**: `SchemaCapabilityProfile` MUST be an immutable sealed record in `Adaptation/`.
- **FR-002**: `SchemaAdapter` MUST accept `SchemaCapabilityProfile` via constructor injection.
- **FR-003**: `SchemaAdapter` MUST implement `ISchemaAdapter.Adapt(JsonNode, EnforcementPlan)`.
- **FR-004**: Adaptation MUST deep-clone the input — the original MUST remain untouched.
- **FR-005**: Unsupported constructs MUST be reported with schema path and explanation via `ValidationDiagnostic`.
- **FR-006**: Equivalent rewrites (e.g. `const` → `enum`) MUST be performed when lossless.
- **FR-007**: Non-equivalent constructs MUST NOT be silently discarded; `IsCompatible` MUST be `false`.
- **FR-008**: Separate adapter instances per profile — no shared mutable state.

## Success Criteria

- All NUnit tests pass on both `net8.0` and `net10.0`.
- Tests use hand-authored schemas and hand-built profiles, no provider dependency.
- Same canonical input reused across profiles yields independent results.
