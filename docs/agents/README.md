# Provider-independent agents with Schema-Guided Reasoning

**Architecture frozen · Phase 1 backlog published · ADR-001 through ADR-075**

[🎯 EPIC #125](https://github.com/alkampfergit/cisharpai/issues/125) tracks the ten StructuredOutput children. Start with the [dependency table and PR workflow](phase-1.md#development-plan). Each child lands through its own PR to `develop`. The [handoff record](discussion.md#phase-1-handoff) captures what the implementation teaches us before Phase 2.

An application should be able to expose its existing commands to an agent, control which operations the agent may execute, and resume a conversation on a different machine. The same agent can work unattended or ask a user for missing information. Developers who only need a typed model response can install structured output independently.

This proposal defines the scope of the initial implementation. The examples describe planned behavior. Package names identify new projects, and the final public signatures will be established during implementation.

| For readers who need to… | Start here |
|---|---|
| Understand the commitments and their status | [Architecture decisions](decisions.md) |
| Start work on structured output | [Phase 1 epic, child issues and parallel development plan](phase-1.md) |
| See how an application will call the new API | [Extract a purchase order from a message](phase-1.md#extract-a-purchase-order-from-a-message) |
| See delivery order and follow-up work | [Five-phase roadmap](backlog.md) |
| Understand why the design changed or how to handle a failure | [Design discussion and worked examples](discussion.md) |

## Three new packages

| Package | Cisharpai dependencies | Purpose |
|---|---|---|
| `Cisharpai.StructuredOutput` | `Cisharpai` | Generate, adapt and validate schemas. Request typed results with optional bounded correction. |
| `Cisharpai.Agents` | `Cisharpai`, `Cisharpai.StructuredOutput` | Define and run agents, record conversations, invoke tools and interact with users. |
| `Cisharpai.Agents.Testing` | `Cisharpai.Agents`, `Cisharpai.Testing` | Test decisions, script complete runs and replay history without live credentials. |

Target .NET 8 and .NET 10. The host supplies an [IChatCompletionClient](../../src/Cisharpai/IChatCompletionClient.cs) and chooses a provider. Consumers of the existing testing package keep their current dependency graph. NStore and MongoDB integrations live in the integration test project as tested examples that applications can copy.

## One runtime for code and configuration

A fluent builder and a serializable definition resolve the same registered components. For example, a host can register a CLR command by `System.Type`, give it the logical name `lookup_order` and a description at runtime, and dispatch it through its own command bus. The domain assembly stays independent of Cisharpai.

```json
{
  "name": "order-assistant",
  "instructions": "Help customers find their existing orders.",
  "strategy": "schema-guided",
  "tools": ["lookup_order"],
  "maxIterations": 8
}
```

The host controls the registry and policies. A tool description helps the model choose an action. It grants no permission to perform it.

## Execution model

```mermaid
flowchart LR
    History[Conversation events] --> Reducer[Pure reducer]
    Reducer --> State[Conversation state]
    State --> Decider[Pure decider]
    Decider --> Operation[Next operation]
    Operation --> Executor[Executor]
    Executor --> Events[New domain events]
    Events --> Reducer
```

1. **Rehydrate.** One conversation has one ordered stream and can contain successive runs. Replaying events rebuilds state without calling the model, tools, policy services or the user.
2. **Choose one operation.** The decider uses the current state and configuration. One run can be active per conversation. A suspended run retains its identity. Execute tool calls sequentially in the order returned.
3. **Check limits and permissions.** Before every agent model request, including retries and corrections, check the execution limits and the host's user and usage policy. Record a denial and stop before sending the request. Tool authorization and human approval are separate checks.
4. **Execute and record.** Executors perform external work and return events. In durable execution, save the pending operation and its stable invocation ID before a side effect. Save its outcome before proceeding. Reconcile uncertain outcomes before repeating non-idempotent work.
5. **Continue or yield.** `ExecuteNextAsync` advances one logical step. `RunAsync` repeats this primitive until completion, suspension, a limit, denial, cancellation or failure. An observer can report progress but cannot change a decision.

The conversation aggregate exposes replay and uncommitted .NET event objects. Applications can own persistence or use the optional `IConversationRepository` with its in-memory implementation. The repository handles serialization, optimistic concurrency and atomic saves. See [persistence and recovery](discussion.md#persistence-and-recovery).

## Model decisions and completion

| Path | Behavior |
|---|---|
| Native tool calling | Use [IToolCallingFeature](../../src/Cisharpai/Features/Chat/IToolCallingFeature.cs), preserve call IDs and return matching observations. |
| Schema-Guided Reasoning (SGR) | Use [IJsonOutputFeature](../../src/Cisharpai/Features/Chat/IJsonOutputFeature.cs) for a default schema, a domain assessment composed with available actions, or a fully custom schema and interpreter. SGR can work without native tool calling. |

Both strategies produce normalized decisions for validation and execution. They share the tool registry. An agent can complete with plain text, a generic CLR result, a type supplied at runtime or a JSON Schema. A run-specific result contract takes precedence over the definition. Embedding the contract in the completion action lets the final decision carry the answer.

## End-to-end acceptance scenario

1. Register an order lookup command from a runtime type. Run the same scripted scenario with the configuration above and an equivalent C# builder.
2. A user asks about an order. The agent requests the order number and region in one interaction. Save the pending request and release the process.
3. Load the stream elsewhere. Match the user's answers to the pending request and question IDs. Continue the same run without repeating completed operations.
4. Authorize the next model request. Validate the proposed lookup, apply tool policy and dispatch it once. Return a typed order summary. Replay the history and verify the same result and usage totals without external calls.
5. Repeat with an invalid model response followed by a policy denial on the correction attempt. Verify that only the first call reached the provider and that the denial ended the run.
6. Repeat in autonomous mode with insufficient information. Verify that the agent never waits for a user. Attempt concurrent execution of the same conversation and verify it cannot start a second active run.

## Scope boundary

The five milestones cover typed output, the event-sourced runtime, tools and reasoning, the agent experience, and production readiness. [The backlog](backlog.md) separates follow-up work from acceptance criteria. The initial design excludes concurrent runs within a conversation, parallel tools, generic middleware, distributed scheduling, production persistence adapters and built-in monetary accounting. The consuming application can enforce its own financial policies before each model call.
