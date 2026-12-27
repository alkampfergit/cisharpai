namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// Defines the precedence order for structured-output errors.
/// When multiple issues exist in the same response, the highest-priority
/// outcome is reported. Terminal outcomes (provider failure, refusal,
/// incomplete response, configuration failure) take precedence over
/// correctable parsing/binding errors.
/// </summary>
public static class ErrorPrecedence
{
    private static readonly AttemptOutcome[] Order =
    [
        AttemptOutcome.ProviderFailure,
        AttemptOutcome.Refusal,
        AttemptOutcome.IncompleteResponse,
        AttemptOutcome.ConfigurationFailure,
        AttemptOutcome.JsonSyntaxError,
        AttemptOutcome.SchemaMismatch,
        AttemptOutcome.BindingFailure
    ];

    private static readonly IReadOnlyList<AttemptOutcome> ReadOnlyOrder =
        Array.AsReadOnly(Order);

    /// <summary>
    /// Returns the higher-priority outcome of the two.
    /// <see cref="AttemptOutcome.Success"/> has the lowest priority.
    /// </summary>
    public static AttemptOutcome Higher(AttemptOutcome a, AttemptOutcome b)
    {
        if (a == AttemptOutcome.Success) return b;
        if (b == AttemptOutcome.Success) return a;
        return PriorityOf(a) <= PriorityOf(b) ? a : b;
    }

    /// <summary>
    /// Whether the outcome is terminal: correction cannot recover from it.
    /// </summary>
    public static bool IsTerminal(AttemptOutcome outcome) =>
        outcome is AttemptOutcome.ProviderFailure
            or AttemptOutcome.Refusal
            or AttemptOutcome.IncompleteResponse
            or AttemptOutcome.ConfigurationFailure;

    /// <summary>
    /// Whether the outcome is correctable by re-prompting the model
    /// with validation feedback.
    /// </summary>
    public static bool IsCorrectable(AttemptOutcome outcome) =>
        outcome is AttemptOutcome.JsonSyntaxError
            or AttemptOutcome.SchemaMismatch
            or AttemptOutcome.BindingFailure;

    /// <summary>
    /// Returns the precedence order: lower index means higher priority.
    /// </summary>
    public static IReadOnlyList<AttemptOutcome> GetPrecedenceOrder() => ReadOnlyOrder;

    private static int PriorityOf(AttemptOutcome outcome) =>
        Array.IndexOf(Order, outcome) is var idx and >= 0 ? idx : int.MaxValue;
}
