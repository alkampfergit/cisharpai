using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// The final result of a structured-output request, including all
/// attempts and accumulated diagnostics. Immutable.
/// </summary>
/// <typeparam name="T">The target CLR type for deserialization.</typeparam>
public sealed record StructuredOutputResult<T>
{
    /// <summary>Whether the request produced a valid, bound value.</summary>
    public required bool IsSuccess { get; init; }

    /// <summary>
    /// The deserialized value. Non-null when <see cref="IsSuccess"/> is true.
    /// </summary>
    public T? Value { get; init; }

    /// <summary>The outcome of the final attempt.</summary>
    public required AttemptOutcome Outcome { get; init; }

    /// <summary>
    /// The enforcement mode that was actually applied.
    /// </summary>
    public required SchemaEnforcement EffectiveMode { get; init; }

    /// <summary>
    /// Validation diagnostics from the final attempt. Empty on success.
    /// The collection is snapshotted at construction; later mutations of
    /// the source do not alter the recorded diagnostics.
    /// </summary>
    public IReadOnlyList<ValidationDiagnostic> Diagnostics
    {
        get => _diagnostics;
        init => _diagnostics = Snapshot(value);
    }

    private readonly IReadOnlyList<ValidationDiagnostic> _diagnostics = [];

    /// <summary>
    /// All attempts made, in order. At least one entry is always present.
    /// The collection is snapshotted at construction; later mutations of
    /// the source do not alter the recorded attempts.
    /// </summary>
    public IReadOnlyList<StructuredOutputAttempt> Attempts
    {
        get => _attempts;
        init => _attempts = Snapshot(value);
    }

    private readonly IReadOnlyList<StructuredOutputAttempt> _attempts = [];

    /// <summary>Total prompt tokens across all attempts.</summary>
    public int PromptTokens { get; init; }

    /// <summary>Total completion tokens across all attempts.</summary>
    public int CompletionTokens { get; init; }

    /// <summary>
    /// The raw JSON response body from the final attempt.
    /// Null when the provider returned no body.
    /// </summary>
    public string? RawResponseJson { get; init; }

    /// <summary>
    /// Human-readable error message when <see cref="IsSuccess"/> is false.
    /// </summary>
    public string? ErrorMessage { get; init; }

    /// <summary>
    /// The model's refusal reason when <see cref="Outcome"/> is
    /// <see cref="AttemptOutcome.Refusal"/>.
    /// </summary>
    public string? Refusal { get; init; }

    /// <summary>
    /// Creates a successful result from a single attempt.
    /// </summary>
    [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
        Justification = "Factory methods on result types follow existing ChatCompletionResponse.Error pattern")]
    public static StructuredOutputResult<T> Successful(
        T value,
        SchemaEnforcement effectiveMode,
        StructuredOutputAttempt attempt)
    {
        return new StructuredOutputResult<T>
        {
            IsSuccess = true,
            Value = value,
            Outcome = AttemptOutcome.Success,
            EffectiveMode = effectiveMode,
            Attempts = [attempt],
            PromptTokens = attempt.PromptTokens,
            CompletionTokens = attempt.CompletionTokens,
            RawResponseJson = attempt.RawJson
        };
    }

    /// <summary>
    /// Creates a successful result after multiple attempts (correction).
    /// </summary>
    [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
        Justification = "Factory methods on result types follow existing ChatCompletionResponse.Error pattern")]
    public static StructuredOutputResult<T> Successful(
        T value,
        SchemaEnforcement effectiveMode,
        IReadOnlyList<StructuredOutputAttempt> attempts)
    {
        var snapshot = Snapshot(attempts);
        var totalPrompt = 0;
        var totalCompletion = 0;
        foreach (var a in snapshot)
        {
            totalPrompt += a.PromptTokens;
            totalCompletion += a.CompletionTokens;
        }

        return new StructuredOutputResult<T>
        {
            IsSuccess = true,
            Value = value,
            Outcome = AttemptOutcome.Success,
            EffectiveMode = effectiveMode,
            Attempts = snapshot,
            PromptTokens = totalPrompt,
            CompletionTokens = totalCompletion,
            RawResponseJson = snapshot[^1].RawJson
        };
    }

    /// <summary>
    /// Creates a failed result. When <paramref name="diagnostics"/> is null
    /// and there are attempts, diagnostics are inherited from the final attempt.
    /// </summary>
    [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
        Justification = "Factory methods on result types follow existing ChatCompletionResponse.Error pattern")]
    public static StructuredOutputResult<T> Failed(
        AttemptOutcome outcome,
        SchemaEnforcement effectiveMode,
        IReadOnlyList<StructuredOutputAttempt> attempts,
        IReadOnlyList<ValidationDiagnostic>? diagnostics = null,
        string? errorMessage = null,
        string? refusal = null)
    {
        var snapshotAttempts = Snapshot(attempts);
        var totalPrompt = 0;
        var totalCompletion = 0;
        foreach (var a in snapshotAttempts)
        {
            totalPrompt += a.PromptTokens;
            totalCompletion += a.CompletionTokens;
        }

        IReadOnlyList<ValidationDiagnostic> effectiveDiagnostics;
        if (diagnostics is not null)
            effectiveDiagnostics = Snapshot(diagnostics);
        else if (snapshotAttempts.Count > 0)
            effectiveDiagnostics = snapshotAttempts[^1].Diagnostics;
        else
            effectiveDiagnostics = [];

        return new StructuredOutputResult<T>
        {
            IsSuccess = false,
            Outcome = outcome,
            EffectiveMode = effectiveMode,
            Diagnostics = effectiveDiagnostics,
            Attempts = snapshotAttempts,
            PromptTokens = totalPrompt,
            CompletionTokens = totalCompletion,
            RawResponseJson = snapshotAttempts.Count > 0 ? snapshotAttempts[^1].RawJson : null,
            ErrorMessage = errorMessage,
            Refusal = refusal
        };
    }

    private static IReadOnlyList<TItem> Snapshot<TItem>(IReadOnlyList<TItem> source)
    {
        if (source.Count == 0)
            return [];
        if (source is ReadOnlyCollection<TItem>)
            return source;
        return new List<TItem>(source).AsReadOnly();
    }
}
