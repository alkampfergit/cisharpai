namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// What happened in a single structured-output attempt.
/// Values are ordered by error precedence: a higher-priority outcome
/// takes precedence when multiple issues exist in the same attempt.
/// </summary>
public enum AttemptOutcome
{
    /// <summary>
    /// Valid JSON matching the schema, successfully bound to the target type.
    /// </summary>
    Success = 0,

    /// <summary>
    /// The provider returned an error (network, auth, rate limit, etc.).
    /// Highest error priority — no response body to inspect.
    /// </summary>
    ProviderFailure = 1,

    /// <summary>
    /// The model refused to produce output for safety reasons.
    /// Correction cannot override a safety refusal.
    /// </summary>
    Refusal = 2,

    /// <summary>
    /// The response was truncated (finish_reason != stop).
    /// The body may be partial and cannot be reliably parsed.
    /// </summary>
    IncompleteResponse = 3,

    /// <summary>
    /// The response body is not valid JSON.
    /// </summary>
    JsonSyntaxError = 4,

    /// <summary>
    /// Valid JSON but it does not conform to the declared schema.
    /// </summary>
    SchemaMismatch = 5,

    /// <summary>
    /// Valid JSON that passes schema checks but cannot be deserialized
    /// to the target CLR type (model-output error, correctable).
    /// </summary>
    BindingFailure = 6,

    /// <summary>
    /// The target type itself is unsupported for deserialization
    /// (abstract, interface, unsupported construct). Terminal — the model
    /// cannot fix a caller configuration issue.
    /// </summary>
    ConfigurationFailure = 7
}
