using System.Text.Json.Nodes;

namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// Adapts a canonical schema for a specific provider's capability profile.
/// The adapter works on a copy and never mutates the original schema.
/// </summary>
public interface ISchemaAdapter
{
    /// <summary>
    /// Transform the canonical schema for the target provider.
    /// Returns the adapted schema and any compatibility issues.
    /// </summary>
    /// <param name="canonicalSchema">The original schema to adapt.</param>
    /// <param name="plan">The enforcement plan to adapt for.</param>
    /// <returns>
    /// The adapted result. When adaptation is not possible, the result
    /// contains diagnostics explaining which constructs are unsupported.
    /// </returns>
    SchemaAdaptationResult Adapt(JsonNode canonicalSchema, EnforcementPlan plan);
}

/// <summary>
/// The result of adapting a schema for a provider.
/// </summary>
public sealed record SchemaAdaptationResult
{
    /// <summary>The adapted schema, ready for the provider request.</summary>
    public required JsonNode AdaptedSchema { get; init; }

    /// <summary>Whether the adaptation succeeded without data loss.</summary>
    public bool IsCompatible { get; init; } = true;

    /// <summary>
    /// Issues found during adaptation. Non-empty when constructs had
    /// to be dropped or transformed in ways that weaken guarantees.
    /// The collection is snapshotted at construction.
    /// </summary>
    public IReadOnlyList<ValidationDiagnostic> Issues
    {
        get => _issues;
        init => _issues = value.Count == 0
            ? []
            : new List<ValidationDiagnostic>(value).AsReadOnly();
    }

    private readonly IReadOnlyList<ValidationDiagnostic> _issues = [];
}
