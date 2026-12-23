using System.Text.Json;

namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// Immutable options for a structured-output request. The same instance
/// can be shared across calls without side effects.
/// </summary>
public sealed record StructuredOutputOptions
{
    /// <summary>
    /// How the caller wants the model's output enforced.
    /// Defaults to <see cref="SchemaEnforcement.Strict"/>.
    /// </summary>
    public SchemaEnforcement Enforcement { get; init; } = SchemaEnforcement.Strict;

    /// <summary>
    /// Maximum number of correction attempts after the first call.
    /// Zero means exactly one client call with no retries.
    /// Negative values are rejected before dispatch.
    /// </summary>
    public int MaxCorrectionAttempts { get; init; }

    /// <summary>
    /// Name for the schema, used by providers that cache schemas by name
    /// (e.g. OpenAI Structured Outputs). When null, a name is derived
    /// from the target type.
    /// </summary>
    public string? SchemaName { get; init; }

    /// <summary>
    /// Serializer options used for both schema generation and
    /// deserialization. The same instance identity guarantees the
    /// schema matches the binding. When null, <see cref="JsonSerializerOptions.Default"/>
    /// is used.
    /// </summary>
    public JsonSerializerOptions? SerializerOptions { get; init; }

    /// <summary>
    /// An explicit JSON Schema string. When set, schema generation from
    /// the CLR type is skipped and this schema is used directly.
    /// The result is a validated <see cref="System.Text.Json.JsonElement"/>
    /// unless a CLR type is also supplied for binding.
    /// </summary>
    public string? ExplicitSchema { get; init; }
}
