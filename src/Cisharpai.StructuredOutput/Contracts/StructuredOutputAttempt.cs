using Cisharpai.Models;

namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// The result of a single structured-output attempt: one provider call
/// followed by parsing, validation and binding. Immutable and safe to
/// accumulate across correction rounds.
/// </summary>
public sealed record StructuredOutputAttempt
{
    /// <summary>What happened in this attempt.</summary>
    public required AttemptOutcome Outcome { get; init; }

    /// <summary>
    /// The enforcement mode that was actually applied for this attempt.
    /// May differ from the requested mode when Auto resolves or a
    /// provider downgrades.
    /// </summary>
    public required SchemaEnforcement EffectiveMode { get; init; }

    /// <summary>
    /// The raw JSON body extracted from the provider response.
    /// Null when the provider returned an error before producing a body.
    /// </summary>
    public string? RawJson { get; init; }

    /// <summary>
    /// Validation findings for this attempt. Empty on success or when
    /// the response never reached the validation stage. The collection
    /// is snapshotted at construction; later mutations of the source
    /// do not alter the recorded diagnostics.
    /// </summary>
    public IReadOnlyList<ValidationDiagnostic> Diagnostics
    {
        get => _diagnostics;
        init => _diagnostics = value.Count == 0
            ? []
            : new List<ValidationDiagnostic>(value).AsReadOnly();
    }

    private readonly IReadOnlyList<ValidationDiagnostic> _diagnostics = [];

    /// <summary>
    /// True when the binding failure is caused by the target type itself
    /// (abstract, interface, unsupported construct) rather than by the
    /// model's output. Configuration errors are not correctable.
    /// </summary>
    public bool IsConfigurationError { get; init; }

    /// <summary>
    /// The original chat-completion response from the provider, preserved
    /// for diagnostics, usage accounting and raw payload inspection.
    /// Null only when the attempt was blocked at preflight.
    /// </summary>
    public ChatCompletionResponse? SourceResponse { get; init; }

    /// <summary>Prompt tokens consumed by this attempt.</summary>
    public int PromptTokens { get; init; }

    /// <summary>Completion tokens consumed by this attempt.</summary>
    public int CompletionTokens { get; init; }
}
