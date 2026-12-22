# Agent design decisions

[Overview](README.md) · [Delivery backlog](backlog.md) · [Discussion notes](discussion.md)

The original identifiers trace the design discussion. **Agreed** entries define the frozen architecture. **Proposed** entries preserve implementation options discussed before the freeze. They do not add release requirements. **Deferred** entries belong to follow-up work. The names used in examples may change during implementation.

## Conversation and execution

| ADR | Status | Decision |
|---|---|---|
| ADR-001 | Agreed | Keep agent instances stateless. Isolate mutable state by conversation and run. |
| ADR-002 | Agreed | Provide an optional interface for loading and saving conversations. See ADR-066 through ADR-072 for the final persistence boundary. |
| ADR-003 | Agreed | Support unattended and conversational execution using the same agent. |
| ADR-004 | Agreed | Let an agent request missing information when the conversation permits it. |
| ADR-005 | Proposed | Carry interaction capabilities on the execution context. |
| ADR-006 | Proposed | Offer both an immediate interaction handler and a deferred result that can resume in a new process. |
| ADR-007 | Proposed | Exclude unavailable actions from generated schemas and native tools. Always enforce policy at execution. |
| ADR-008 | Proposed | Separate conversation persistence from generic workflow checkpointing. |
| ADR-009 | Agreed | One interaction can contain multiple questions, including a single question. |
| ADR-010 | Proposed | Support developer-defined typed response forms alongside model-generated questions. |
| ADR-011 | Agreed | Use event sourcing as the programming model even when storage is in memory. |
| ADR-012 | Agreed | Give each conversation one event stream. |
| ADR-013 | Agreed | Correlate multiple runs within the stream by run ID. |
| ADR-014 | Agreed | Make a single logical step the fundamental execution primitive. |
| ADR-015 | Agreed | Implement continuous execution by repeatedly advancing one step. |
| ADR-016 | Agreed | Reconstruct state with a pure event reducer. Replay performs no external operations. |
| ADR-017 | Agreed | A pure decider selects the next operation, including when to consult the model. |
| ADR-018 | Agreed | Isolate model calls, tools, user interaction and other external effects in executors. |
| ADR-019 | Agreed | Record model decisions as events so replay does not regenerate them. |

## Schema-guided decisions and structured output

| ADR | Status | Decision |
|---|---|---|
| ADR-020 | Agreed | Make decision schema construction and interpretation pluggable. |
| ADR-021 | Agreed | Provide a default decision schema. |
| ADR-022 | Agreed | Compose developer-defined assessments with framework-generated actions. |
| ADR-023 | Agreed | Allow a developer to own the complete schema and its interpretation. |
| ADR-024 | Agreed | Normalize schema-guided and native decisions for the runtime. |
| ADR-025 | Agreed | Publish structured output as its own project and package. |
| ADR-026 | Agreed | Allow consumers to request typed output without installing Agents. |
| ADR-027 | Agreed | Reuse the same schema generation and validation infrastructure in Agents. |
| ADR-028 | Agreed | Expose a single model attempt with a typed outcome. |
| ADR-029 | Agreed | Offer bounded automatic correction for standalone callers. |
| ADR-030 | Agreed | Let the agent orchestrate individual correction attempts through events for accounting and recovery. |
| ADR-031 | Agreed | Use one validation mechanism in both execution paths. |

## Tools and application commands

| ADR | Status | Decision |
|---|---|---|
| ADR-032 | Agreed | Normalize registrations behind a common tool abstraction. |
| ADR-033 | Agreed | Accept strongly typed tool classes. |
| ADR-034 | Agreed | Accept delegates. |
| ADR-035 | Agreed | Support discovery of explicitly attributed methods. |
| ADR-036 | Agreed | Support runtime tools supplied through JSON Schema. |
| ADR-037 | Agreed | Share the tool registry across native calling and SGR. |
| ADR-038 | Agreed | Support declarative, programmable and external policies through a common abstraction. |
| ADR-039 | Agreed | Distinguish read-only, idempotent and non-idempotent tools when recovering or retrying. |
| ADR-040 | Agreed | Support approval before execution. Bind an approval to one invocation and its arguments. |
| ADR-041 | Agreed | Accept CLR tool types discovered at runtime through plain `System.Type` registration. |
| ADR-042 | Proposed | Pair generic registration APIs with runtime overloads throughout the framework. |
| ADR-043 | Proposed | Separate tool descriptions and contracts from their invokers. |
| ADR-044 | Agreed | Register plain commands with an external dispatcher, including commands discovered at runtime. |
| ADR-045 | Proposed | Introduce pluggable providers for tool discovery. |
| ADR-046 | Proposed | Use stable logical tool names and versions to resolve pending operations after upgrades. |
| ADR-047 | Agreed | Supply command meaning, descriptions and usage guidance at runtime. |
| ADR-048 | Agreed | Existing domain commands can remain independent of Cisharpai. |
| ADR-049 | Proposed | Enrich individual properties with descriptions, examples and constraints. |
| ADR-050 | Deferred | Track partial command exposure and trusted or computed parameters separately in AG-03n. |
| ADR-051 | Proposed | Share general schema enrichment across tools, structured output and forms. |

