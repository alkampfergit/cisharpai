# Draft child issues

[Parent epic](README.md) · [Decision log](decisions.md)

These are local planning IDs. Each row is a candidate child issue with a testable outcome. Lettered IDs preserve earlier breakdowns as work items within a child. The groupings and order below are suggestions for review. No release or GitHub issue numbers have been assigned.

## 1. Establish a replayable conversation

| ID | Deliverable | Acceptance example |
|---|---|---|
| AG-01 | Project and packaging | Build and pack Agents for .NET 8 and 10 without direct provider dependencies. Update solution, project reference rules and packaging scripts. |
| AG-02 | Conversation and run contracts | Reuse one stateless agent across two conversations without state leakage. Reconstruct multiple runs in a single conversation. |
| AG-17 | Event store and in-memory implementation | Append a batch at an expected stream version, reject stale writes and read incrementally in order. |
| AG-04 | Single-step runtime | Given a stream, replay state and select the next operation without I/O. Running continuously and advancing one step at a time produce equivalent outcomes under scripted executors. |
| AG-19 | Recovery and concurrency | Test conflicting writers and a crash between tool execution and outcome persistence. A pending non-idempotent invocation must enter reconciliation before another attempt. |

AG-04 work items cover (a) reducer, (b) pure decider, (c) executors, (d) single step, (e) continuous execution and (f) Given–When–Then test helpers. Reserve a stable invocation ID before external work. An optimistic stream version alone cannot guarantee exactly-once side effects.

## 2. Add independent typed output and decision strategies

| ID | Deliverable | Acceptance example |
|---|---|---|
| AG-06 | StructuredOutput package and schemas | Generate a schema for nested records, enums, nullable members and supported action alternatives. Reject invalid payloads locally. Exercise both target frameworks. |
| AG-07 | Typed attempts and correction | A single attempt makes exactly one model request. The convenience API can correct malformed output within a limit. The agent records each attempt. Distinguish invalid data, refusal and provider failure. |
| AG-03 | Tool registry and execution | Register an existing command through a runtime CLR type and supply its description at runtime. Validate arguments and dispatch the typed command without adding dependencies to its assembly. |
| AG-05 | Native tool calling | Use the existing tool feature, preserve provider call IDs across multiple calls and supply each result back to the model. |
| AG-08 | Schema-Guided Reasoning | Run default, composable and custom schemas against scripted model responses. Normalize each output. Reject unknown actions before invoking a handler. Demonstrate operation without native tool calling. |
| AG-10 | Execution limits, authorization and recovery policies | Enforce iteration limits and cancellation. Verify a denied action cannot execute. Require fresh approval when arguments change. Test bounded retries according to operation semantics. |

### Previously discussed work items

- **AG-06** covers (a) packaging, (b) abstractions, (c) CLR generation, (d) polymorphism, (e) provider adaptation, (f) validation, (g) runtime enrichment and (h) property metadata.
- **AG-07** covers (a) typed APIs, (b) enforcement policies, (c) correction and (d) schema caching and customization. Never silently weaken an explicit strict requirement.
- **AG-03** covers (a) registry, (b) typed classes, (c) delegates, (d) dynamic JSON schemas, (e) attributed methods, (f) validation, (g) execution policies, (h) runtime CLR tool types, (i) plain commands, (j) discovery providers, (k) tool identity, (l) runtime descriptions, (m) metadata providers and (o) semantic configuration versioning. The separate AG-03n issue appears below.
- **AG-08** covers (a) schema contracts, (b) normalized decisions, (c) default schema, (d) composable assessments, (e) custom schemas, (f) available actions, (g) validation and interpretation, and optionally (h) action-specific assessments.

## 3. Configure agents and involve users

| ID | Deliverable | Acceptance example |
|---|---|---|
| AG-22 | Agent definitions and factory | Run the same scripted scenario from a fluent builder and a serializable definition. Reject unresolved tool or strategy names before execution. |
| AG-12 | Builder and dependency injection | Create independent named agents through a factory and construct one without dependency injection. Check scoped service lifetimes. |
| AG-21 | Instruction providers | Compose static and dynamic contributions in order. Verify default per-run resolution and selectable per-conversation and per-step frequencies. |
| AG-18 | Conversation context | Compare full history with a sliding window. Preserve valid tool and result pairs and pending interactions. Leave the stream unchanged. |
| AG-15 | Question sets and answers | Ask for multiple values together. Match answers by request and question IDs. Reject unknown IDs. Document optional, missing and declined answers. |
| AG-14 | Conversational and autonomous execution | Demonstrate a conversation that can ask for input and an unattended run that cannot wait for input. Test the proposed deferred flow across process boundaries. |
| AG-16 | Available actions | Use the same capability rules to build native and schema-guided action lists. Recheck permissions before executing a proposed action. |

AG-21 work items cover (a) provider contracts, (b) static and delegate sources, (c) composition, (d) frequency and (e) optional historical references. AG-18 starts with (a) contracts, (b) full history and (c) sliding windows.

## 4. Verify and document

| ID | Deliverable | Acceptance example |
|---|---|---|
| AG-11 | Runtime observability | Correlate runs, operations, timings and usage. Keep transient notifications separate from durable events. Verify sensitive payloads are excluded from diagnostics by default. |
| AG-13 | Testing, examples and documentation | Reproduce the parent scenario with the existing fake client and no live credentials. Document native calling, SGR, command registration, configuration, interaction and recovery. |

For implementation issues, add focused tests with each behavior. Follow the [repository checklist](../../AGENTS.md) for builds, wiki, release notes, project overview, testing support and package changes when features land.

## 5. Separate or later issues

| ID | Deliverable | Acceptance example |
|---|---|---|
| AG-03n | Partial command exposure and parameter binding | Expose only selected fields. Bind constants, defaults, trusted context and computed values. Reject model overrides, validate the complete command and preserve resolved values where recovery requires it. |
| AG-09 | Composable SGR workflows | Demonstrate a typed sequence, route and bounded cycle sharing execution policies. |
| AG-18d | Token-budget context | Fit complete interaction groups within a defined budget or report that required context cannot fit. |
| AG-18e | Summarized history | Record a generated summary with its covered stream range and reuse it during replay without model calls. |
| AG-18f | Semantic retrieval | Retrieve relevant prior entries while enforcing conversation access boundaries. |
| AG-18g | Context composition | Test a defined ordering of retrieval, summary and windowing steps. |
| AG-20 | Optional NStore adapter | Check the actual NStore contracts, then run the same event-store contract tests against in-memory and durable implementations. |

## Suggested first demonstration

Start with AG-01, AG-02, AG-17 and the reducer, decider and scripted executors from AG-04. Add one registered lookup command and one question set. Use the same stream to test interruption, continuation and replay. Once this works, compare the two model strategies using the same scripted domain example.
