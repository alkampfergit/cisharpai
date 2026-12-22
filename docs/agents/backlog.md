# Implementation backlog

[Architecture overview](README.md) · [Decision log](decisions.md) · [Discussion notes](discussion.md)

Each phase becomes its own GitHub epic. Refine and publish one phase at a time. Review its working implementation before refining the next phase. The AG identifiers are stable planning references. Later phases list candidate work, dependencies and acceptance examples that can change as earlier phases land.

For every issue, add focused tests with the behavior and follow the [repository checklist](../../AGENTS.md). Use .NET 8 and 10 for libraries and unit tests, and the repository's .NET 10 integration test setup for storage examples. When each package lands, include solution registration, project reference rules, packaging scripts and user documentation. A later testing milestone does not defer unit tests.

## M1 — Structured output

[#125](https://github.com/alkampfergit/cisharpai/issues/125) is the Phase 1 tracking issue. [All ten children and their prerequisites](phase-1.md#development-plan) are also recorded on GitHub as native relationships. AG-06 and AG-07 summarize that work. Each child has its own PR to `develop`. Verify each merge and closure before starting dependent work.

| Group | GitHub children |
|---|---|
| AG-06 | [#126](https://github.com/alkampfergit/cisharpai/issues/126) packaging · [#127](https://github.com/alkampfergit/cisharpai/issues/127) contracts · [#128](https://github.com/alkampfergit/cisharpai/issues/128) generation · [#124](https://github.com/alkampfergit/cisharpai/issues/124) type selection · [#129](https://github.com/alkampfergit/cisharpai/issues/129) adaptation · [#130](https://github.com/alkampfergit/cisharpai/issues/130) local validation |
| AG-07 | [#131](https://github.com/alkampfergit/cisharpai/issues/131) one attempt · [#132](https://github.com/alkampfergit/cisharpai/issues/132) enforcement · [#133](https://github.com/alkampfergit/cisharpai/issues/133) correction · [#134](https://github.com/alkampfergit/cisharpai/issues/134) caching |

[Phase completion evidence](discussion.md#phase-1-handoff) informs the next epic. The remaining phases are planning notes.

**Outcome** — A caller can request a typed result without referencing Agents. Decisions [ADR-025 through ADR-031](decisions.md#schema-guided-decisions-and-structured-output) govern both the standalone path and the primitive that Agents will use.

| ID | Scope | Depends on | Acceptance |
|---|---|---|---|
| AG-06 | Create `Cisharpai.StructuredOutput` and implement schema generation and validation | — | Pack independently. Generate and locally validate nested records, enums, collections, nullable members and supported polymorphic alternatives. Report unsupported provider constructs. Reject invalid payloads. |
| AG-07 | Implement typed single attempts and bounded correction | AG-06 | A valid single-attempt request produces one client invocation. The convenience API can correct an invalid response within a configured limit. Distinguish invalid output, refusal and provider failure. Preserve explicit strict enforcement. |

AG-06a–f cover packaging, contracts, CLR generation, [choosing an allowed type for the result or a property](phase-1.md#choose-one-of-several-output-classes), provider adaptation and validation. AG-07a–d cover typed calls, enforcement, correction and schema reuse. Use System.Text.Json for schema export and binding, with [focused local validation](phase-1.md#dependency-policy-and-validation-scope) and no third-party schema dependencies. Provider feature discovery alone cannot establish that a particular model enforces a schema.

## M2 — Agent foundations

**Outcome** — A host can replay a conversation and advance it one operation at a time. See [conversation decisions](decisions.md#conversation-and-execution) and [persistence ownership](decisions.md#persistence-ownership).

| ID | Child issue | Depends on | Acceptance |
|---|---|---|---|
| AG-01 | Create and package `Cisharpai.Agents` | AG-06 | Build and pack with core and StructuredOutput. Verify no concrete provider or database driver is required. |
| AG-02 | Define the stateless agent, conversation aggregate and run contracts | AG-01 | Reuse an agent across two independent conversations. Replay successive runs in one stream. Applying history produces no pending events or external effects. |
| AG-17 | Expose pending events, optional repository and in-memory persistence | AG-02 | Use ordinary .NET events. Run with and without a repository. Save a batch at the expected version. Accept changes after success only. A failed save retains pending events. |
| AG-04 | Implement the reducer, decider and sequential runtime | AG-17 | Compare scripted steps with continuous execution. Reject a second active run. A suspended run resumes under its original ID. Replay performs no I/O. |
| AG-19 | Protect persistence boundaries and recover uncertain operations | AG-04 | Reject stale saves. Simulate a crash before and after a side effect. A durable request precedes dispatch. Reconcile an uncertain non-idempotent outcome before any repeat. |

AG-04a–e separate reducer, decider, executors, single-step and continuous execution. AG-04f test helpers feed AG-26. Test the first runtime with scripted executors. A version check alone cannot guarantee exactly-once external effects.

## M3 — Tools and reasoning

**Outcome** — The same existing application command can serve native and schema-guided decisions. See [tool decisions](decisions.md#tools-and-application-commands).

| ID | Child issue | Depends on | Acceptance |
|---|---|---|---|
| AG-03 | Register, describe, validate and dispatch tools | AG-04 | Cover typed classes, delegates, attributed methods, runtime `System.Type` and JSON Schema. Give an existing command a runtime description and dispatch it through its own handler. Reject duplicate names and invalid arguments before dispatch. |
| AG-16 | Enforce available actions and tool permissions | AG-03 | Check the selected action against the current run's allowed set before invocation. An unavailable or unknown action cannot execute even with a syntactically valid response. |
| AG-05 | Support native tool calling | AG-16 | Preserve provider call IDs. For two requests in one response, the second starts after the first finishes. Return matching observations. Report missing capabilities. |
| AG-08 | Implement pluggable Schema-Guided Reasoning | AG-07, AG-16 | Exercise default, composable and custom schemas. Interpret and validate a normalized decision without native tool calling. Record each invalid attempt and each bounded correction separately. |

AG-03a–i and AG-03l cover registration forms, validation, execution metadata, runtime types, plain commands and runtime descriptions. AG-08a–g cover schema contracts, normalized decisions, the three schema styles, action composition and interpretation. Run the same scripted tool example through both strategies. Use AG-10 for approval and recovery policy coverage.

## M4 — Agent experience

**Outcome** — The same agent can run in a conversation or unattended and can return typed results. See [definitions and context](decisions.md#context-instructions-and-definitions) and [ADR-065](decisions.md#sequential-execution-usage-and-results).

| ID | Child issue | Depends on | Acceptance |
|---|---|---|---|
| AG-15 | Represent question sets and correlated answers | AG-04 | Request several values together. Match the request and question IDs, reject unknown answers and retain pending questions through replay. |
| AG-14 | Run interactively or autonomously | AG-15, AG-16 | Resume a saved request in another process without repeating the earlier lookup. An unattended run cannot block awaiting an answer. |
| AG-18 | Build full and sliding-window model contexts | AG-04 | Trim context while preserving complete call/result pairs and pending interactions. Verify the event history is unchanged. |
| AG-21 | Compose static and dynamic instruction providers | AG-18 | Check provider order and resolution counts per conversation, run and step. Resolve once per run by default. |
| AG-23 | Return text and typed completion results | AG-05, AG-08 | Exercise text, generic CLR type, runtime type and explicit schema. A run override wins. Validate the completion payload and replay the result without a formatting request. |
| AG-22 | Resolve serializable definitions and fluent configuration | AG-14, AG-21, AG-23 | Resolve host-registered components. Reject unknown names before the first request. Verify the same decisions and results from equivalent definitions. |
| AG-12 | Provide builder, named agents and dependency injection | AG-22 | Build directly and through dependency injection. Verify scoped services and isolate two named agents. |

AG-18a–c cover the context abstraction and the two initial strategies. AG-21a–d cover contracts, input sources, composition and resolution frequency. Choose transport and partial-answer semantics in AG-15 without introducing parallel runs.

## M5 — Production readiness

**Outcome** — Verify authorization, usage, recovery, diagnostics and the complete developer experience. See [ADR-062 through ADR-075](decisions.md#sequential-execution-usage-and-results).

| ID | Child issue | Depends on | Acceptance |
|---|---|---|---|
| AG-10 | Enforce tool policies, approval and retry rules | AG-14, AG-19 | Exercise declarative, programmable and external policies. A denial blocks dispatch. Changed arguments invalidate approval. Verify read-only, idempotent and non-idempotent recovery independently. |
| AG-24 | Account for model usage and enforce execution limits | AG-05, AG-08 | Aggregate reported usage per run and conversation, including failed validation attempts. Test iteration, token and time limits and cancellation. Replay preserves totals without charging twice. |
| AG-25 | Authorize users and usage before each agent model call | AG-24 | Supply current user context and usage to host policy. Test denial on the first attempt, a retry and a correction. Persist the reason, stop the run and verify zero provider calls for each denied attempt. |
| AG-11 | Integrate logging, tracing and observers | AG-24 | Correlate runs, operations and attempts through `ILogger` and `ActivitySource`. A failing observer cannot change a successful result. Keep sensitive data out of default diagnostics and transient notifications out of history. |
| AG-26 | Publish `Cisharpai.Agents.Testing` | AG-12, AG-25 | Reuse existing fakes. Demonstrate pure decision tests, scripted model/tool/user interactions and replay to a chosen version. Run without credentials. Verify `Cisharpai.Testing` remains independent of Agents. |
| AG-20a | Provide an NStore repository example | AG-19 | Implement the repository in integration tests using NStore conventions. Verify save, reload, stale writes and resume. Keep production packages independent of NStore. |
| AG-20b | Provide a MongoDB repository example | AG-19 | Verify event ordering, type discrimination, atomic batch saves, optimistic concurrency and resume against MongoDB. Keep its driver in integration tests. |
| AG-20d | Exercise typed event persistence across both examples | AG-20a, AG-20b | Round-trip ordinary, polymorphic and closed generic events. Compare reconstructed state and pending operations. Document any explicit type mappings. |
| AG-20c | Document copying and adapting the example repositories | AG-20d | Identify dependencies, setup, serialization conventions and failure handling. Keep reusable classes separate from test fixtures. |
| AG-13 | Deliver developer guides and run the epic scenario | AG-10, AG-11, AG-20c, AG-26 | Demonstrate both strategies, runtime commands, configuration, interaction, authorization and recovery. Verify the [end-to-end scenario](README.md#end-to-end-acceptance-scenario) and update the wiki, release notes and project overview. |

## Separate follow-up work

These entries preserve earlier ideas outside initial acceptance. The old AG-20 adapter project has been replaced by the four integration-test and documentation items above.

| Reference | Follow-up |
|---|---|
| AG-03n | Partial command exposure. Bind trusted context, constants, defaults and computed values. Reject model overrides and preserve resolved values where recovery requires it. |
| AG-09 | Compose typed SGR sequences, routes and bounded cycles. |
| AG-18d–g | Token-aware context trimming, persisted summaries, semantic retrieval and context composition. The execution token limit remains in AG-24. |
| Later design | Conversation forks, action-specific assessments, MCP, agentic retrieval, multi-agent orchestration and any dedicated persistence packages. |

Earlier options for discovery providers, versioned tool metadata, property-level enrichment and instruction snapshots remain design notes in [the discussion](discussion.md#questions-for-implementation). They impose no additional milestone requirements.
