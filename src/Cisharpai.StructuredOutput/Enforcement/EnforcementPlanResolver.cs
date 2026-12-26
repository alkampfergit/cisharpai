using Cisharpai.Features.Chat;
using Cisharpai.StructuredOutput.Adaptation;
using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.StructuredOutput.Enforcement;

/// <summary>
/// Resolves an <see cref="EnforcementPlan"/> from the requested mode and
/// adaptation result. Scoped to a client instance: capability knowledge
/// is injected at construction.
/// </summary>
public sealed class EnforcementPlanResolver : IEnforcementPlanResolver
{
    private readonly SchemaCapabilityProfile _profile;
    private readonly bool _hasJsonOutputFeature;

    public EnforcementPlanResolver(
        SchemaCapabilityProfile profile,
        IJsonOutputFeature? jsonOutputFeature)
    {
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _hasJsonOutputFeature = jsonOutputFeature is not null;
    }

    public EnforcementPlan Resolve(
        SchemaEnforcement requestedMode,
        SchemaAdaptationResult adaptationResult)
    {
        return requestedMode switch
        {
            SchemaEnforcement.Strict => ResolveStrict(adaptationResult),
            SchemaEnforcement.JsonMode => ResolveJsonMode(adaptationResult),
            SchemaEnforcement.Prompt => ResolvePrompt(),
            SchemaEnforcement.Auto => ResolveAuto(adaptationResult),
            _ => Reject(requestedMode, requestedMode, $"Unknown enforcement mode: {requestedMode}")
        };
    }

    private EnforcementPlan ResolveStrict(SchemaAdaptationResult adaptationResult)
    {
        if (!_profile.SupportsNativeStrict)
            return Reject(SchemaEnforcement.Strict, SchemaEnforcement.Strict,
                "Provider/deployment does not declare native strict JSON Schema support");

        if (!adaptationResult.IsCompatible)
            return Reject(SchemaEnforcement.Strict, SchemaEnforcement.Strict,
                "Schema is not compatible with the provider's strict mode constraints");

        if (!_hasJsonOutputFeature)
            return Reject(SchemaEnforcement.Strict, SchemaEnforcement.Strict,
                "Client does not provide IJsonOutputFeature required for Strict dispatch");

        return new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Strict,
            EffectiveMode = SchemaEnforcement.Strict,
            ProviderEnforcesSchema = true,
            LibraryValidatesSchema = true,
            LibraryDeserializes = true
        };
    }

    private EnforcementPlan ResolveJsonMode(SchemaAdaptationResult adaptationResult)
    {
        if (!_hasJsonOutputFeature)
            return Reject(SchemaEnforcement.JsonMode, SchemaEnforcement.JsonMode,
                "Client does not provide IJsonOutputFeature required for JsonMode dispatch");

        if (!adaptationResult.IsCompatible)
            return Reject(SchemaEnforcement.JsonMode, SchemaEnforcement.JsonMode,
                "Schema contains unsupported keywords that cannot be used even in JsonMode");

        return new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false,
            LibraryValidatesSchema = true,
            LibraryDeserializes = true
        };
    }

    private static EnforcementPlan ResolvePrompt()
    {
        return new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false,
            LibraryValidatesSchema = true,
            LibraryDeserializes = true
        };
    }

    private EnforcementPlan ResolveAuto(SchemaAdaptationResult adaptationResult)
    {
        if (_profile.SupportsNativeStrict && adaptationResult.IsCompatible && _hasJsonOutputFeature)
        {
            return new EnforcementPlan
            {
                RequestedMode = SchemaEnforcement.Auto,
                EffectiveMode = SchemaEnforcement.Strict,
                ProviderEnforcesSchema = true,
                LibraryValidatesSchema = true,
                LibraryDeserializes = true
            };
        }

        if (_hasJsonOutputFeature && adaptationResult.IsCompatible)
        {
            return new EnforcementPlan
            {
                RequestedMode = SchemaEnforcement.Auto,
                EffectiveMode = SchemaEnforcement.JsonMode,
                ProviderEnforcesSchema = false,
                LibraryValidatesSchema = true,
                LibraryDeserializes = true
            };
        }

        if (adaptationResult.IsCompatible)
        {
            return new EnforcementPlan
            {
                RequestedMode = SchemaEnforcement.Auto,
                EffectiveMode = SchemaEnforcement.Prompt,
                ProviderEnforcesSchema = false,
                LibraryValidatesSchema = true,
                LibraryDeserializes = true
            };
        }

        return Reject(SchemaEnforcement.Auto, SchemaEnforcement.Auto,
            "No permitted enforcement path is available: schema is incompatible and no fallback qualifies");
    }

    private static EnforcementPlan Reject(
        SchemaEnforcement requested, SchemaEnforcement effective, string reason)
    {
        return new EnforcementPlan
        {
            RequestedMode = requested,
            EffectiveMode = effective,
            IsSupported = false,
            RejectionReason = reason
        };
    }
}
