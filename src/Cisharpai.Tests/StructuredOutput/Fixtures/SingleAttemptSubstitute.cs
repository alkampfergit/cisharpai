using Cisharpai.Models;
using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.Tests.StructuredOutput.Fixtures;

/// <summary>
/// A scriptable test double that returns pre-configured attempt outcomes.
/// Each downstream workstream owner can write isolated tests by scripting
/// the exact sequence of responses without referencing another branch or
/// a live provider.
/// </summary>
public sealed class SingleAttemptSubstitute
{
    private readonly Queue<ScriptedOutcome> _outcomes = new();

    /// <summary>
    /// Script a successful attempt that returns valid JSON.
    /// </summary>
    public SingleAttemptSubstitute ReturnsSuccess(
        string rawJson,
        SchemaEnforcement effectiveMode = SchemaEnforcement.Strict,
        int promptTokens = 10,
        int completionTokens = 20)
    {
        _outcomes.Enqueue(new ScriptedOutcome(
            new StructuredOutputAttempt
            {
                Outcome = AttemptOutcome.Success,
                EffectiveMode = effectiveMode,
                RawJson = rawJson,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                SourceResponse = new ChatCompletionResponse(
                    Content: rawJson,
                    Model: "test-model",
                    PromptTokens: promptTokens,
                    CompletionTokens: completionTokens,
                    IsSuccess: true)
            }));
        return this;
    }

    /// <summary>
    /// Script a failed attempt with specific diagnostics.
    /// </summary>
    public SingleAttemptSubstitute ReturnsFailure(
        AttemptOutcome outcome,
        string? rawJson = null,
        IReadOnlyList<ValidationDiagnostic>? diagnostics = null,
        SchemaEnforcement effectiveMode = SchemaEnforcement.Strict,
        string? errorMessage = null,
        string? refusal = null,
        bool isConfigurationError = false,
        int promptTokens = 10,
        int completionTokens = 20)
    {
        var sourceResponse = outcome == AttemptOutcome.ProviderFailure
            ? ChatCompletionResponse.Error(errorMessage ?? "Provider error")
            : new ChatCompletionResponse(
                Content: rawJson ?? string.Empty,
                Model: "test-model",
                PromptTokens: promptTokens,
                CompletionTokens: completionTokens,
                IsSuccess: true,
                ErrorMessage: errorMessage,
                Refusal: refusal);

        _outcomes.Enqueue(new ScriptedOutcome(
            new StructuredOutputAttempt
            {
                Outcome = outcome,
                EffectiveMode = effectiveMode,
                RawJson = rawJson,
                Diagnostics = diagnostics ?? [],
                IsConfigurationError = isConfigurationError,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                SourceResponse = sourceResponse
            }));
        return this;
    }

    /// <summary>
    /// Script a provider refusal.
    /// </summary>
    public SingleAttemptSubstitute ReturnsRefusal(
        string refusalReason = "I cannot generate this content.",
        SchemaEnforcement effectiveMode = SchemaEnforcement.Strict)
    {
        return ReturnsFailure(
            AttemptOutcome.Refusal,
            refusal: refusalReason,
            effectiveMode: effectiveMode,
            promptTokens: 10,
            completionTokens: 5);
    }

    /// <summary>
    /// Execute the next scripted attempt.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// No more scripted outcomes available.
    /// </exception>
    public StructuredOutputAttempt Execute()
    {
        if (!_outcomes.TryDequeue(out var scripted))
            throw new InvalidOperationException(
                "SingleAttemptSubstitute has no more scripted outcomes. " +
                "Script additional outcomes before calling Execute().");

        return scripted.Attempt;
    }

    /// <summary>Number of scripted outcomes remaining.</summary>
    public int Remaining => _outcomes.Count;

    private sealed record ScriptedOutcome(StructuredOutputAttempt Attempt);
}
