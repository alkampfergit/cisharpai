# Design discussion and implementation examples

[Architecture overview](README.md) · [Phase 1 epic #125](https://github.com/alkampfergit/cisharpai/issues/125) · [Decision log](decisions.md) · [Delivery backlog](backlog.md)

These notes preserve the reasoning behind the freeze and examples worth revisiting during development. The [decision log](decisions.md) defines the commitments. Code below illustrates the intended behavior. Developers can choose signatures, serializers and test fixtures when implementing each feature.

## Why one stream and one operation at a time

An early design treated persistence as a way to save a mutable chat history. That loses the distinction between an observed result, a pending tool invocation and a question awaiting an answer. Persisting those facts as events lets the same history drive a model context, user transcript, execution timeline and usage totals.

Choose one stream per conversation. A run groups related events. A fresh user request after completion starts a new run. Answering a pending question continues the current run. An example sequence follows.

```text
Conversation C
  Run A   UserMessageReceived             "Where is my order?"
          UserInteractionRequested        Q1 [orderNumber, region]
          RunSuspended
          ... the host can exit here ...
          UserInteractionCompleted        Q1 {orderNumber: 42, region: "EU"}
          RunResumed
          ToolExecutionRequested          T1 lookup_order
          ToolExecutionCompleted          T1
          RunCompleted                    OrderSummary
  Run B   UserMessageReceived             "When was it shipped?"
```

This excerpt omits model decisions and usage events for readability. A replay ending at suspension must reconstruct Q1. Replaying past T1 must never dispatch the command again.

Parallel runs and parallel tools would complicate ordering, context and recovery for little benefit. If a provider requests A and B together, execute A to completion before B. Preserve their original call IDs. Hosts can operate independent conversations concurrently. Queuing, interruption and scheduling remain host concerns. A future fork could start a separate conversation from a selected version.

## Persistence and recovery

The persistence design moved from a mandatory framework event store to a persistence-ignorant aggregate. An application using NStore may already have serialization, mapping and upcasting conventions. A MongoDB application may use BSON and a different discriminator scheme. Both can consume ordinary .NET event objects without adopting a second serialization system.

The optional interface should stay small. A host that already owns persistence can replay events and consume the aggregate's pending changes directly.

```csharp
public interface IConversationRepository
{
    Task<Conversation?> LoadAsync(
        Guid conversationId, CancellationToken cancellationToken = default);

    Task SaveAsync(
        Conversation conversation, CancellationToken cancellationToken = default);
}
```

For example, a `ToolExecutionCompleted<Order>` can carry a typed result. The application must be able to identify and deserialize that closed type when replaying older streams. Include this case in both reference implementations. A type discriminator or explicit mapping may be needed. JSON remains useful at a model boundary and for runtime-defined schemas. The aggregate imposes no universal JSON event envelope.

| Point of failure | What a durable host must know |
|---|---|
| Before the operation request is saved | Do not dispatch. Keep pending events available after a failed save. |
| After a request is saved, before an outcome is known | Use the stable invocation ID and the tool's semantics. Establish whether another worker already owns execution. |
| After the external operation succeeds, before its outcome is saved | The effect may already exist. Reconcile a non-idempotent invocation. Use the same key if an idempotent retry is safe. |
| After the outcome is saved | Replay the outcome without invoking the tool again. |

Save the pending batch atomically at the expected stream version. Advance the committed version and clear pending events only after a successful save. A stale writer must reload and reconsider its operation. Optimistic concurrency protects the stream, but cannot undo a payment already issued. A durable host needs a way to prevent duplicate dispatch when workers contend for the same operation.

## Why decision schemas are pluggable

A fixed schema is convenient for a first agent. A developer-owned schema can express domain-specific dependencies between fields and actions. A composed schema lets an application define an assessment while the runtime supplies tools discovered later. A single strategy interface accommodates all three and keeps the reducer independent of provider-specific responses.

For example, a researcher can identify missing evidence and select a search action.

```json
{
  "assessment": {
    "evidenceIds": ["policy-42"],
    "missingInformation": ["Refund deadline"]
  },
  "nextAction": {
    "type": "search_documents",
    "query": "refund deadline"
  }
}
```

An action must be registered, valid and permitted for this run. An assessment can express a judgment about missing evidence. Facts such as the number of completed tool calls should come from history. Avoid making a model reconstruct authoritative state.

A typed completion embeds a result contract directly in the final action. An explicit schema also works for applications without a matching CLR class. For native tool calling, a generated completion tool is one implementation option. Whichever representation is selected, validate the result before recording completion.

## Runtime commands and semantic descriptions

Three cases motivated a shared tool registry.

| Application | What it can register |
|---|---|
| Code with a known tool class | A generic class, delegate or attributed method |
| A plugin host or CQRS command bus | A CLR `Type` discovered at runtime, its dispatcher and application-supplied descriptions |
| A system without CLR classes for its tools | A JSON Schema and a handler |

For example, a host can enumerate commands it has explicitly chosen to expose.

```csharp
foreach (var command in registry.AgentEnabledCommands)
{
    builder.WithCommand(command.CommandType)
        .WithName(command.Name)
        .WithDescription(descriptions.Get(command.Name))
        .WithHandler(commandBus.DispatchAsync);
}
```

The same domain command could have different guidance for a sales agent and a support agent. Its CLR contract describes the data, the description explains intended use, and tool policy controls execution. An approval applies only to the exact invocation and arguments.

Partial binding is a separate follow-up (AG-03n). For example, an order command may require a tenant ID, operator ID and timestamp. A future binding feature could exclude those fields from the model schema, obtain trusted values from the host, reject attempts to override them and validate the resulting command. Until then, applications must protect trusted fields in their handlers or expose a suitable wrapper.

## Conversation history, questions and instructions

The event stream can be much larger than the prompt. A sliding window should keep a tool call and its result together. Pending questions must remain answerable even if earlier messages fall outside the window. Retain the full stream so that another projection can still reconstruct the user transcript or usage totals.

For an order lookup, ask for the order number and region in one request. A console host might display questions one at a time. A web host might show a form, persist the pending request and accept answers hours later. In either case, check the request ID and question IDs. An answer to a clarification is never implicit approval to execute a sensitive tool.

Instruction contributors can supply an agent role, company policies and user preferences. Resolve them in order once per run by default. Per-conversation resolution favors continuity, while per-step resolution handles rapidly changing context. Keep untrusted observations distinct from host instructions. The user authorization check still runs before each model call regardless of how often instructions are resolved.

## A usage denial during correction

Consider a host allowing a user a limited number of model calls. The user has one call left. A model returns invalid output on that call.

1. The executor supplies the user's context, run, model and current usage to the host policy. The policy authorizes the attempt.
2. The model returns an invalid payload. Record reported usage and validation failure. The invalid payload does not authorize a tool.
3. The decider selects a correction within the configured attempt limit. Reapply the host policy before sending. The host now denies the request.
4. Record the denial and its reason. Stop the run. The fake provider should show exactly one call. Replay should show the same usage totals without consulting policy again.

This is why the agent uses individual attempts even though standalone StructuredOutput users can request automatic correction. Agent-controlled retries and corrections must pass through the same authorization boundary. Verify where provider-level retries occur when implementing this guarantee.

The [unified response](../../src/Cisharpai/Models/ChatCompletionResponse.cs) exposes reported prompt and completion tokens plus optional cache counters. Preserve their meaning and avoid double counting. The next-call check cannot predict an exact final token count. A host needing a hard spending cap across independent conversations can reserve credit atomically and reconcile it from recorded usage. Observers are unsuitable for blocking a call or guaranteeing financial settlement.

## What to test at each level

- **Pure decisions.** Given a saved history ending at a pending interaction, verify that the next operation waits for a correlated answer. No service mocks are required for the reducer.
- **Scripted execution.** Reuse [FakeChatCompletionClient](../../src/Cisharpai.Testing/FakeChatCompletionClient.cs) alongside scripted tools and answers. Run the same case through the builder and a serializable definition. Check the order and number of external calls.
- **Historical replay.** Reconstruct a production-like stream to a selected version and inspect the next decision. Never call an external service during replay. Keep fixtures free of sensitive data.
- **Persistence examples.** Keep copyable NStore and MongoDB implementations in integration tests. Separate database setup from the reusable classes. Their dependencies stay out of all three packages.

The dedicated Agents.Testing package makes the first three techniques usable by consumers without adding Agents to existing users of Cisharpai.Testing. Lightweight observers and standard .NET diagnostics give the host progress information without introducing a general middleware pipeline.

## Questions for implementation

Resolve these details within their owning issues and record the results alongside the implementation.

| Area | Question to verify |
|---|---|
| AG-06 and AG-07 | Which schema shapes can the [System.Text.Json implementation](phase-1.md#dependency-policy-and-validation-scope) export and validate consistently on both targets? Which schema features are accepted per provider? How are explicit strict requests and refusals handled? |
| AG-03 and AG-16 | Can the implementation separate descriptors and invokers cleanly? Which overloads need runtime equivalents? Earlier ideas included discovery providers (AG-03j), contract versions (AG-03k), metadata providers (AG-03m) and semantic versions (AG-03o). |
| AG-06g–h and AG-08h | Would shared property descriptions or action-specific assessments justify extra schema machinery? These remain options. |
| AG-14 and AG-15 | How does the host deliver immediate and deferred responses? Specify partial, declined, duplicate and mismatched answers. Typed forms remain optional. |
| AG-19, AG-21 and AG-22 | What happens when a definition, command handler or instruction source changes between suspension and resumption? Consider version references or snapshots (AG-21e) and retention limits. |
| AG-24 and AG-25 | Ensure every agent-controlled provider attempt is accounted for and authorized. Document behavior when usage is unavailable or a policy service fails. |

## Phase 1 handoff

The [Phase 1 plan](phase-1.md) is the intended behavior. The [issue map](phase-1.md#development-plan) identifies the child that owns each change. Keep the results below in the repository so the next phase can rely on tested behavior even after the issues are closed.

### What changed during refinement

- We chose the .NET serializer and limited custom validation to keep deployment dependencies small. Exporting a schema and deserializing JSON do not prove that the payload satisfies every constraint. The [validation scope](phase-1.md#where-custom-code-is-needed) explains what must be checked locally.
- We originally considered caller-defined discriminated unions. Runtime command registries may contain unrelated types with identical fields. The [experiment for #124](experiments/allowed-types.md) verified that an internal choice map can bind them at the root or on a selected property. The 25 checks per framework establish feasibility only. They leave provider schema composition and the actual library API to the implementation.
- A phase-wide integration branch would delay publication of intermediate packages. We chose one PR per child into `develop` for smaller reviews, existing CI coverage and automatic issue closure after merge. Each PR must account for the potential NuGet publish on a push to `develop`. Independent preparation is possible after the shared contracts land.
- GitHub tracks native sub-issues and prerequisites. A closed prerequisite can unblock children even when its implementation has not merged. Verify the merged PR first. The `automated` label starts a separate agent and must be applied deliberately.

### Evidence to capture before closing the epic

Update these entries as each child lands. Record the merged PR or commit, verified result and any remaining limitation. Where the working API differs from a proposed example, update the example and explain the change here.

| Evidence | Source | Result at planning time |
|---|---|---|
| Package version, .NET 8 and 10 consumers, actual dependency graph | #126 and final package check | Pending |
| Public signatures, settings, shared fixtures and schema reuse | #127, #128, #134 | Pending |
| Allowed types at root, on `object` and on a base-typed property | #124 | [Standalone probe](experiments/allowed-types.md) passed. Library tests pending. |
| Provider and model capability matrix, unsupported keywords, refusal behavior | #129, #130, #132 | Pending |
| Client calls for success, preflight rejection, correction, cancellation and exhaustion | #131, #133 | Pending |
| Final examples, full build and merged child PRs | [Epic #125](https://github.com/alkampfergit/cisharpai/issues/125) | Pending |

### Inputs to Phase 2

Use the verified one-attempt API to decide where the agent requests authorization, records reported usage and emits a validation failure. Check which provider behaviors remain hidden inside a client invocation. Use the actual validated result and error contracts to design replay fixtures. Carry unresolved limitations into the next refinement without silently expanding Phase 1.
