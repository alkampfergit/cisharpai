namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// A single validation finding from checking a JSON response against
/// a schema. Immutable and safe to store across attempts.
/// </summary>
/// <param name="InstancePath">
/// JSON Pointer to the value that failed (e.g. "/Lines/0/Quantity").
/// Empty string for a root-level error.
/// </param>
/// <param name="Message">Human-readable error description.</param>
/// <param name="SchemaPath">
/// JSON Pointer into the schema that produced this diagnostic
/// (e.g. "/properties/Lines/items/properties/Quantity/type").
/// Null when the error is structural rather than keyword-specific.
/// </param>
/// <param name="Keyword">
/// The JSON Schema keyword that failed (e.g. "type", "required",
/// "additionalProperties"). Null for syntax-level or binding errors.
/// </param>
public sealed record ValidationDiagnostic(
    string InstancePath,
    string Message,
    string? SchemaPath = null,
    string? Keyword = null);
