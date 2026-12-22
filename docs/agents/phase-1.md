# Phase 1 epic · Typed structured output for Cisharpai

[🎯 EPIC #125](https://github.com/alkampfergit/cisharpai/issues/125) · [Architecture](README.md) · [Decisions](decisions.md#schema-guided-decisions-and-structured-output) · [Phase roadmap](backlog.md)

**Deliverable** — A standalone `Cisharpai.StructuredOutput` package for .NET 8 and .NET 10. An application can turn a message into a validated C# record using its existing chat client. No agent runtime, provider SDK or third-party schema library is required by the package.

## What developers gain

Today, [structured output](../../wiki/json-output.md) accepts a JSON Schema string supplied by the caller and returns the model response as text. For an order import, each application must keep its schema in sync with its C# types, check the response and decide what to do when a field is invalid.

After this epic, the application defines its result once. The package handles the work between the model and the type.

| Application need | Phase 1 behavior |
|---|---|
| Add a field to an order | Generate the schema from the updated record using the same serialization settings used to read the response. |
| Keep malformed data out of business logic | Check the response against the original contract before returning a value. Report which field failed and why. |
| Change models or deployments | Use the same typed call with an explicit enforcement policy. A strict request fails before dispatch if support cannot be established. |
| Control extra model calls | Make one attempt by default. Opt into bounded correction and inspect the response and reported usage for each attempt. |
| Choose one of several allowed classes | Pass a list of CLR types for the whole response or one property. Receive an instance of the selected class. No union declaration or JSON attributes required. |
| Work with types discovered at runtime | Supply a CLR `Type` or a supported explicit schema. An untyped schema returns a validated `JsonElement`. |

## Extract a purchase order from a message

This is the proposed consumer API and an acceptance example for the epic. The host already has an [IChatCompletionClient](../../src/Cisharpai/IChatCompletionClient.cs) with a model configured. Here the caller explicitly selects JSON mode, so a client with JSON mode can use local schema checks even when strict schema enforcement is unavailable.

```csharp
using Cisharpai;
using Cisharpai.Models;
using Cisharpai.StructuredOutput;

public sealed record OrderLine(string Sku, int Quantity);
public sealed record PurchaseOrder(string OrderNumber, OrderLine[] Lines);

public static class OrderImport
{
    public static async Task PrintAsync(
        IChatCompletionClient client, string email, CancellationToken ct)
    {
        var request = new ChatCompletionRequest(Messages:
        [
            new LlmMessage(LlmRole.System, "Extract the purchase order as JSON."),
            new LlmMessage(LlmRole.User, email)
        ]);

        var result = await client.GetStructuredOutputAsync<PurchaseOrder>(
            request,
            new StructuredOutputOptions
            {
                Enforcement = SchemaEnforcement.JsonMode,
                MaxCorrectionAttempts = 1
            },
            ct);

        if (!result.IsSuccess || result.Value is not { } order)
        {
            Console.Error.WriteLine(result.ErrorMessage);
            return;
        }

        foreach (var line in order.Lines)
            Console.WriteLine($"{order.OrderNumber} / {line.Sku} / {line.Quantity}");
    }
}
```

For the message “Order PO-42. Please ship three units of SKU A17.” the application should print `PO-42 / A17 / 3`. A deterministic test can script the following responses.

| First model response | Expected behavior |
|---|---|
| `{"OrderNumber":"PO-42","Lines":[{"Sku":"A17","Quantity":3}]}` | Return a typed order in one client call. |
| `{"OrderNumber":"PO-42","Lines":[{"Sku":"A17","Quantity":"three"}]}` | Identify `/Lines/0/Quantity` as an invalid integer. If the second response is valid, return the order and retain both attempts. |
| The same invalid quantity twice | Stop after two calls. Return a failure with a field-level diagnostic. No order reaches the loop. |
| Provider refusal | Stop immediately, preserve the refusal and skip correction. |

Validation checks the shape and types. The application still decides whether the SKU exists, quantities are allowed and the extracted details match the source.

For a workflow that must authorize each attempt separately, use `TryGetStructuredOutputAsync<PurchaseOrder>` with the same enforcement mode. It performs at most one client invocation and leaves any correction to the caller. This is the boundary the future agent runtime will use.

**Definition of done** — Compile this example against the packed library on both target frameworks. Exercise the table with the existing fake client and assert values, diagnostic paths and call counts. Include the tested example in the package README and wiki.

## Choose one of several output classes

A caller can give the model a choice of result types. Register the allowed types for the entire response, or limit the choice to one property while keeping the rest of the response strongly typed. The caller supplies ordinary classes and a list of types. [AG-06d](#ag-06d-choose-one-of-several-allowed-clr-types) owns this feature.

### A list of root types

These records deliberately have identical fields. An application must be able to tell a lookup from a cancellation without guessing from the JSON shape.

```csharp
public sealed record LookupOrder(string OrderId);
public sealed record CancelOrder(string OrderId);
```

Given a request to classify the user's intent, the proposed overload accepts a list that can also come from a runtime registry. It returns one value, never a list of results.

```csharp
Type[] allowed = [typeof(LookupOrder), typeof(CancelOrder)];
var result = await client.GetStructuredOutputAsync(
    request, outputTypes: allowed, cancellationToken: ct);

if (result.IsSuccess)
{
    var message = result.Value switch
    {
        LookupOrder lookup => $"Look up {lookup.OrderId}",
        CancelOrder cancel => $"Request cancellation of {cancel.OrderId}",
        _ => throw new InvalidOperationException("Unexpected output type")
    };
    Console.WriteLine(message);
}
```

### A list for a property

```csharp
public sealed record OrderDecision(string Summary, object Action);
```

```csharp
var options = new StructuredOutputOptions()
    .WithAllowedTypes(nameof(OrderDecision.Action), allowed);

var decision = await client.GetStructuredOutputAsync<OrderDecision>(
    request, options, ct);

if (decision.IsSuccess && decision.Value is { Action: LookupOrder selected })
    Console.WriteLine($"{decision.Value.Summary} / {selected.OrderId}");
```

For `object Action`, the classes may be unrelated. If `Action` is declared as a base class or interface, every allowed type must be assignable to it. The same registration applies in both cases. The caller's model, other properties and unrelated requests keep their usual serializer behavior. Returning a command describes an intent. It never authorizes or executes it.

These examples assume a compatible configured model and use proposed names. The dedicated child below defines the contract independently of overload spelling.

## Development plan

[Epic #125](https://github.com/alkampfergit/cisharpai/issues/125) tracks the ten children below. AG-06 and AG-07 remain scope summaries. The arrows in the diagram and GitHub's native **blocked by** relationships represent implementation prerequisites. The table records the original graph even after the issues close.

| Child | Work | Prerequisite | Owner |
|---|---|---|---|
| [#126](https://github.com/alkampfergit/cisharpai/issues/126) · AG-06a | Package and verify dependencies | — | Integration |
| [#127](https://github.com/alkampfergit/cisharpai/issues/127) · AG-06b | Publish contracts and fixtures | [#126](https://github.com/alkampfergit/cisharpai/issues/126) | Integration |
| [#128](https://github.com/alkampfergit/cisharpai/issues/128) · AG-06c | Generate CLR schemas | [#127](https://github.com/alkampfergit/cisharpai/issues/127) | A |
| [#124](https://github.com/alkampfergit/cisharpai/issues/124) · AG-06d | Choose one of several allowed CLR types | [#128](https://github.com/alkampfergit/cisharpai/issues/128) | A |
| [#129](https://github.com/alkampfergit/cisharpai/issues/129) · AG-06e | Adapt a schema to a declared capability profile | [#127](https://github.com/alkampfergit/cisharpai/issues/127) | B |
| [#130](https://github.com/alkampfergit/cisharpai/issues/130) · AG-06f | Validate locally and report actionable failures | [#127](https://github.com/alkampfergit/cisharpai/issues/127) | C |
| [#131](https://github.com/alkampfergit/cisharpai/issues/131) · AG-07a | Execute one typed attempt | [#127](https://github.com/alkampfergit/cisharpai/issues/127) | D |
| [#132](https://github.com/alkampfergit/cisharpai/issues/132) · AG-07b | Select and enforce the permitted request mode | [#129](https://github.com/alkampfergit/cisharpai/issues/129) | B |
| [#133](https://github.com/alkampfergit/cisharpai/issues/133) · AG-07c | Add bounded correction for standalone callers | [#131](https://github.com/alkampfergit/cisharpai/issues/131) | D |
| [#134](https://github.com/alkampfergit/cisharpai/issues/134) · AG-07d | Cache generated schemas safely | [#127](https://github.com/alkampfergit/cisharpai/issues/127) | C |

### One PR per child

1. **Start from the latest `develop`.** The delivery decision supersedes the earlier idea of a phase-wide integration branch. Use a short-lived branch per child and target `develop` directly. The repository's [automation configuration](../../.automata/config.json) uses the same base.
2. **Check the prerequisite PR merged.** GitHub removes a native blocker when its issue closes, including manual closure. Confirm the change landed before relying on it. The `automated` label dispatches work separately. Apply it only when ready to start that child. Leave the tracking epic off the queue.
3. **Merge one child PR at a time.** Put `Closes #126` in the description of the first PR and substitute the corresponding child number thereafter. Link epic #125 as context without a closing keyword. Include focused tests, documentation and any required shared-file edits in the same PR.
4. **Verify closure and refresh.** Once CI and review pass, merge into `develop`. Verify GitHub closed the child and updated the blockers. Refresh the next branch from `develop` and rerun checks. Closing a prerequisite never applies `automated` to its dependants.

The first two merges are #126 and #127. This makes #128, #129, #130, #131 and #134 eligible. Then #128 unblocks #124, #129 unblocks #132 and #131 unblocks #133. If working sequentially, one valid order is `126 → 127 → 128 → 124 → 129 → 132 → 130 → 134 → 131 → 133`. The order among independent issues is a scheduling choice.

### Independent workstreams

The following groups reduce overlapping edits when preparing work in parallel. Each follow-on still uses its own PR.

| Owner | First child | Follow-on | Exclusive production and test folders |
|---|---|---|---|
| A · CLR contracts | AG-06c generation | AG-06d allowed output types | `Generation/`, `Generation/Polymorphism/` |
| B · Provider behavior | AG-06e schema adaptation | AG-07b enforcement | `Adaptation/`, `Enforcement/` |
| C · Local processing | AG-06f validation | AG-07d caching | `Validation/`, `Caching/` |
| D · Caller experience | AG-07a single attempt | AG-07c correction | `Attempts/`, `Correction/` |

The folders are relative to `src/Cisharpai.StructuredOutput/` and `src/Cisharpai.Tests/StructuredOutput/`. Five children are ready after AG-06b. AG-07d can use a test generator and start independently. Pairing it with AG-06f reduces concurrent work. With three developers, finish A, B and C first, then assign D to the first free owner.

```mermaid
flowchart TD
    A["AG-06a Package and dependency check"] --> B["AG-06b Shared contracts and fixtures"]
    B --> C["AG-06c CLR generation"]
    C --> D["AG-06d Allowed output types"]
    B --> E["AG-06e Adaptation"]
    E --> F["AG-07b Enforcement"]
    B --> G["AG-06f Validation"]
    B --> H["AG-07d Cache"]
    B --> I["AG-07a Single attempt"]
    I --> J["AG-07c Correction"]
    D --> K["Epic integration and consumer tests"]
    F --> K
    G --> K
    H --> K
    J --> K
```

The arrows show **development dependencies**. Tests against stubs let AG-07a and AG-07c progress while other branches implement their collaborators. The final package needs all ten children. Keep end-to-end acceptance open until the concrete components have run together.

### Who edits shared files

- **AG-06a owner** handles solution and project references, central versions, architecture allowlists and build/pack scripts. Coordinate any later edits to these files through the relevant child PR.
- **AG-06b owner** publishes immutable contracts and read-only fixtures under `Contracts/` and `StructuredOutput/Fixtures/` respectively. If a contract proves insufficient, land one change there and update dependent branches before continuing.
- **Branch owners** add their own source, NUnit tests and documentation examples in distinct files. Use hand-written fixtures, the existing [fake client](../../src/Cisharpai.Testing/FakeChatCompletionClient.cs) and NSubstitute for mocks. Use separate worktrees to isolate build outputs.
- **Each child owner** delivers a passing change including its own tests and documentation. Coordinate shared edits to wiki navigation, release notes, the project overview and any affected expert guide. As collaborators become available, wire the concrete defaults, public extension methods and optional DI. The final child PR verifies complete composition and both packaged examples.

Keep AG-06c and AG-06d together because exporting the allowed variants builds on the same CLR contracts. Keep AG-06e and AG-07b together because an unsupported schema must lead to the same decision in both. Keep AG-07a and AG-07c together because they share error classification. No branch should require changes to existing provider request serialization.

## Dependency policy and validation scope

Use **System.Text.Json** for schema export, JSON parsing and CLR binding. Keep the existing core API intact. Add no third-party JSON library or schema validator. The package owns only the extra checks needed for its documented schema subset and provider adaptations.

| Target | Approach |
|---|---|
| `net10.0` | Use the framework implementation of [JsonSchemaExporter](https://learn.microsoft.com/en-us/dotnet/api/system.text.json.schema.jsonschemaexporter?view=net-10.0). |
| `net8.0` | The inbox implementation predates the exporter. Reference a compatible Microsoft `System.Text.Json` 10.x package conditionally in StructuredOutput. Manage its version [centrally](../../Directory.Packages.props). Verify transitive dependencies in a clean app. |

The [Microsoft 10.0.16 package](https://www.nuget.org/packages/System.Text.Json/10.0.16) includes `GetJsonSchemaAsNode` in both target assets. This establishes API availability. AG-06a verifies the actual chosen patch, runtime compatibility and package graph. Avoid adding the reference to core or forcing unrelated projects to take a new dependency.

### Where custom code is needed

Exporting a schema describes the contract. Deserialization alone can accept a missing member or ignore an extra property. AG-06f checks the JSON tree against the canonical schema before binding. [JsonOutputOptions.Validate](../../src/Cisharpai/Models/JsonOutputOptions.cs) continues to cover request options and schema JSON syntax.

| Supported Phase 1 behavior | Implementation boundary |
|---|---|
| CLR types, naming, converters and polymorphism metadata | Use the built-in exporter with the serializer contract. Report incompatible contracts explicitly. |
| Local structural checks | Walk `JsonElement` values for primitive and nullable types, object properties, required fields, extra-property rules, arrays and their items. Distinguish an absent field from a present null. |
| Choices and nested references | Handle enum, constant discriminators, supported `anyOf` alternatives and local JSON Pointer references. Bound recursion and reject unresolved or external references. |
| Explicit schemas and custom constraints | Publish the exact supported keyword list. Recognize annotation-only fields separately. Reject unsupported assertions with their schema path before sending a request. Never silently omit a constraint. |

The first release targets the shapes needed by the examples, shared fixtures and declared supported CLR types. Full JSON Schema dialect support is outside Phase 1. If an exporter emits an unexpected assertion, add a focused test and implement the required check or reject that shape explicitly. Local validation must still apply the original contract after provider adaptation.

## Shared contract for the four branches

- **Canonical schema.** Generate from the serializer contract or accept an explicit schema. Use the same naming rules, converters and polymorphism metadata for deserialization. Keep the original as an immutable snapshot. The adapter receives a copy. Local validation always uses the original.
- **Provider plan.** An enforcement policy selects a request path or returns an unsupported result before I/O. It takes the requested mode, discovered features and explicit model capabilities. The adapter can accept, transform or reject the schema. It never sends a request.
- **Attempt result.** Preserve `IsSuccess`, `ErrorMessage`, typed value when successful, effective mode, validation errors and the original [chat response](../../src/Cisharpai/Models/ChatCompletionResponse.cs) when present. Distinguish invalid JSON, schema violations, binding failure, unsupported capabilities, refusal, incomplete response and provider error. Preserve reported usage per attempt, model, status and raw payload availability. No new raw capture by default.
- **Single attempt.** Preflight → one client call → check cancellation, provider outcome and refusal → parse → validate → bind. A terminal outcome takes precedence over parsing the body. The helper introduces no retries, route changes or correction calls. Propagate cancellation. Follow existing API-error conventions.
- **Fixtures.** Share a hand-authored schema and expected outcomes for a nested order record, a required nullable field, an optional field, a collection, an enum, two unrelated actions with identical fields, a property declared as `object` and a second property declared as a base class and a local reference. Include valid, malformed, missing, null, wrong-type, unknown-choice and extra-property samples. Agree on the internal shape for type choices before splitting the branches. Keep test expectations independent of exporter output.

## Child issues

### AG-06a · Package and verify dependencies

[#126](https://github.com/alkampfergit/cisharpai/issues/126) · **Depends on** — None. **Owner** — Integration.

Create the package and settle dependency compatibility before consumers build against it.

- [ ] Use `$(LibraryTargetFrameworks)`, reference core only among solution libraries, include a package README and register in `Cisharpai.sln`, the unit test project, `architecture-rules.json` and `scripts/build.ps1`. Add central versions in one place. Check compiled architecture coverage as well.
- [ ] Restore and pack on the repository SDK. In isolated .NET 8 and 10 consumers, export the purchase order schema with System.Text.Json and deserialize its valid example. Record the chosen patch, dependency graphs, audit output and target differences. Do not suppress build warnings.
- [ ] Check the packed dependencies for provider, Agents, testing or third-party schema packages. Verify the extra Microsoft reference is limited to the target that needs it.

### AG-06b · Publish contracts and fixtures

[#127](https://github.com/alkampfergit/cisharpai/issues/127) · **Depends on** — AG-06a. **Owner** — Integration.

Give each developer a stable input and output to build against. Keep the public API small. Internal contracts are sufficient for implementation-only collaborators.

- [ ] Define immutable options, attempt outcomes and validation diagnostics. Specify generator, adapter, validator, enforcement plan and single-attempt boundaries. Agree on schema ownership, serializer option identity, cancellation and error precedence.
- [ ] Publish the supported keyword table and error paths with the shared fixtures, the order example and a scriptable single-attempt substitute. Each downstream owner can write a passing isolated test without referencing another branch.
- [ ] Specify the generic, runtime type and explicit-schema entry points and the correction budget. Reserve a single place for the integration owner to connect defaults.

### AG-06c · Generate CLR schemas

[#128](https://github.com/alkampfergit/cisharpai/issues/128) · **Depends on** — AG-06b. **Owner** — A.

- [ ] Use `JsonSchemaExporter.GetJsonSchemaAsNode` for both generic and runtime types. Exercise nested objects, arrays, enums, naming policies, ignored members and property names on both frameworks.
- [ ] Distinguish presence from nullability. Round-trip a required nullable property and a genuinely optional field. Report unsupported converters or shapes clearly.
- [ ] Leave caller-owned serializer settings unchanged. Compare schema meaning using fixtures instead of relying on JSON property order.

### AG-06d Choose one of several allowed CLR types

[#124](https://github.com/alkampfergit/cisharpai/issues/124) · **Depends on** — AG-06c. **Owner** — A. **Examples** — [Whole response and property selection](#choose-one-of-several-output-classes).

As an application developer, I want to supply a runtime list of concrete classes and receive exactly one allowed instance, either as the result or inside a containing result. My domain classes need no common base for a root or `object` choice, no discriminator member, no JSON attributes and no special converter of their own.

- [ ] **Whole response.** Exercise both unrelated records from the example through a runtime `Type[]`, including the identical-field case. Return the actual selected CLR instance. Reject empty, duplicate, abstract and open generic choices before calling the client.
- [ ] **Property.** Exercise a named `object` property and a base-typed property with two assignable subclasses. Bind the selected concrete class, preserve the surrounding fields and honor JSON property names. Fail before dispatch for unknown members or incompatible candidates. Keep the mapping local to the configured member and request.
- [ ] **Unambiguous binding.** Test missing, unknown, duplicate and reordered selection metadata, a malformed payload, and a mismatch between the selected type and its payload. Never resolve a model-supplied CLR type name, guess by property order or fall back to the first successful deserialization. A correctable response failure follows the normal correction budget.

**One implementation to evaluate.** Build a private mapping from model-facing identifiers to the exact allowed types. Present each choice with enough semantic information to distinguish its purpose. One possible internal representation for a nested choice is shown below. The package generates and consumes the wrapper. The C# examples expose only the selected instances.

```json
{
  "summary": "Check the status of order 42",
  "action": {
    "value": { "orderId": "42" },
    "choice": "lookup_order"
  }
}
```

A root choice can use the same wrapper without the surrounding decision. Each alternative can pair a constant choice identifier with the appropriate payload schema. For providers that require an object at the root, put the alternatives under a required property if supported. Preserve the association between each identifier and its payload. If a strict provider cannot represent it, report incompatibility before sending. A configured weaker mode still requires local checks.

**Parallel work.** AG-06b supplies fixed examples for A through D. A owns type mapping and CLR binding, B checks strict provider compatibility in AG-06e, C validates the tagged alternatives in AG-06f, and D tests the overloads in AG-07a. AG-07d must distinguish different allowed lists on the same type and property. Integrate both examples through the fake client on both target frameworks. No new child or dependency on Agents is needed.

**Feasibility evidence.** The [reproducible System.Text.Json experiment](experiments/allowed-types.md) passed 25 checks on each of .NET 8.0.34 (Microsoft package 10.0.16) and .NET 10.0.15 (framework). It exported the individual CLR contracts and used a private choice map plus a property-specific converter to bind identical-shaped records, `object` and base-typed properties. Reading the wrapper as a JSON object allowed the choice to appear last. The experiment did not exercise a live model, the final composed schema or the planned package API. The acceptance tests above still belong to implementation.

### AG-06e · Adapt a schema to a declared capability profile

[#129](https://github.com/alkampfergit/cisharpai/issues/129) · **Depends on** — AG-06b. **Owner** — B.

- [ ] Adapt a copy of the canonical fixture. Check nested object requirements, additional properties, nullable fields, alternatives and local references. Reusing the original with a different profile yields independent results.
- [ ] Return a useful schema path and explanation for unsupported constructs. Never silently discard a constraint to claim strict compatibility.
- [ ] Test with hand-authored schemas without calling a model or depending on any provider implementation.

### AG-06f · Validate locally and report actionable failures

[#130](https://github.com/alkampfergit/cisharpai/issues/130) · **Depends on** — AG-06b. **Owner** — C.

- [ ] Use System.Text.Json and focused local checks to validate the response against the original schema before CLR binding. Distinguish malformed JSON, a bad schema and a schema mismatch. Return instance path and failing keyword without including sensitive payloads by default.
- [ ] Cover required and nullable fields, enums, additional properties, alternatives and local references. Resolve no external files or network references. Reject unsupported assertions and invalid references at preflight. Test a non-progressing reference cycle and depth limits.
- [ ] Compare valid and invalid results on both targets. A parseable JSON object that violates the schema must fail.

### AG-07a · Execute one typed attempt

[#131](https://github.com/alkampfergit/cisharpai/issues/131) · **Depends on** — AG-06b. **Owner** — D.

- [ ] Use the shared collaborators to support generic, runtime type and explicit schema results. Verify one client call for a valid plan and zero calls for an unsupported schema keyword or other preflight failure. Keep the original request and messages unchanged.
- [ ] Use scripted responses for success, failure, refusal, incomplete output, invalid JSON, validation failure and CLR binding failure. Retain the source response and diagnostics. Check cancellation before dispatch and after return.
- [ ] Test with substitute collaborators first. During epic integration repeat with the concrete generator, adapter, enforcement policy and validator.

### AG-07b · Select and enforce the permitted request mode

[#132](https://github.com/alkampfergit/cisharpai/issues/132) · **Depends on** — AG-06e. **Owner** — B.

- [ ] Implement the proposed policy table below. Evaluate capability and compatibility before invocation. Expose which path was selected. A strict request with unknown support cannot silently downgrade.
- [ ] Exercise enabled and disabled JSON features, custom profiles and incompatible schemas. Reject conflicting output-format overrides before dispatch while preserving unrelated `ExtraParameters`.
- [ ] Verify request shapes with existing fake captures and offline provider request tests. Do not infer native schema guarantees merely from the presence of the feature or a provider name.

### AG-07c · Add bounded correction for standalone callers

[#133](https://github.com/alkampfergit/cisharpai/issues/133) · **Depends on** — AG-07a. **Owner** — D.

- [ ] Build on the one-attempt primitive. Default to zero corrections. For a limit of N, allow at most 1 + N client calls. Reject negative limits before dispatch.
- [ ] Retry only correctable model output errors. Supply concise feedback without mutating the caller's messages. Stop on success, refusal, incomplete response, provider error, invalid configuration, unsupported mode, cancellation or exhaustion.
- [ ] Verify invalid then valid, repeated invalid, zero budget and cancellation between attempts. Preserve ordered attempt results and usage. Leave the primitive independently callable for future agent authorization.

### AG-07d · Cache generated schemas safely

[#134](https://github.com/alkampfergit/cisharpai/issues/134) · **Depends on** — AG-06b. **Owner** — C.

- [ ] Wrap the generator. Scope reuse to a compatible type, serializer contract and customization configuration. Test cache separation across naming policies, enum converters and profiles.
- [ ] Cache immutable canonical output only. Keep provider transformations and request-specific changes isolated. Provide a way to bypass reuse for changing contracts.
- [ ] Test simultaneous callers, failed generation and mutation isolation using a counting substitute. Verify behavior again with the real exporter during integration.

## Proposed enforcement policy

| Caller choice | Behavior before the call |
|---|---|
| Strict | Require the JSON feature and a compatible declared strict schema capability. Fail closed on missing or unknown support. |
| JSON mode | Ask the feature for JSON and include the expected structure in the instructions. Validate locally. Some providers emulate JSON mode. |
| Prompt | Explicitly allow a schema in the prompt with ordinary chat completion and local validation. |
| Auto | Choose the strongest compatible path from the modes the caller permits. Resolve before dispatch. Never spend a second call discovering capabilities. |

For review, default to strict with explicit model capabilities and zero automatic corrections. Weaker modes require caller permission. A provider with schema support but no proven strict guarantee must never be reported as strict.

[IJsonOutputFeature](../../src/Cisharpai/Features/Chat/IJsonOutputFeature.cs) exposes a call but no per-deployment strictness guarantee. Use [existing request examples](../../wiki/json-output.md) and exercise the following differences offline.

| Existing client | Integration check |
|---|---|
| OpenAI and Azure OpenAI | Cover Chat Completions `response_format` and Responses `text.format`. Check explicit strict settings and refusals where exposed. |
| Azure AI Inference | Test `response_format` with a declared deployment profile and with unknown capabilities. |
| Anthropic | Cover `output_config.format` for schemas and prompt-assisted JSON mode. Verify local validation even if a provider strips fences. |
| Cohere | Exercise `json_object` with its schema field. No inference of strict support from an option alone. |

**Accounting boundary.** A logical attempt counts calls through the current client interface. [Azure OpenAI](../../src/Cisharpai.Azure/AzureOpenAi/AzureOpenAiChatCompletionClient.cs) can try another route or model internally. One logical attempt can involve multiple HTTP requests. Document this distinction for future user authorization and accounting. Never claim transport-level attempt control from the structured-output wrapper.

## Integration and handoff

1. Run the [repository CI](../../.github/workflows/ci.yml) on each PR targeting `develop`. A push to `develop` can publish NuGet packages. Review the package list in #126 and check what each merge will publish. Keep each child buildable without pending siblings.
2. Run the new NUnit tests on both target frameworks. Then run the architecture checks and full build in the child worktree. The build script cleans output directories, so isolate them across worktrees.

```sh
dotnet test src/Cisharpai.Tests/Cisharpai.Tests.csproj -c Release -f net8.0 --filter FullyQualifiedName~StructuredOutput
dotnet test src/Cisharpai.Tests/Cisharpai.Tests.csproj -c Release -f net10.0 --filter FullyQualifiedName~StructuredOutput
pwsh -NoProfile -File .claude/skills/speckit-local-full/scripts/architecture.ps1
pwsh -NoProfile -File scripts/build.ps1
```

3. Run the [purchase order example](#extract-a-purchase-order-from-a-message) against the packed library in both target frameworks. Exercise [both allowed-type examples](#choose-one-of-several-output-classes), a runtime type and raw schema, unsupported strict mode with zero calls, and an invalid response corrected exactly once. Recheck the [project checklist](../../AGENTS.md). Keep live provider tests separate from credential-free acceptance.
4. Complete the [Phase 1 handoff record](discussion.md#phase-1-handoff) in the final child PR. Verify all ten child merges, the combined checks and consumer examples before closing #125. Use the record to refine Phase 2. Keep subsequent phases at roadmap detail until then.
