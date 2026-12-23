namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// Describes the enforcement decision made before dispatching a request.
/// Created by evaluating the requested mode against the provider's
/// capabilities and the schema's compatibility. Immutable.
/// </summary>
public sealed record EnforcementPlan
{
    /// <summary>What the caller asked for.</summary>
    public required SchemaEnforcement RequestedMode { get; init; }

    /// <summary>What was actually selected after capability resolution.</summary>
    public required SchemaEnforcement EffectiveMode { get; init; }

    /// <summary>
    /// Whether the provider's native enforcement handles the schema.
    /// True for Strict with a compatible provider.
    /// </summary>
    public bool ProviderEnforcesSchema { get; init; }

    /// <summary>
    /// Whether the library will validate the response against the schema
    /// locally before binding. True in every supported mode: even when the
    /// provider enforces the schema (Strict), a local check against the
    /// original canonical schema catches silent drops and drift.
    /// </summary>
    public bool LibraryValidatesSchema { get; init; } = true;

    /// <summary>
    /// Whether the library will attempt CLR deserialization.
    /// False only for explicit-schema requests without a target type.
    /// </summary>
    public bool LibraryDeserializes { get; init; } = true;

    /// <summary>
    /// When false, the plan was rejected at preflight and no provider
    /// call should be made. <see cref="RejectionReason"/> explains why.
    /// </summary>
    public bool IsSupported { get; init; } = true;

    /// <summary>
    /// Human-readable explanation when <see cref="IsSupported"/> is false.
    /// </summary>
    public string? RejectionReason { get; init; }
}
