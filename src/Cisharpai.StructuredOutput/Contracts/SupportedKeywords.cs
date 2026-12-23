using System.Collections.Frozen;

namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// The JSON Schema keywords supported by the Phase 1 structured-output
/// pipeline. Validation, adaptation and preflight rejection all reference
/// this table. An unsupported keyword in a schema is rejected before
/// dispatch — never silently dropped.
/// </summary>
public static class SupportedKeywords
{
    /// <summary>
    /// Structural keywords that affect validation and binding.
    /// </summary>
    public static IReadOnlySet<string> Structural { get; } = new[]
    {
        "type",
        "properties",
        "required",
        "items",
        "additionalProperties",
        "anyOf",
        "$ref",
        "const",
        "enum"
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Annotation keywords that are preserved but do not affect validation.
    /// </summary>
    public static IReadOnlySet<string> Annotation { get; } = new[]
    {
        "title",
        "description",
        "default",
        "$schema",
        "$id",
        "$comment",
        "definitions",
        "$defs"
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// All recognized keywords (structural + annotation).
    /// </summary>
    public static IReadOnlySet<string> All { get; } =
        Structural.Concat(Annotation).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Returns true when the keyword is structural and must be validated.
    /// </summary>
    public static bool IsStructural(string keyword) => Structural.Contains(keyword);

    /// <summary>
    /// Returns true when the keyword is recognized (structural or annotation).
    /// </summary>
    public static bool IsRecognized(string keyword) => All.Contains(keyword);
}
