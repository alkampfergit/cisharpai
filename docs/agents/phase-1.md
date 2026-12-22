# Phase 1 epic · Typed structured output for Cisharpai

[Architecture](README.md) · [Decisions](decisions.md#schema-guided-decisions-and-structured-output) · [Phase roadmap](backlog.md)

**Refined proposal for review.** Expand AG-06 and AG-07 into ten children for this epic. All identifiers below are planning IDs. Open only this phase when publishing issues. Review the working package before refining Phase 2.

## What a caller should be able to do

An application supplies an existing `IChatCompletionClient` and a CLR result type. It receives a validated value or a failure it can inspect, with provider diagnostics and usage preserved. The standalone convenience API may correct invalid output. A future agent can authorize and record each attempt separately. Installing `Cisharpai.StructuredOutput` requires neither Agents nor a specific provider package.

```csharp
public sealed record OrderSummary(string OrderNumber, string? Region);

// Proposed shape. Each line illustrates a separate way to make the request.
var attempt = await client.TryGetStructuredOutputAsync<OrderSummary>(request, cancellationToken);
var result = await client.GetStructuredOutputAsync<OrderSummary>(
    request, new StructuredOutputOptions { MaxCorrectionAttempts = 1 }, cancellationToken);
```

Keep the same behavior for a runtime `Type`. A caller with only a JSON Schema can request a validated `JsonElement`. A correction limit of one means at most two client calls. A configuration or capability failure can stop before either call.

## Development plan

While AG-06a checks packages, another contributor can prepare example payloads for AG-06b. Land AG-06a and AG-06b in order. Then use **four independent branches**. Each branch has a first child and a follow-on. Developers can start their second child as soon as its prerequisites are ready. There is no global barrier between the two columns.

| Owner | First child | Follow-on | Exclusive production and test folders |
|---|---|---|---|
| A · CLR contracts | AG-06c generation | AG-06d polymorphism | `Generation/`, `Generation/Polymorphism/` |
| B · Provider behavior | AG-06e schema adaptation | AG-07b enforcement | `Adaptation/`, `Enforcement/` |
| C · Local processing | AG-06f validation | AG-07d caching | `Validation/`, `Caching/` |
| D · Caller experience | AG-07a single attempt | AG-07c correction | `Attempts/`, `Correction/` |

The folders are relative to `src/Cisharpai.StructuredOutput/` and `src/Cisharpai.Tests/StructuredOutput/`. Five children are ready after AG-06b. AG-07d can use a test generator and run on a fifth branch immediately. Pairing it with AG-06f keeps the number of active branches down while the longer dependency chains finish. With three developers, finish A, B and C first, then assign D to the first free owner.

```mermaid
flowchart TD
    A["AG-06a Package and dependency check"] --> B["AG-06b Shared contracts and fixtures"]
    B --> C["AG-06c CLR generation"]
    C --> D["AG-06d Polymorphism"]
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

The arrows show **development dependencies**. Tests against stubs let AG-07a and AG-07c progress while other branches implement their collaborators. The final package needs every branch. Keep end-to-end acceptance open until the concrete components have run together.

### Who edits shared files

- **AG-06a owner** handles solution and project references, central versions, architecture allowlists and build/pack scripts. No parallel branch edits those files independently.
- **AG-06b owner** publishes immutable contracts and read-only fixtures under `Contracts/` and `StructuredOutput/Fixtures/` respectively. If a contract proves insufficient, land one change there and update dependent branches before continuing.
- **Branch owners** add their own source, NUnit tests and documentation examples in distinct files. Use hand-written fixtures, the existing [fake client](../../src/Cisharpai.Testing/FakeChatCompletionClient.cs) and NSubstitute for mocks. Use separate worktrees to isolate build outputs.
- **One integration owner** wires concrete defaults, public extension methods and optional DI together. This owner assembles package documentation, wiki navigation, release notes, project overview and any affected expert guide. Coordinate these shared edits in the phase PR. Each feature supplies its test and documentation changes.

Keep AG-06c and AG-06d together because discriminator handling changes the exporter. Keep AG-06e and AG-07b together because an unsupported schema must lead to the same decision in both. Keep AG-07a and AG-07c together because they share error classification. No branch should require changes to existing provider request serialization.

## Choices to verify before parallel development

| Decision | Proposed starting point | Evidence and check |
|---|---|---|
| Serialization and export | `System.Text.Json.Schema.JsonSchemaExporter` from the .NET 10 API. Use a compatible 10.x package for `net8.0`. | [Exporter source](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Text.Json/src/System/Text/Json/Schema/JsonSchemaExporter.cs) and [10.0.16 manifest](https://api.nuget.org/v3-flatcontainer/system.text.json/10.0.16/system.text.json.nuspec). Verify target-specific dependencies, especially `System.IO.Pipelines`, and run equivalent consumer examples on both frameworks. |
| Local validation | Evaluate `JsonSchema.Net` 8.0.5 behind a small validator interface. Use the supported Draft 2020-12 subset, local references only. | [8.0.5 manifest](https://api.nuget.org/v3-flatcontainer/jsonschema.net/8.0.5/jsonschema.net.nuspec) lists MIT and both targets. [9.7.3 manifest](https://api.nuget.org/v3-flatcontainer/jsonschema.net/9.7.3/jsonschema.net.nuspec) requires acceptance of `OSMFEULA.txt`. Review the exact version, maintenance, advisories and resolved dependencies before adoption. |
| Package isolation | Publish types from the BCL and Cisharpai in the public API. Keep evaluator types internal. | [Central transitive pinning](../../Directory.Packages.props) is enabled. Inspect both dependency graphs and generated NuGet metadata, including JsonPointer.Net, Json.More.Net and Humanizer.Core. Resolve any incompatible pin once in AG-06a. |

The manifests establish candidate assets and declared licenses. Restore, compilation, vulnerability checks and consumption from a local NuGet feed are AG-06a tests. If the validator candidate fails review, evaluate a maintained alternative against the same fixtures before choosing the dependency. Keep the existing System.Text.Json serialization contract.

## Shared contract for the four branches

- **Canonical schema.** Generate from the serializer contract or accept an explicit schema. Use the same naming rules, converters and polymorphism metadata for deserialization. Keep the original as an immutable snapshot. The adapter receives a copy. Local validation always uses the original.
- **Provider plan.** An enforcement policy selects a request path or returns an unsupported result before I/O. It takes the requested mode, discovered features and explicit model capabilities. The adapter can accept, transform or reject the schema. It never sends a request.
- **Attempt result.** Preserve `IsSuccess`, `ErrorMessage`, typed value when successful, effective mode, validation errors and the original [chat response](../../src/Cisharpai/Models/ChatCompletionResponse.cs) when present. Distinguish invalid JSON, schema violations, binding failure, unsupported capabilities, refusal, incomplete response and provider error. Preserve reported usage per attempt, model, status and raw payload availability. No new raw capture by default.
- **Single attempt.** Preflight → one client call → check cancellation, provider outcome and refusal → parse → validate → bind. A terminal outcome takes precedence over parsing the body. The helper introduces no retries, route changes or correction calls. Propagate cancellation. Follow existing API-error conventions.
- **Fixtures.** Share a hand-authored schema and expected outcomes for a nested order record, a required nullable field, an optional field, a collection, an enum, an explicitly discriminated action union and a local reference. Include valid, malformed, missing, null, wrong-type, unknown-discriminator and extra-property samples. Keep test expectations independent of exporter output.

## Child issues

### AG-06a · Package and verify dependencies

**Depends on** — None. **Owner** — Integration.

Create the package and settle dependency compatibility before consumers build against it.

- [ ] Use `$(LibraryTargetFrameworks)`, reference core only among solution libraries, include a package README and register in `Cisharpai.sln`, the unit test project, `architecture-rules.json` and `scripts/build.ps1`. Add central versions in one place. Check compiled architecture coverage as well.
- [ ] Restore and pack on the repository SDK. From isolated .NET 8 and 10 consumers, export a nested type and evaluate one valid and one invalid payload using the candidates. Record actual versions, license review, audit output and differences. Do not suppress build warnings.
- [ ] Inspect the packed dependencies for accidental provider, Agents or testing dependencies. Document the selected dependencies before AG-06b.

### AG-06b · Publish contracts and fixtures

**Depends on** — AG-06a. **Owner** — Integration.

Give each developer a stable input and output to build against. Keep the public API small. Internal contracts are sufficient for implementation-only collaborators.

- [ ] Define immutable options, attempt outcomes and validation diagnostics. Specify generator, adapter, validator, enforcement plan and single-attempt boundaries. Agree on schema ownership, serializer option identity, cancellation and error precedence.
- [ ] Supply the shared fixtures above and a scriptable single-attempt substitute. Each downstream owner can write a passing isolated test without referencing another branch.
- [ ] Specify the generic, runtime type and explicit-schema entry points and the correction budget. Reserve a single place for the integration owner to connect defaults.

### AG-06c · Generate CLR schemas

**Depends on** — AG-06b. **Owner** — A.

- [ ] Export the same semantics for generic and runtime types. Exercise nested objects, arrays, enums, naming policies, ignored members and property names on both frameworks.
- [ ] Distinguish presence from nullability. Round-trip a required nullable property and a genuinely optional field. Report unsupported converters or shapes clearly.
- [ ] Leave caller-owned serializer settings unchanged. Compare schema meaning using fixtures instead of relying on JSON property order.

### AG-06d · Support discriminated unions

**Depends on** — AG-06c. **Owner** — A.

- [ ] Export a nested abstract action with two explicitly registered derived types. Bind both variants to the expected CLR type using the same discriminator rules.
- [ ] Test missing, unknown, duplicate and out-of-order discriminators. Document behavior consistent with serializer settings. Reject ambiguous mappings.
- [ ] Exercise recursive references without infinite expansion. Report constructs that a target profile cannot represent to the adapter through the shared contract.

### AG-06e · Adapt a schema to a declared capability profile

**Depends on** — AG-06b. **Owner** — B.

- [ ] Adapt a copy of the canonical fixture. Check nested object requirements, additional properties, nullable fields, alternatives and local references. Reusing the original with a different profile yields independent results.
- [ ] Return a useful schema path and explanation for unsupported constructs. Never silently discard a constraint to claim strict compatibility.
- [ ] Test with hand-authored schemas without calling a model or depending on any provider implementation.

### AG-06f · Validate locally and report actionable failures

**Depends on** — AG-06b. **Owner** — C.

- [ ] Validate the response against the original schema before CLR binding. Distinguish malformed JSON, a bad schema and a schema mismatch. Return instance path and failing keyword without including sensitive payloads by default.
- [ ] Cover required and nullable fields, enums, additional properties, alternatives and local references. Resolve no external files or network references. Fail clearly for unsupported or unresolved constraints.
- [ ] Compare valid and invalid results on both targets. A parseable JSON object that violates the schema must fail.

### AG-07a · Execute one typed attempt

**Depends on** — AG-06b. **Owner** — D.

- [ ] Use the shared collaborators to support generic, runtime type and explicit schema results. Verify one client call for a valid plan and zero calls on a preflight failure. Keep the original request and messages unchanged.
- [ ] Use scripted responses for success, failure, refusal, incomplete output, invalid JSON, validation failure and CLR binding failure. Retain the source response and diagnostics. Check cancellation before dispatch and after return.
- [ ] Test with substitute collaborators first. During epic integration repeat with the concrete generator, adapter, enforcement policy and validator.

### AG-07b · Select and enforce the permitted request mode

**Depends on** — AG-06e. **Owner** — B.

- [ ] Implement the proposed policy table below. Evaluate capability and compatibility before invocation. Expose which path was selected. A strict request with unknown support cannot silently downgrade.
- [ ] Exercise enabled and disabled JSON features, custom profiles and incompatible schemas. Reject conflicting output-format overrides before dispatch while preserving unrelated `ExtraParameters`.
- [ ] Verify request shapes with existing fake captures and offline provider request tests. Do not infer native schema guarantees merely from the presence of the feature or a provider name.

### AG-07c · Add bounded correction for standalone callers

**Depends on** — AG-07a. **Owner** — D.

- [ ] Build on the one-attempt primitive. Default to zero corrections. For a limit of N, allow at most 1 + N client calls. Reject negative limits before dispatch.
- [ ] Retry only correctable model output errors. Supply concise feedback without mutating the caller's messages. Stop on success, refusal, incomplete response, provider error, invalid configuration, unsupported mode, cancellation or exhaustion.
- [ ] Verify invalid then valid, repeated invalid, zero budget and cancellation between attempts. Preserve ordered attempt results and usage. Leave the primitive independently callable for future agent authorization.

### AG-07d · Cache generated schemas safely

**Depends on** — AG-06b. **Owner** — C.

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

[JsonOutputOptions.Validate](../../src/Cisharpai/Models/JsonOutputOptions.cs) checks option presence and schema JSON syntax. It does not evaluate a returned value. [IJsonOutputFeature](../../src/Cisharpai/Features/Chat/IJsonOutputFeature.cs) exposes a call but no per-deployment strictness guarantee. Use [existing request examples](../../wiki/json-output.md) and exercise the following differences offline.

| Existing client | Integration check |
|---|---|
| OpenAI and Azure OpenAI | Cover Chat Completions `response_format` and Responses `text.format`. Check explicit strict settings and refusals where exposed. |
| Azure AI Inference | Test `response_format` with a declared deployment profile and with unknown capabilities. |
| Anthropic | Cover `output_config.format` for schemas and prompt-assisted JSON mode. Verify local validation even if a provider strips fences. |
| Cohere | Exercise `json_object` with its schema field. No inference of strict support from an option alone. |

**Accounting boundary.** A logical attempt counts calls through the current client interface. [Azure OpenAI](../../src/Cisharpai.Azure/AzureOpenAi/AzureOpenAiChatCompletionClient.cs) can try another route or model internally. One logical attempt can involve multiple HTTP requests. Document this distinction for future user authorization and accounting. Never claim transport-level attempt control from the structured-output wrapper.

## Integration and handoff

1. Use a phase integration branch for combined builds. Child PRs targeting a feature branch do not match the [current CI triggers](../../.github/workflows/ci.yml). Run local checks on each branch and exercise combined CI through a phase PR targeting `develop`. A push to `develop` can publish packages.
2. Run the new NUnit tests on both target frameworks. Then run the architecture checks and full build in the integration worktree. The build script cleans output directories, so isolate them across worktrees.

```sh
dotnet test src/Cisharpai.Tests/Cisharpai.Tests.csproj -c Release -f net8.0 --filter FullyQualifiedName~StructuredOutput
dotnet test src/Cisharpai.Tests/Cisharpai.Tests.csproj -c Release -f net10.0 --filter FullyQualifiedName~StructuredOutput
pwsh -NoProfile -File .claude/skills/speckit-local-full/scripts/architecture.ps1
pwsh -NoProfile -File scripts/build.ps1
```

3. Consume the packed library in both target frameworks. Demonstrate a nested typed result, a union, runtime type and raw schema, unsupported strict mode with zero calls, and an invalid response corrected exactly once. Recheck the [project checklist](../../AGENTS.md). Keep live provider tests separate from credential-free acceptance.
4. Before refining Phase 2, capture the actual API, dependency versions, provider matrix, any unsupported schema constructs, per-attempt diagnostics and measured call counts. Use those results to revisit the agent executor boundary. Keep subsequent phases at roadmap detail until then.
