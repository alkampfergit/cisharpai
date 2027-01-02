using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using Cisharpai.Features.Chat;
using Cisharpai.Models;
using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.StructuredOutput.Attempts;

/// <summary>
/// Executes a single structured-output attempt: preflight, dispatch,
/// classify, parse, validate and bind. No correction logic — that
/// belongs to a higher-level orchestrator.
/// </summary>
public sealed class StructuredOutputAttemptExecutor
{
    private readonly IChatCompletionClient _client;
    private readonly ISchemaGenerator _generator;
    private readonly ISchemaAdapter _adapter;
    private readonly IOutputValidator _validator;
    private readonly IEnforcementPlanResolver _planResolver;

    public StructuredOutputAttemptExecutor(
        IChatCompletionClient client,
        ISchemaGenerator generator,
        ISchemaAdapter adapter,
        IOutputValidator validator,
        IEnforcementPlanResolver planResolver)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));
        _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _planResolver = planResolver ?? throw new ArgumentNullException(nameof(planResolver));
    }

    public async Task<StructuredOutputResult<T>> ExecuteAsync<T>(
        ChatCompletionRequest request,
        StructuredOutputOptions options,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var serializerOptions = options.SerializerOptions is { } callerOptions
            ? new JsonSerializerOptions(callerOptions)
            : JsonSerializerOptions.Default;
        var modelOverrideRejection = ValidateModelOverride(request);
        if (modelOverrideRejection is not null)
            return PreflightRejection<T>(
                new EnforcementPlan
                {
                    IsSupported = false,
                    RejectionReason = modelOverrideRejection,
                    RequestedMode = options.Enforcement,
                    EffectiveMode = options.Enforcement
                }, []);

        var canonicalSchema = GenerateSchema(typeof(T), options, serializerOptions);

        var schemaPreflightIssues = _validator.Preflight(canonicalSchema);
        if (schemaPreflightIssues.Count > 0)
            return PreflightRejection<T>(
                new EnforcementPlan
                {
                    IsSupported = false,
                    RejectionReason = "Schema failed preflight validation.",
                    RequestedMode = options.Enforcement,
                    EffectiveMode = options.Enforcement
                }, schemaPreflightIssues);

        var effectiveTarget = ExtractEffectiveModel(request);
        var (plan, adaptationResult) = ResolvePlan(options.Enforcement, canonicalSchema, effectiveTarget);

        if (!plan.IsSupported)
            return PreflightRejection<T>(plan, adaptationResult.Issues);

        var dispatchRejection = ValidateDispatchCapability(plan);
        if (dispatchRejection is not null)
            return PreflightRejection<T>(
                plan with { IsSupported = false, RejectionReason = dispatchRejection },
                adaptationResult.Issues);

        var conflictRejection = ValidateExtraParametersConflict(request, plan);
        if (conflictRejection is not null)
            return PreflightRejection<T>(
                plan with { IsSupported = false, RejectionReason = conflictRejection },
                adaptationResult.Issues);

        ct.ThrowIfCancellationRequested();

        var schemaName = options.SchemaName ?? NormalizeSchemaName(typeof(T).Name);
        var response = await DispatchAsync(request, plan, adaptationResult, schemaName, ct)
            .ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();

        var (outcome, rawJson, diagnostics) = ClassifyAndParse(response, plan, canonicalSchema);

        if (outcome != AttemptOutcome.Success)
            return BuildFailure<T>(outcome, plan, response, rawJson, diagnostics);

        return Bind<T>(response, plan, rawJson!, serializerOptions);
    }

    public async Task<StructuredOutputResult<object>> ExecuteAsync(
        ChatCompletionRequest request,
        Type targetType,
        StructuredOutputOptions options,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var serializerOptions = options.SerializerOptions is { } callerOptions
            ? new JsonSerializerOptions(callerOptions)
            : JsonSerializerOptions.Default;
        var modelOverrideRejection = ValidateModelOverride(request);
        if (modelOverrideRejection is not null)
            return PreflightRejection<object>(
                new EnforcementPlan
                {
                    IsSupported = false,
                    RejectionReason = modelOverrideRejection,
                    RequestedMode = options.Enforcement,
                    EffectiveMode = options.Enforcement
                }, []);

        var canonicalSchema = GenerateSchema(targetType, options, serializerOptions);

        var schemaPreflightIssues = _validator.Preflight(canonicalSchema);
        if (schemaPreflightIssues.Count > 0)
            return PreflightRejection<object>(
                new EnforcementPlan
                {
                    IsSupported = false,
                    RejectionReason = "Schema failed preflight validation.",
                    RequestedMode = options.Enforcement,
                    EffectiveMode = options.Enforcement
                }, schemaPreflightIssues);

        var effectiveTarget = ExtractEffectiveModel(request);
        var (plan, adaptationResult) = ResolvePlan(options.Enforcement, canonicalSchema, effectiveTarget);

        if (!plan.IsSupported)
            return PreflightRejection<object>(plan, adaptationResult.Issues);

        var dispatchRejection = ValidateDispatchCapability(plan);
        if (dispatchRejection is not null)
            return PreflightRejection<object>(
                plan with { IsSupported = false, RejectionReason = dispatchRejection },
                adaptationResult.Issues);

        var conflictRejection = ValidateExtraParametersConflict(request, plan);
        if (conflictRejection is not null)
            return PreflightRejection<object>(
                plan with { IsSupported = false, RejectionReason = conflictRejection },
                adaptationResult.Issues);

        ct.ThrowIfCancellationRequested();

        var schemaName = options.SchemaName ?? NormalizeSchemaName(targetType.Name);
        var response = await DispatchAsync(request, plan, adaptationResult, schemaName, ct)
            .ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();

        var (outcome, rawJson, diagnostics) = ClassifyAndParse(response, plan, canonicalSchema);

        if (outcome != AttemptOutcome.Success)
            return BuildFailure<object>(outcome, plan, response, rawJson, diagnostics);

        return BindRuntime(response, plan, rawJson!, targetType, serializerOptions);
    }

    public async Task<StructuredOutputResult<JsonElement>> ExecuteAsync(
        ChatCompletionRequest request,
        JsonNode explicitSchema,
        StructuredOutputOptions options,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var modelOverrideRejection = ValidateModelOverride(request);
        if (modelOverrideRejection is not null)
            return PreflightRejection<JsonElement>(
                new EnforcementPlan
                {
                    IsSupported = false,
                    RejectionReason = modelOverrideRejection,
                    RequestedMode = options.Enforcement,
                    EffectiveMode = options.Enforcement
                }, []);

        var schemaSnapshot = explicitSchema.DeepClone();

        var schemaPreflightIssues = _validator.Preflight(schemaSnapshot);
        if (schemaPreflightIssues.Count > 0)
            return PreflightRejection<JsonElement>(
                new EnforcementPlan
                {
                    IsSupported = false,
                    RejectionReason = "Schema failed preflight validation.",
                    RequestedMode = options.Enforcement,
                    EffectiveMode = options.Enforcement
                }, schemaPreflightIssues);

        var effectiveTarget = ExtractEffectiveModel(request);
        var (plan, adaptationResult) = ResolvePlan(options.Enforcement, schemaSnapshot, effectiveTarget);
        plan = plan with { LibraryDeserializes = false };

        if (!plan.IsSupported)
            return PreflightRejection<JsonElement>(plan, adaptationResult.Issues);

        var dispatchRejection = ValidateDispatchCapability(plan);
        if (dispatchRejection is not null)
            return PreflightRejection<JsonElement>(
                plan with { IsSupported = false, RejectionReason = dispatchRejection },
                adaptationResult.Issues);

        var conflictRejection = ValidateExtraParametersConflict(request, plan);
        if (conflictRejection is not null)
            return PreflightRejection<JsonElement>(
                plan with { IsSupported = false, RejectionReason = conflictRejection },
                adaptationResult.Issues);

        ct.ThrowIfCancellationRequested();

        var schemaName = options.SchemaName ?? "Schema";
        var response = await DispatchAsync(request, plan, adaptationResult, schemaName, ct)
            .ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();

        var (outcome, rawJson, diagnostics) = ClassifyAndParse(response, plan, schemaSnapshot);

        if (outcome != AttemptOutcome.Success)
            return BuildFailure<JsonElement>(outcome, plan, response, rawJson, diagnostics);

        var attempt = BuildAttempt(AttemptOutcome.Success, plan, response, rawJson, diagnostics);
        using var doc = JsonDocument.Parse(rawJson!);
        return StructuredOutputResult<JsonElement>.Successful(
            doc.RootElement.Clone(),
            plan.EffectiveMode,
            attempt);
    }

    private JsonNode GenerateSchema(
        Type type, StructuredOutputOptions options, JsonSerializerOptions serializerOptions)
    {
        if (options.ExplicitSchema is not null)
            return JsonNode.Parse(options.ExplicitSchema)!;

        return _generator.GenerateSchema(type, serializerOptions);
    }

    private (EnforcementPlan Plan, SchemaAdaptationResult AdaptationResult) ResolvePlan(
        SchemaEnforcement requestedMode, JsonNode canonicalSchema, string? effectiveTarget)
    {
        var adaptationResult = _adapter.Adapt(canonicalSchema, new EnforcementPlan
        {
            RequestedMode = requestedMode,
            EffectiveMode = requestedMode
        });
        var plan = _planResolver.Resolve(requestedMode, adaptationResult, effectiveTarget);
        return (plan, adaptationResult);
    }

    private string? ValidateDispatchCapability(EnforcementPlan plan)
    {
        switch (plan.EffectiveMode)
        {
            case SchemaEnforcement.Strict:
            case SchemaEnforcement.JsonMode:
                if (_client.Features.Get<IJsonOutputFeature>() is null)
                    return $"Client does not support IJsonOutputFeature required for {plan.EffectiveMode} mode";
                return null;
            case SchemaEnforcement.Prompt:
                return null;
            default:
                return $"Unsupported effective mode: {plan.EffectiveMode}";
        }
    }

    private static readonly string[] FormatParentKeys = ["text", "output_config"];

    private static string? ValidateExtraParametersConflict(
        ChatCompletionRequest request, EnforcementPlan plan)
    {
        if (plan.EffectiveMode == SchemaEnforcement.Prompt)
            return null;

        if (request.ExtraParameters is not { ValueKind: JsonValueKind.Object } extras)
            return null;

        foreach (var prop in extras.EnumerateObject())
        {
            if (string.Equals(prop.Name, "response_format", StringComparison.OrdinalIgnoreCase))
                return $"ExtraParameters contains 'response_format' which conflicts with {plan.EffectiveMode} enforcement mode; remove the override or use SchemaEnforcement.Prompt";

            var parentConflict = ValidateFormatParentKey(prop, plan);
            if (parentConflict is not null)
                return parentConflict;
        }

        return null;
    }

    private static string? ValidateFormatParentKey(JsonProperty prop, EnforcementPlan plan)
    {
        foreach (var key in FormatParentKeys)
        {
            if (!string.Equals(prop.Name, key, StringComparison.OrdinalIgnoreCase))
                continue;

            if (prop.Value.ValueKind != JsonValueKind.Object)
                return $"ExtraParameters replaces '{key}' with a non-object value which removes the native format during merge; this conflicts with {plan.EffectiveMode} enforcement mode";

            if (HasFormatProperty(prop.Value))
                return $"ExtraParameters contains '{key}.format' which conflicts with {plan.EffectiveMode} enforcement mode; remove the override or use SchemaEnforcement.Prompt";

            return null;
        }

        return null;
    }

    private static bool HasFormatProperty(JsonElement obj) =>
        obj.EnumerateObject().Any(p =>
            string.Equals(p.Name, "format", StringComparison.OrdinalIgnoreCase));

    internal static string? ValidateModelOverride(ChatCompletionRequest request)
    {
        if (request.ExtraParameters is not { ValueKind: JsonValueKind.Object } extras)
            return null;

        foreach (var prop in extras.EnumerateObject())
        {
            if (!string.Equals(prop.Name, "model", StringComparison.OrdinalIgnoreCase))
                continue;

            if (prop.Value.ValueKind == JsonValueKind.String)
            {
                var str = prop.Value.GetString();
                if (string.IsNullOrWhiteSpace(str))
                    return "ExtraParameters.model override is a blank string — JsonDeepMerge would replace the wire model with an invalid value";
                return null;
            }

            return $"ExtraParameters.model override has invalid type {prop.Value.ValueKind} — only non-blank strings are accepted; JsonDeepMerge would replace the wire model with a {prop.Value.ValueKind} value";
        }

        return null;
    }

    internal static string? ExtractEffectiveModel(ChatCompletionRequest request)
    {
        if (request.ExtraParameters is { ValueKind: JsonValueKind.Object } extras)
        {
            foreach (var prop in extras.EnumerateObject())
            {
                if (string.Equals(prop.Name, "model", StringComparison.OrdinalIgnoreCase)
                    && prop.Value.ValueKind == JsonValueKind.String)
                {
                    return prop.Value.GetString();
                }
            }
        }

        return request.Model;
    }

    private static ChatCompletionRequest InjectSchemaInstruction(
        ChatCompletionRequest request,
        SchemaAdaptationResult adaptationResult)
    {
        var instruction = $"Respond with valid JSON conforming to this schema:\n{adaptationResult.AdaptedSchema.ToJsonString()}";
        var messages = new List<LlmMessage>(request.Messages);

        var systemIndex = messages.FindIndex(m => m.Role == LlmRole.System);
        if (systemIndex >= 0)
        {
            var existing = messages[systemIndex];
            var updated = existing with
            {
                Content = existing.Content + "\n\n" + instruction
            };

            if (existing.ContentParts is { Count: > 0 } parts)
            {
                var newParts = new List<MessageContentPart>(parts)
                {
                    new TextContentPart(instruction)
                };
                updated = updated with { ContentParts = newParts.AsReadOnly() };
            }

            messages[systemIndex] = updated;
        }
        else
        {
            messages.Insert(0, new LlmMessage(LlmRole.System, instruction));
        }

        return request with { Messages = messages.AsReadOnly() };
    }

    private async Task<ChatCompletionResponse> DispatchAsync(
        ChatCompletionRequest request,
        EnforcementPlan plan,
        SchemaAdaptationResult adaptationResult,
        string schemaName,
        CancellationToken ct)
    {
        var dispatchRequest = request with { };

        switch (plan.EffectiveMode)
        {
            case SchemaEnforcement.Strict:
            {
                var jsonFeature = _client.Features.Get<IJsonOutputFeature>()!;
                var jsonOptions = new JsonOutputOptions(
                    JsonOutputMode.JsonSchema,
                    SchemaName: schemaName,
                    JsonSchema: adaptationResult.AdaptedSchema.ToJsonString(),
                    Strict: true);
                return await jsonFeature.GetChatCompletionWithJsonOutputAsync(
                    dispatchRequest, jsonOptions, ct).ConfigureAwait(false);
            }
            case SchemaEnforcement.JsonMode:
            {
                var jsonFeature = _client.Features.Get<IJsonOutputFeature>()!;
                var jsonOptions = new JsonOutputOptions(JsonOutputMode.JsonMode);
                dispatchRequest = InjectSchemaInstruction(dispatchRequest, adaptationResult);
                return await jsonFeature.GetChatCompletionWithJsonOutputAsync(
                    dispatchRequest, jsonOptions, ct).ConfigureAwait(false);
            }
            case SchemaEnforcement.Prompt:
            {
                dispatchRequest = InjectSchemaInstruction(dispatchRequest, adaptationResult);
                return await _client.GetChatCompletionAsync(dispatchRequest, ct)
                    .ConfigureAwait(false);
            }
            default:
                throw new InvalidOperationException(
                    $"Cannot dispatch for effective mode: {plan.EffectiveMode}");
        }
    }

    private (AttemptOutcome outcome, string? rawJson, IReadOnlyList<ValidationDiagnostic> diagnostics)
        ClassifyAndParse(ChatCompletionResponse response, EnforcementPlan plan, JsonNode canonicalSchema)
    {
        if (response.Refusal is not null)
            return (AttemptOutcome.Refusal, null, []);

        if (response.IncompleteReason is not null)
            return (AttemptOutcome.IncompleteResponse, response.Content, []);

        if (!response.IsSuccess)
            return (AttemptOutcome.ProviderFailure, null, []);

        var rawJson = response.Content;

        JsonElement parsed;
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            parsed = doc.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            var syntaxDiagnostics = new List<ValidationDiagnostic>
            {
                new("$", ex.Message)
            }.AsReadOnly();
            return (AttemptOutcome.JsonSyntaxError, rawJson, syntaxDiagnostics);
        }

        if (plan.LibraryValidatesSchema)
        {
            var diagnostics = _validator.Validate(parsed, canonicalSchema);
            if (diagnostics.Count > 0)
                return (AttemptOutcome.SchemaMismatch, rawJson, diagnostics);
        }

        return (AttemptOutcome.Success, rawJson, []);
    }

    private static StructuredOutputResult<T> PreflightRejection<T>(
        EnforcementPlan plan,
        IReadOnlyList<ValidationDiagnostic> adaptationIssues)
    {
        var diagnostics = new List<ValidationDiagnostic>(adaptationIssues);
        if (plan.RejectionReason is not null)
            diagnostics.Add(new ValidationDiagnostic("$", plan.RejectionReason));

        var readOnly = diagnostics.Count > 0
            ? diagnostics.AsReadOnly()
            : (IReadOnlyList<ValidationDiagnostic>)[];

        return StructuredOutputResult<T>.Failed(
            AttemptOutcome.ProviderFailure,
            plan.EffectiveMode,
            attempts: [],
            diagnostics: readOnly,
            errorMessage: plan.RejectionReason);
    }

    private static StructuredOutputResult<T> BuildFailure<T>(
        AttemptOutcome outcome,
        EnforcementPlan plan,
        ChatCompletionResponse response,
        string? rawJson,
        IReadOnlyList<ValidationDiagnostic> diagnostics)
    {
        var attempt = BuildAttempt(outcome, plan, response, rawJson, diagnostics);

        return StructuredOutputResult<T>.Failed(
            outcome,
            plan.EffectiveMode,
            attempts: [attempt],
            diagnostics: diagnostics,
            errorMessage: response.ErrorMessage,
            refusal: response.Refusal);
    }

    private static StructuredOutputResult<T> Bind<T>(
        ChatCompletionResponse response,
        EnforcementPlan plan,
        string rawJson,
        JsonSerializerOptions serializerOptions)
    {
        try
        {
            var value = JsonSerializer.Deserialize<T>(rawJson, serializerOptions);
            var attempt = BuildAttempt(AttemptOutcome.Success, plan, response, rawJson, []);
            return StructuredOutputResult<T>.Successful(value!, plan.EffectiveMode, attempt);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            var outcome = ex is NotSupportedException
                ? ClassifyNotSupported(typeof(T), rawJson, serializerOptions)
                : AttemptOutcome.BindingFailure;
            var diagnostics = new List<ValidationDiagnostic>
            {
                new("$", ex.Message)
            }.AsReadOnly();
            var attempt = BuildAttempt(outcome, plan, response, rawJson, diagnostics);
            return StructuredOutputResult<T>.Failed(
                outcome,
                plan.EffectiveMode,
                attempts: [attempt],
                diagnostics: diagnostics,
                errorMessage: ex.Message);
        }
    }

    private static StructuredOutputResult<object> BindRuntime(
        ChatCompletionResponse response,
        EnforcementPlan plan,
        string rawJson,
        Type targetType,
        JsonSerializerOptions serializerOptions)
    {
        try
        {
            var value = JsonSerializer.Deserialize(rawJson, targetType, serializerOptions);
            var attempt = BuildAttempt(AttemptOutcome.Success, plan, response, rawJson, []);
            return StructuredOutputResult<object>.Successful(value!, plan.EffectiveMode, attempt);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            var outcome = ex is NotSupportedException
                ? ClassifyNotSupported(targetType, rawJson, serializerOptions)
                : AttemptOutcome.BindingFailure;
            var diagnostics = new List<ValidationDiagnostic>
            {
                new("$", ex.Message)
            }.AsReadOnly();
            var attempt = BuildAttempt(outcome, plan, response, rawJson, diagnostics);
            return StructuredOutputResult<object>.Failed(
                outcome,
                plan.EffectiveMode,
                attempts: [attempt],
                diagnostics: diagnostics,
                errorMessage: ex.Message);
        }
    }

    private static AttemptOutcome ClassifyNotSupported(
        Type targetType, string rawJson, JsonSerializerOptions options)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            if (ContainsMissingDiscriminator(targetType, doc.RootElement, options))
                return AttemptOutcome.BindingFailure;
        }
        catch
        {
            // JSON parse failure or unresolvable type — fall through
        }

        return AttemptOutcome.ConfigurationFailure;
    }

    private static bool ContainsMissingDiscriminator(
        Type type, JsonElement json, JsonSerializerOptions options,
        HashSet<Type>? resolvedAtNode = null)
    {
        var typeInfo = ResolveTypeInfo(type, options);
        if (typeInfo is null)
            return false;

        if (typeInfo.PolymorphismOptions is { DerivedTypes.Count: > 0 } poly
            && (resolvedAtNode is null || !resolvedAtNode.Contains(type)))
            return CheckPolymorphicValue(type, poly, json, options, resolvedAtNode);

        return json.ValueKind switch
        {
            JsonValueKind.Object => CheckObjectMembers(typeInfo, type, json, options),
            JsonValueKind.Array => CheckArrayElements(type, json, options),
            _ => false
        };
    }

    private static bool CheckPolymorphicValue(
        Type baseType, JsonPolymorphismOptions poly, JsonElement json,
        JsonSerializerOptions options, HashSet<Type>? resolvedAtNode)
    {
        if (json.ValueKind != JsonValueKind.Object)
            return false;

        if (!json.TryGetProperty(poly.TypeDiscriminatorPropertyName, out var discValue))
            return true;

        var derivedType = ResolveDerivedType(poly, discValue);
        if (derivedType is null)
            return false;

        resolvedAtNode ??= [];
        resolvedAtNode.Add(baseType);

        return ContainsMissingDiscriminator(derivedType, json, options, resolvedAtNode);
    }

    private static Type? ResolveDerivedType(
        JsonPolymorphismOptions poly, JsonElement discriminator)
    {
        return poly.DerivedTypes
            .Where(d => MatchesDiscriminator(d.TypeDiscriminator, discriminator))
            .Select(d => d.DerivedType)
            .FirstOrDefault();
    }

    private static bool MatchesDiscriminator(object? typeDiscriminator, JsonElement value)
    {
        return typeDiscriminator switch
        {
            string s => value.ValueKind == JsonValueKind.String && value.GetString() == s,
            int i => value.ValueKind == JsonValueKind.Number
                     && value.TryGetInt32(out var v) && v == i,
            _ => false
        };
    }

    private static bool CheckObjectMembers(
        JsonTypeInfo typeInfo, Type type, JsonElement json, JsonSerializerOptions options)
    {
        if (typeInfo.Kind == JsonTypeInfoKind.Dictionary)
            return CheckDictionaryValues(type, json, options);

        return CheckObjectProperties(typeInfo, json, options);
    }

    private static bool CheckObjectProperties(
        JsonTypeInfo typeInfo, JsonElement json, JsonSerializerOptions options)
    {
        return typeInfo.Properties.Any(prop =>
            FindJsonPropertyValue(json, prop.Name, options) is { } val
            && ContainsMissingDiscriminator(prop.PropertyType, val, options));
    }

    private static JsonElement? FindJsonPropertyValue(
        JsonElement json, string name, JsonSerializerOptions options)
    {
        if (!options.PropertyNameCaseInsensitive)
            return json.TryGetProperty(name, out var val) ? val : (JsonElement?)null;

        return json.EnumerateObject()
            .Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(p => (JsonElement?)p.Value)
            .FirstOrDefault();
    }

    private static bool CheckDictionaryValues(
        Type dictionaryType, JsonElement json, JsonSerializerOptions options)
    {
        var valueType = GetDictionaryValueType(dictionaryType);
        return valueType is not null
            && json.EnumerateObject().Any(p =>
                ContainsMissingDiscriminator(valueType, p.Value, options));
    }

    private static bool CheckArrayElements(
        Type collectionType, JsonElement json, JsonSerializerOptions options)
    {
        var elementType = GetCollectionElementType(collectionType);
        return elementType is not null
            && json.EnumerateArray().Any(e =>
                ContainsMissingDiscriminator(elementType, e, options));
    }

    private static JsonTypeInfo? ResolveTypeInfo(Type type, JsonSerializerOptions options)
    {
        try { return options.GetTypeInfo(type); }
        catch { return null; }
    }

    private static Type? GetCollectionElementType(Type type)
    {
        if (type == typeof(string))
            return null;

        if (type.IsArray)
            return type.GetElementType();

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            return type.GetGenericArguments()[0];

        var enumerable = Array.Find(
            type.GetInterfaces(),
            i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));

        return enumerable?.GetGenericArguments()[0];
    }

    private static Type? GetDictionaryValueType(Type type)
    {
        if (type.IsGenericType)
        {
            var def = type.GetGenericTypeDefinition();
            if (def == typeof(Dictionary<,>) || def == typeof(IDictionary<,>)
                || def == typeof(IReadOnlyDictionary<,>))
                return type.GetGenericArguments()[1];
        }

        var dictInterface = Array.Find(
            type.GetInterfaces(),
            i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDictionary<,>));

        return dictInterface?.GetGenericArguments()[1];
    }

    private static StructuredOutputAttempt BuildAttempt(
        AttemptOutcome outcome,
        EnforcementPlan plan,
        ChatCompletionResponse response,
        string? rawJson,
        IReadOnlyList<ValidationDiagnostic> diagnostics) =>
        new()
        {
            Outcome = outcome,
            EffectiveMode = plan.EffectiveMode,
            RawJson = rawJson,
            Diagnostics = diagnostics,
            SourceResponse = response,
            PromptTokens = response.PromptTokens,
            CompletionTokens = response.CompletionTokens
        };

    private static readonly Regex InvalidSchemaNameChars =
        new(@"[^A-Za-z0-9_\-]", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    internal static string NormalizeSchemaName(string derivedName)
    {
        var normalized = InvalidSchemaNameChars.Replace(derivedName, "_");
        if (normalized.Length > 64)
            normalized = normalized[..64];
        if (normalized.Length == 0)
            normalized = "Schema";
        return normalized;
    }
}
