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
    public static async Task<StructuredOutputResult<T>> ExecuteAsync<T>(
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

        var maxCalls = 1 + options.MaxCorrectionAttempts;
        var allAttempts = new List<StructuredOutputAttempt>();
        var currentRequest = request;

        for (var callIndex = 0; callIndex < maxCalls; callIndex++)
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
                    errorMessage: result.ErrorMessage,
                    refusal: result.Refusal);
            }

            if (!ErrorPrecedence.IsCorrectable(result.Outcome) || callIndex == maxCalls - 1)
            {
                return StructuredOutputResult<T>.Failed(
                    result.Outcome,
                    result.EffectiveMode,
                    allAttempts,
                    errorMessage: result.ErrorMessage);
            }

            currentRequest = BuildCorrectionRequest(request, allAttempts);
        }

        throw new InvalidOperationException("Correction loop exceeded expected bounds.");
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

            if (attempt.RawJson is not null)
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
