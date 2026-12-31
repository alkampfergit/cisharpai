namespace Cisharpai.StructuredOutput.Adaptation;

/// <summary>
/// Declares the JSON Schema constructs a provider or model profile supports.
/// Immutable — instantiate a separate adapter for each profile.
/// </summary>
public sealed record SchemaCapabilityProfile
{
    /// <summary>
    /// When true, every object node must have <c>"additionalProperties": false</c>.
    /// OpenAI Strict mode requires this.
    /// </summary>
    public bool RequiresAdditionalPropertiesFalse { get; init; }

    /// <summary>
    /// When true, every property defined on an object must appear in its
    /// <c>"required"</c> array. OpenAI Strict mode requires this.
    /// </summary>
    public bool RequiresAllPropertiesRequired { get; init; }

    /// <summary>
    /// Whether the provider supports the <c>anyOf</c> keyword.
    /// When false, any <c>anyOf</c> usage is reported as incompatible.
    /// </summary>
    public bool SupportsAnyOf { get; init; } = true;

    /// <summary>
    /// Whether the provider supports <c>$ref</c> (local references).
    /// When false, the adapter reports <c>$ref</c> as incompatible.
    /// </summary>
    public bool SupportsRef { get; init; } = true;

    /// <summary>
    /// Whether the provider supports the <c>const</c> keyword.
    /// When false, the adapter rewrites <c>const</c> to a single-value
    /// <c>enum</c> (an equivalent transformation).
    /// </summary>
    public bool SupportsConst { get; init; } = true;

    /// <summary>
    /// Whether the provider supports nullable <c>anyOf</c> patterns
    /// (e.g. <c>"anyOf": [{"type":"string"},{"type":"null"}]</c>).
    /// When false the adapter reports it as incompatible.
    /// </summary>
    public bool SupportsNullableAnyOf { get; init; } = true;

    /// <summary>
    /// Whether the provider/deployment explicitly supports native strict
    /// JSON Schema enforcement. Must be declared — the resolver never
    /// infers strict support from the presence of <c>IJsonOutputFeature</c>
    /// alone or from a provider name.
    /// </summary>
    public bool SupportsNativeStrict { get; init; }

    /// <summary>
    /// The model or deployment identifier this profile was declared for.
    /// When set, the resolver verifies the effective request model matches
    /// before claiming native strict enforcement. When null, an explicit
    /// <c>request.Model</c> or <c>ExtraParameters.model</c> override
    /// causes strict rejection — a profile for the configured default
    /// cannot establish strict support for an arbitrary override. A null
    /// effective target (no model override) is treated as the client's
    /// configured default and assumed to match regardless of whether a
    /// declared identifier is set.
    /// </summary>
    public string? DeclaredModelIdentifier { get; init; }

    /// <summary>
    /// A profile that accepts every recognised construct without transformation.
    /// </summary>
    public static SchemaCapabilityProfile Permissive { get; } = new();
}
