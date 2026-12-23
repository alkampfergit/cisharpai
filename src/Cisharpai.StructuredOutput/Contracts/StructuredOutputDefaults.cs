namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// Central configuration point for the structured-output pipeline.
/// The integration owner wires the concrete implementations here
/// once during application startup. Downstream components resolve
/// their collaborators through this record.
/// </summary>
public sealed record StructuredOutputDefaults
{
    /// <summary>Generates JSON Schema from CLR types.</summary>
    public ISchemaGenerator? SchemaGenerator { get; init; }

    /// <summary>Validates JSON responses against schemas.</summary>
    public IOutputValidator? OutputValidator { get; init; }

    /// <summary>Adapts schemas for provider capabilities.</summary>
    public ISchemaAdapter? SchemaAdapter { get; init; }

    /// <summary>
    /// Default options applied when the caller does not supply any.
    /// </summary>
    public StructuredOutputOptions DefaultOptions { get; init; } = new();
}
