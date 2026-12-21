# Agent design decisions

[Overview](README.md) · [Draft child issues](backlog.md)

The original ADR numbers are retained so the conversation remains searchable. **Agreed** records a direction. **Proposed** marks details still open to review. **Deferred** keeps a separate work item without committing to a release. Exact public signatures and third-party packages are still open.

## Conversation and execution

| ADR | Status | Decision |
|---|---|---|
| ADR-001 | Agreed | Keep agent instances stateless. Isolate mutable state by conversation and run. |
| ADR-002 | Agreed | Provide an interface to persist and load conversations. Event streams replace the initial snapshot-only sketch. |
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

## Open decisions

1. **First implementation scope.** Which draft issues belong in the first release? Should the NStore adapter follow a working in-memory implementation?
2. **Recovery and concurrency.** Can a conversation have more than one active run? How should a new message be handled while a question or approval is pending? Define append conflicts, operation ownership and reconciliation after an uncertain outcome.
3. **Definition changes.** Which version of the definition, instructions, command schema and tool implementation should a resumed run use? What evidence can be retained safely?
4. **Provider compatibility.** Choose schema generation and validation libraries for both target frameworks. Define strict enforcement, explicit fallback options, refusal handling and supported polymorphism.
5. **Application contracts.** Decide on typed final results, partial answers, interaction transport, middleware, token and cost accounting, telemetry and diagnostic retention.
6. **Later extensions.** Revisit branching, composition of SGR workflows, action-specific assessments, MCP, agentic retrieval and multi-agent orchestration after the core is testable.
