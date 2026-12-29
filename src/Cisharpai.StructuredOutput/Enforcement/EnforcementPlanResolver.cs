using System.Collections.Frozen;
using Cisharpai.Features.Chat;
using Cisharpai.StructuredOutput.Adaptation;
using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.StructuredOutput.Enforcement;

/// <summary>
/// Resolves an <see cref="EnforcementPlan"/> from the requested mode and
/// adaptation result. Scoped to a client instance: capability knowledge
/// and caller-permitted Auto paths are injected at construction.
/// Model binding uses <see cref="SchemaCapabilityProfile.DeclaredModelIdentifier"/>
/// from the profile — a separate declaration is not needed.
/// </summary>
public sealed class EnforcementPlanResolver : IEnforcementPlanResolver
{
    private readonly SchemaCapabilityProfile _profile;
    private readonly bool _hasJsonOutputFeature;
    private readonly FrozenSet<SchemaEnforcement>? _permittedAutoPaths;

    public EnforcementPlanResolver(
        SchemaCapabilityProfile profile,
        IJsonOutputFeature? jsonOutputFeature,
        IReadOnlySet<SchemaEnforcement>? permittedAutoPaths = null)
    {
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _hasJsonOutputFeature = jsonOutputFeature is not null;
        _permittedAutoPaths = permittedAutoPaths?.ToFrozenSet();
    }

    public EnforcementPlan Resolve(
        SchemaEnforcement requestedMode,
        SchemaAdaptationResult adaptationResult,
        string? effectiveTarget = null)
    {
        return requestedMode switch
        {
            SchemaEnforcement.Strict => ResolveStrict(adaptationResult, effectiveTarget),
            SchemaEnforcement.JsonMode => ResolveJsonMode(adaptationResult),
            SchemaEnforcement.Prompt => ResolvePrompt(adaptationResult),
            SchemaEnforcement.Auto => ResolveAuto(adaptationResult, effectiveTarget),
            _ => Reject(requestedMode, requestedMode, $"Unknown enforcement mode: {requestedMode}")
        };
    }

    private EnforcementPlan ResolveStrict(
        SchemaAdaptationResult adaptationResult, string? effectiveTarget)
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

        if (!IsModelBindingValid(effectiveTarget))
        {
            var reason = _profile.DeclaredModelIdentifier is null
                ? $"Profile has no declared model identifier; native strict enforcement cannot be verified for request model '{effectiveTarget}'"
                : $"Request model '{effectiveTarget}' does not match declared profile model '{_profile.DeclaredModelIdentifier}'; native strict enforcement cannot be verified for the target model";
            return Reject(SchemaEnforcement.Strict, SchemaEnforcement.Strict, reason);
        }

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

        if (HasUnsupportedPipelineKeywords(adaptationResult))
            return Reject(SchemaEnforcement.JsonMode, SchemaEnforcement.JsonMode,
                "Schema contains unsupported pipeline keywords that cannot be validated locally");

        return new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false,
            LibraryValidatesSchema = true,
            LibraryDeserializes = true
        };
    }

    private static EnforcementPlan ResolvePrompt(SchemaAdaptationResult adaptationResult)
    {
        if (HasUnsupportedPipelineKeywords(adaptationResult))
            return Reject(SchemaEnforcement.Prompt, SchemaEnforcement.Prompt,
                "Schema contains unsupported pipeline keywords that cannot be validated locally");

        return new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false,
            LibraryValidatesSchema = true,
            LibraryDeserializes = true
        };
    }

    private EnforcementPlan ResolveAuto(
        SchemaAdaptationResult adaptationResult, string? effectiveTarget)
    {
        bool hasPipelineIssues = HasUnsupportedPipelineKeywords(adaptationResult);

        if (IsAutoPathPermitted(SchemaEnforcement.Strict)
            && _profile.SupportsNativeStrict
            && adaptationResult.IsCompatible
            && _hasJsonOutputFeature
            && IsModelBindingValid(effectiveTarget))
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

        if (IsAutoPathPermitted(SchemaEnforcement.JsonMode)
            && _hasJsonOutputFeature
            && !hasPipelineIssues)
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

        if (IsAutoPathPermitted(SchemaEnforcement.Prompt) && !hasPipelineIssues)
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
            "No permitted enforcement path is available: no fallback qualifies among the caller-permitted modes");
    }

    private bool IsAutoPathPermitted(SchemaEnforcement mode) =>
        _permittedAutoPaths is null || _permittedAutoPaths.Contains(mode);

    private bool IsModelBindingValid(string? effectiveTarget)
    {
        if (effectiveTarget is null)
            return true;

        if (_profile.DeclaredModelIdentifier is null)
            return false;

        return string.Equals(
            effectiveTarget, _profile.DeclaredModelIdentifier,
            StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasUnsupportedPipelineKeywords(SchemaAdaptationResult adaptationResult) =>
        adaptationResult.Issues.Any(i =>
            i.Keyword is not null && !SupportedKeywords.IsRecognized(i.Keyword));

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
