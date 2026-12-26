using System.Collections.ObjectModel;
using Cisharpai.Models;
using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.StructuredOutput.Correction;

/// <summary>
/// Wraps a single-attempt executor in a bounded correction loop.
/// On correctable failure, appends diagnostic feedback and retries
/// up to <see cref="StructuredOutputOptions.MaxCorrectionAttempts"/> times.
/// </summary>
public static class CorrectionOrchestrator
{
    public static Task<StructuredOutputResult<T>> ExecuteAsync<T>(
        ChatCompletionRequest request,
        StructuredOutputOptions options,
        Func<ChatCompletionRequest, StructuredOutputOptions, CancellationToken, Task<StructuredOutputResult<T>>> executeSingleAttempt,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(executeSingleAttempt);

        if (options.MaxCorrectionAttempts < 0)
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.MaxCorrectionAttempts,
                "MaxCorrectionAttempts must not be negative.");

        return ExecuteCoreAsync(request, options, executeSingleAttempt, ct);
    }

    private static async Task<StructuredOutputResult<T>> ExecuteCoreAsync<T>(
        ChatCompletionRequest request,
        StructuredOutputOptions options,
        Func<ChatCompletionRequest, StructuredOutputOptions, CancellationToken, Task<StructuredOutputResult<T>>> executeSingleAttempt,
        CancellationToken ct)
    {
        var remainingCorrections = options.MaxCorrectionAttempts;
        var allAttempts = new List<StructuredOutputAttempt>();
        var currentRequest = request;

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            var result = await executeSingleAttempt(currentRequest, options, ct)
                .ConfigureAwait(false);

            foreach (var attempt in result.Attempts)
                allAttempts.Add(attempt);

            if (result.IsSuccess)
            {
                return StructuredOutputResult<T>.Successful(
                    result.Value!,
                    result.EffectiveMode,
                    allAttempts);
            }

            if (ErrorPrecedence.IsTerminal(result.Outcome))
            {
                return StructuredOutputResult<T>.Failed(
                    result.Outcome,
                    result.EffectiveMode,
                    allAttempts,
                    diagnostics: result.Diagnostics,
                    errorMessage: result.ErrorMessage,
                    refusal: result.Refusal);
            }

            var isConfigError = result.Attempts.Count > 0
                && result.Attempts[^1].IsConfigurationError;

            if (!ErrorPrecedence.IsCorrectable(result.Outcome) || isConfigError || remainingCorrections <= 0)
            {
                return StructuredOutputResult<T>.Failed(
                    result.Outcome,
                    result.EffectiveMode,
                    allAttempts,
                    diagnostics: result.Diagnostics,
                    errorMessage: result.ErrorMessage);
            }

            remainingCorrections--;
            currentRequest = BuildCorrectionRequest(request, allAttempts);
        }
    }

    private static ChatCompletionRequest BuildCorrectionRequest(
        ChatCompletionRequest originalRequest,
        List<StructuredOutputAttempt> failedAttempts)
    {
        var messages = new List<LlmMessage>(originalRequest.Messages);

        foreach (var attempt in failedAttempts)
        {
            if (attempt.Outcome == AttemptOutcome.Success)
                continue;

            if (!string.IsNullOrWhiteSpace(attempt.RawJson))
                messages.Add(new LlmMessage(LlmRole.Assistant, attempt.RawJson));

            messages.Add(new LlmMessage(LlmRole.User, FormatFeedback(attempt)));
        }

        return originalRequest with { Messages = new ReadOnlyCollection<LlmMessage>(messages) };
    }

    private static string FormatFeedback(StructuredOutputAttempt attempt)
    {
        if (attempt.Diagnostics.Count == 0)
        {
            return attempt.Outcome switch
            {
                AttemptOutcome.JsonSyntaxError =>
                    "The previous response was not valid JSON. Please respond with valid JSON.",
                AttemptOutcome.SchemaMismatch =>
                    "The previous response did not conform to the required schema. Please correct it.",
                AttemptOutcome.BindingFailure =>
                    "The previous response could not be deserialized. Please correct the JSON structure.",
                _ =>
                    "The previous response was invalid. Please try again."
            };
        }

        var capacity = 1 + attempt.Diagnostics.Count + 1;
        var lines = new List<string>(capacity) { "The previous response has validation errors:" };

        foreach (var d in attempt.Diagnostics)
            lines.Add($"- {d.InstancePath}: {d.Message}");

        lines.Add("Please correct these issues and respond with valid JSON.");
        return string.Join("\n", lines);
    }
}
