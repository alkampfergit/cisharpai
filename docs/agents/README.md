# Epic draft · Provider-independent agents with Schema-Guided Reasoning

**v0.16 · Local proposal for review · Based on develop at `6e225a1`**

Build an agent once, configure it through C# or data, and run it either unattended or with a user. The host chooses the model, available tools and persistence. Developers can use typed structured output independently of agents.

- [Decision log](decisions.md) records the agreements and open questions. Start here when resuming the design discussion.
- [Draft child issues](backlog.md) groups the work by outcome and preserves the original AG identifiers.

The design is still under discussion. API names, examples, priorities and issue boundaries are illustrative. Wait for agreement on the publication scope before creating GitHub issues.

## Package boundaries

| Project | Responsibility | Dependencies within Cisharpai |
|---|---|---|
| Existing `Cisharpai` | Provider-neutral chat and optional features | Core |
| New `Cisharpai.StructuredOutput` | Generate, adapt and validate schemas. Return typed results with optional correction. | Core |
| New `Cisharpai.Agents` | Definitions, decisions, conversation events, execution, tools and user interaction | Core and StructuredOutput |
| Candidate `Cisharpai.Agents.NStore` | Persist conversation events through NStore | Agents |

Providers are supplied by the host through [IChatCompletionClient](../../src/Cisharpai/IChatCompletionClient.cs). The existing [JSON output](../../src/Cisharpai/Features/Chat/IJsonOutputFeature.cs) and [tool calling](../../src/Cisharpai/Features/Chat/IToolCallingFeature.cs) interfaces are separate. A schema-guided agent can select a registered action using structured output alone. Native tool calling offers a second route to the same runtime.

## One runtime for both definition styles

A fluent builder and a serializable definition resolve to the same stateless agent. For example, an application could register an existing order lookup command by its CLR `Type`, supply its description at runtime, then reference it by name in configuration.

```json
{
  "name": "order-assistant",
  "instructions": "Help customers find their existing orders.",
  "strategy": "schema-guided",
  "tools": ["lookup_order"],
  "maxIterations": 8
}
```

The proposed factory resolves identifiers against components registered by the host. A description tells the model when a tool is useful. Application policy determines whether the tool may execute. Configuration should fail early on unresolved references.

## How a run advances

```mermaid
flowchart LR
    Events[(Conversation stream)] --> Reducer --> State
    State --> Decider --> Operation
    Operation --> Executor --> Outcome[Outcome events]
    Outcome --> Events
```

One conversation owns one ordered event stream. A run groups related events under a run ID. Replaying a stream applies the pure reducer. The pure decider selects the next operation from state and configuration. Only executors perform external work.

`ExecuteNextAsync` advances one logical step. `RunAsync` repeats that primitive until the run finishes, fails, is cancelled or needs input. The LLM context is a projection of history. Limiting the context leaves the persisted history intact.

For Schema-Guided Reasoning (SGR), a developer can choose a default schema, combine a typed domain assessment with available actions, or supply a custom schema and interpreter. Every strategy produces a common decision. The runtime validates it before execution. The model can propose a tool call, ask for information when allowed, or return a result.

## Proposed acceptance scenario

1. Load the order assistant from configuration. Execute the same scenario with its C# equivalent.
2. A user asks about an order. The model requests the order number and region together. Save one pending interaction and yield control.
3. Resume from the stored stream in a fresh process. Match the response to the pending question set. Rehydration makes zero model or tool calls.
4. The model proposes `lookup_order`. Check the arguments and policy, record the invocation, then execute it. Record the outcome and return an answer.
5. Replay the completed conversation and verify the same state. A subsequent request starts a new run in the same stream.
6. Repeat in autonomous mode without an order number. The agent must never wait for a user. The host can test a bounded incomplete result.

A crash after an external side effect but before its outcome is saved leaves the outcome uncertain. Recovery must account for tool semantics. A missing completion event alone cannot establish that the tool never executed.

## Scope for the next discussion

A small first demonstration could use an in-memory stream, a fake chat client and one runtime-registered read-only command. This tests the execution model before committing to a storage adapter or additional workflow features. The [open decisions](decisions.md#open-decisions) include which work to publish first.