## Context, instructions and definitions

| ADR | Status | Decision |
|---|---|---|
| ADR-052 | Agreed | Use a pluggable conversation context builder. |
| ADR-053 | Agreed | Construct the model context independently of persisted history. |
| ADR-054 | Agreed | Start with full history and sliding windows. |
| ADR-055 | Agreed | Track token budgets, summaries and semantic retrieval separately. |
| ADR-056 | Agreed | Support static and dynamic instructions. |
| ADR-057 | Agreed | Let applications supply instruction providers. |
| ADR-058 | Agreed | Compose instruction contributors in a defined order. |
| ADR-059 | Agreed | Allow resolution per conversation, run or step. |
| ADR-060 | Agreed | Resolve instructions once per run by default. |
| ADR-061 | Agreed | Support code-first and serializable configuration-first agent definitions from the start. Both share the same runtime and resolve registered components. |

## Sequential execution, usage and results

| ADR | Status | Decision |
|---|---|---|
| ADR-062 | Agreed | Allow one active run and one operation at a time per conversation. Execute multiple tool calls sequentially in provider order. Independent conversations can run concurrently in the host. |
| ADR-063 | Agreed | Use dedicated extension points and observers. Exclude generic middleware, interceptors and execution pipelines. |
| ADR-064 | Agreed | Record usage for every model invocation, including corrections. Aggregate by run and conversation. Check iteration, token and time limits. The host owns monetary accounting. |
| ADR-065 | Agreed | Accept text, generic CLR results, runtime CLR types and explicit schemas. Embed the result in the completion action. A run override takes precedence over the definition. |

## Persistence ownership

| ADR | Status | Decision |
|---|---|---|
| ADR-066 | Agreed | Keep the conversation aggregate independent of repositories, database drivers and serializers. |
| ADR-067 | Agreed | Produce ordinary .NET event objects. Applications can use concrete, polymorphic or generic event types. |
| ADR-068 | Agreed | Delegate serialization, type mapping and handling of historical event versions to the consuming application or its chosen persistence technology. |
| ADR-069 | Agreed | Expose replay and pending uncommitted events. Accept changes only after the save succeeds. Replaying a historical event must never mark it as new. |
| ADR-070 | Agreed | Supply tested, reusable NStore and MongoDB reference implementations in integration tests. |
| ADR-071 | Agreed | Keep persistence packages and storage driver dependencies out of the initial production distribution. |
| ADR-072 | Agreed | Retain an optional load/save interface, `IConversationRepository`, and an in-memory implementation. Support application-controlled and framework-managed save boundaries. |

## Diagnostics, testing and authorization

| ADR | Status | Decision |
|---|---|---|
| ADR-073 | Agreed | Use `ILogger`, `ActivitySource` and lightweight observers. Distinguish durable events from transient notifications. Isolate observer failures and disable sensitive diagnostic payloads by default. No mandatory OpenTelemetry SDK. |
| ADR-074 | Agreed | Publish `Cisharpai.Agents.Testing` separately. Reuse existing fakes for deterministic decision tests, scripted execution and historical replay without credentials. |
| ADR-075 | Agreed | Before every agent model invocation, including each retry and correction, let application policy authorize the user and usage. Supply caller context and current consumption. Record a denial with its reason and stop before sending. Keep pricing, credits and reservations in the host. |

## How to apply the freeze

- ADR-062 settles execution order. Transport details for handling a pending question remain separate from the single-run invariant.
- ADR-066 through ADR-072 replace the earlier mandatory event-store sketch. The application can use the aggregate directly. The optional repository sits outside it.
- ADR-075 complements ADR-064. Aggregated usage informs a decision. A policy can prevent the next call. Observers cannot authorize work.
- The [backlog](backlog.md) groups the work by outcome. The [discussion notes](discussion.md) preserve examples, trade-offs and implementation questions without expanding the scope.

## Phase 1 delivery decisions

These decisions apply the frozen architecture to [epic #125](https://github.com/alkampfergit/cisharpai/issues/125). They preserve the original ADR numbers.

- **Dependencies.** Use System.Text.Json for export, parsing and binding. Add focused local checks for a documented subset, reject unsupported assertions before dispatch and avoid third-party schema packages. Verify the extra Microsoft reference on .NET 8 in [#126](https://github.com/alkampfergit/cisharpai/issues/126).
- **Caller experience.** [#124](https://github.com/alkampfergit/cisharpai/issues/124) accepts allowed CLR types for an entire result or one property. Callers need no explicit discriminator. The [binding experiment](experiments/allowed-types.md) illustrates one internal representation.
- **Delivery.** One PR per child goes directly to `develop`, one merge at a time. [Native dependencies](phase-1.md#development-plan) determine which changes are ready. Automation dispatch is a separate action.
- **Phase boundary.** Capture the [working package evidence](discussion.md#phase-1-handoff) before refining or publishing Phase 2.
