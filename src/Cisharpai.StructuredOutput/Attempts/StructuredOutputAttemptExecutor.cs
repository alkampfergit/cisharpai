using System.Text.Json;
using System.Text.Json.Nodes;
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
        var canonicalSchema = GenerateSchema(typeof(T), options);
        var plan = ResolvePlan(options.Enforcement, canonicalSchema);

        if (!plan.IsSupported)
            return PreflightRejection<T>(plan);

        ct.ThrowIfCancellationRequested();

        var response = await DispatchAsync(request, ct).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();

        var (outcome, rawJson, diagnostics) = ClassifyAndParse(response, plan, canonicalSchema);

        if (outcome != AttemptOutcome.Success)
            return BuildFailure<T>(outcome, plan, response, rawJson, diagnostics);

        return Bind<T>(response, plan, rawJson!, options.SerializerOptions);
    }

    public async Task<StructuredOutputResult<object>> ExecuteAsync(
        ChatCompletionRequest request,
        Type targetType,
        StructuredOutputOptions options,
        CancellationToken ct = default)
    {
        var canonicalSchema = GenerateSchema(targetType, options);
        var plan = ResolvePlan(options.Enforcement, canonicalSchema);

        if (!plan.IsSupported)
            return PreflightRejection<object>(plan);

        ct.ThrowIfCancellationRequested();

        var response = await DispatchAsync(request, ct).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();

        var (outcome, rawJson, diagnostics) = ClassifyAndParse(response, plan, canonicalSchema);

        if (outcome != AttemptOutcome.Success)
            return BuildFailure<object>(outcome, plan, response, rawJson, diagnostics);

        return BindRuntime(response, plan, rawJson!, targetType, options.SerializerOptions);
    }

    public async Task<StructuredOutputResult<JsonElement>> ExecuteAsync(
        ChatCompletionRequest request,
        JsonNode explicitSchema,
        StructuredOutputOptions options,
        CancellationToken ct = default)
    {
        var plan = ResolvePlan(options.Enforcement, explicitSchema);
        plan = plan with { LibraryDeserializes = false };

        if (!plan.IsSupported)
            return PreflightRejection<JsonElement>(plan);

        ct.ThrowIfCancellationRequested();

        var response = await DispatchAsync(request, ct).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();

        var (outcome, rawJson, diagnostics) = ClassifyAndParse(response, plan, explicitSchema);

        if (outcome != AttemptOutcome.Success)
            return BuildFailure<JsonElement>(outcome, plan, response, rawJson, diagnostics);

        var attempt = BuildAttempt(AttemptOutcome.Success, plan, response, rawJson, diagnostics);
        using var doc = JsonDocument.Parse(rawJson!);
        return StructuredOutputResult<JsonElement>.Successful(
            doc.RootElement.Clone(),
            plan.EffectiveMode,
            attempt);
    }

    private JsonNode GenerateSchema(Type type, StructuredOutputOptions options)
    {
        if (options.ExplicitSchema is not null)
            return JsonNode.Parse(options.ExplicitSchema)!;

        return _generator.GenerateSchema(type, options.SerializerOptions);
    }

    private EnforcementPlan ResolvePlan(SchemaEnforcement requestedMode, JsonNode canonicalSchema)
    {
        var adaptationResult = _adapter.Adapt(canonicalSchema, new EnforcementPlan
        {
            RequestedMode = requestedMode,
            EffectiveMode = requestedMode
        });
        return _planResolver.Resolve(requestedMode, adaptationResult);
    }

    private async Task<ChatCompletionResponse> DispatchAsync(
        ChatCompletionRequest request,
        CancellationToken ct)
    {
        var dispatchRequest = request with { };
        return await _client.GetChatCompletionAsync(dispatchRequest, ct).ConfigureAwait(false);
    }

    private (AttemptOutcome outcome, string? rawJson, IReadOnlyList<ValidationDiagnostic> diagnostics)
        ClassifyAndParse(ChatCompletionResponse response, EnforcementPlan plan, JsonNode canonicalSchema)
    {
        if (!response.IsSuccess)
            return (AttemptOutcome.ProviderFailure, null, []);

        if (response.Refusal is not null)
            return (AttemptOutcome.Refusal, null, []);

        if (response.IncompleteReason is not null)
            return (AttemptOutcome.IncompleteResponse, response.Content, []);

        var rawJson = response.Content;

        JsonElement parsed;
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            parsed = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return (AttemptOutcome.JsonSyntaxError, rawJson, []);
        }

        if (plan.LibraryValidatesSchema)
        {
            var diagnostics = _validator.Validate(parsed, canonicalSchema);
            if (diagnostics.Count > 0)
                return (AttemptOutcome.SchemaMismatch, rawJson, diagnostics);
        }

        return (AttemptOutcome.Success, rawJson, []);
    }

    private static StructuredOutputResult<T> PreflightRejection<T>(EnforcementPlan plan)
    {
        var diagnostics = plan.RejectionReason is not null
            ? new List<ValidationDiagnostic>
            {
                new("$", plan.RejectionReason)
            }.AsReadOnly()
            : (IReadOnlyList<ValidationDiagnostic>)[];

        return StructuredOutputResult<T>.Failed(
            AttemptOutcome.ProviderFailure,
            plan.EffectiveMode,
            attempts: [],
            diagnostics: diagnostics,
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
        JsonSerializerOptions? serializerOptions)
    {
        try
        {
            var value = JsonSerializer.Deserialize<T>(rawJson, serializerOptions ?? JsonSerializerOptions.Default);
            var attempt = BuildAttempt(AttemptOutcome.Success, plan, response, rawJson, []);
            return StructuredOutputResult<T>.Successful(value!, plan.EffectiveMode, attempt);
        }
        catch (JsonException ex)
        {
            var diagnostics = new List<ValidationDiagnostic>
            {
                new("$", ex.Message)
            }.AsReadOnly();
            var attempt = BuildAttempt(AttemptOutcome.BindingFailure, plan, response, rawJson, diagnostics);
            return StructuredOutputResult<T>.Failed(
                AttemptOutcome.BindingFailure,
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
        JsonSerializerOptions? serializerOptions)
    {
        try
        {
            var value = JsonSerializer.Deserialize(rawJson, targetType, serializerOptions ?? JsonSerializerOptions.Default);
            var attempt = BuildAttempt(AttemptOutcome.Success, plan, response, rawJson, []);
            return StructuredOutputResult<object>.Successful(value!, plan.EffectiveMode, attempt);
        }
        catch (JsonException ex)
        {
            var diagnostics = new List<ValidationDiagnostic>
            {
                new("$", ex.Message)
            }.AsReadOnly();
            var attempt = BuildAttempt(AttemptOutcome.BindingFailure, plan, response, rawJson, diagnostics);
            return StructuredOutputResult<object>.Failed(
                AttemptOutcome.BindingFailure,
                plan.EffectiveMode,
                attempts: [attempt],
                diagnostics: diagnostics,
                errorMessage: ex.Message);
        }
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
}
