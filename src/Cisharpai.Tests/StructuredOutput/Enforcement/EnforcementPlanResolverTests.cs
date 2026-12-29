using System.Collections.Frozen;
using System.Text.Json.Nodes;
using Cisharpai.Features.Chat;
using Cisharpai.StructuredOutput.Adaptation;
using Cisharpai.StructuredOutput.Contracts;
using Cisharpai.StructuredOutput.Enforcement;
using NSubstitute;

namespace Cisharpai.Tests.StructuredOutput.Enforcement;

[TestFixture]
public class EnforcementPlanResolverTests
{
    private static readonly SchemaAdaptationResult CompatibleAdaptation = new()
    {
        AdaptedSchema = JsonNode.Parse("""{"type":"object","properties":{"Name":{"type":"string"}}}""")!,
        IsCompatible = true
    };

    private static readonly SchemaAdaptationResult ProviderOnlyIncompatibleAdaptation = new()
    {
        AdaptedSchema = JsonNode.Parse("""{"type":"object"}""")!,
        IsCompatible = false,
        Issues = [new ValidationDiagnostic("$.items", "Provider does not support anyOf.", "$.items/anyOf", "anyOf")]
    };

    private static readonly SchemaAdaptationResult PipelineIncompatibleAdaptation = new()
    {
        AdaptedSchema = JsonNode.Parse("""{"type":"object"}""")!,
        IsCompatible = false,
        Issues = [new ValidationDiagnostic(
            "$.properties.data/patternProperties",
            "Unsupported keyword \"patternProperties\" is not recognized by the structured-output pipeline.",
            "$.properties.data/patternProperties",
            "patternProperties")]
    };

    private static IJsonOutputFeature CreateJsonFeature() =>
        Substitute.For<IJsonOutputFeature>();

    #region Strict mode

    [Test]
    public void Strict_NativeStrictDeclared_CompatibleSchema_JsonFeature_ReturnsSupported()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Strict));
            Assert.That(plan.ProviderEnforcesSchema, Is.True);
            Assert.That(plan.LibraryValidatesSchema, Is.True);
            Assert.That(plan.LibraryDeserializes, Is.True);
            Assert.That(plan.RejectionReason, Is.Null);
        });
    }

    [Test]
    public void Strict_NativeStrictNotDeclared_JsonFeaturePresent_Rejects()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = false };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
            Assert.That(plan.RejectionReason, Does.Contain("native strict"));
        });
    }

    [Test]
    public void Strict_NativeStrictDeclared_IncompatibleSchema_Rejects()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, ProviderOnlyIncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
            Assert.That(plan.RejectionReason, Does.Contain("not compatible"));
        });
    }

    [Test]
    public void Strict_NativeStrictDeclared_CompatibleSchema_NoJsonFeature_Rejects()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var resolver = new EnforcementPlanResolver(profile, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
            Assert.That(plan.RejectionReason, Does.Contain("IJsonOutputFeature"));
        });
    }

    [Test]
    public void Strict_NeverSilentlyDowngrades()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = false };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict),
                "Must not silently downgrade to JsonMode or Prompt");
        });
    }

    #endregion

    #region JsonMode

    [Test]
    public void JsonMode_JsonFeaturePresent_CompatibleSchema_ReturnsSupported()
    {
        var profile = SchemaCapabilityProfile.Permissive;
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.JsonMode, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
            Assert.That(plan.ProviderEnforcesSchema, Is.False);
            Assert.That(plan.LibraryValidatesSchema, Is.True);
            Assert.That(plan.LibraryDeserializes, Is.True);
        });
    }

    [Test]
    public void JsonMode_NoJsonFeature_Rejects()
    {
        var profile = SchemaCapabilityProfile.Permissive;
        var resolver = new EnforcementPlanResolver(profile, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.JsonMode, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.RejectionReason, Does.Contain("IJsonOutputFeature"));
        });
    }

    [Test]
    public void JsonMode_ProviderOnlyIncompatibleSchema_StillSupported()
    {
        var profile = SchemaCapabilityProfile.Permissive;
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.JsonMode, ProviderOnlyIncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True,
                "Provider-only restrictions do not block JsonMode — library validates locally");
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
            Assert.That(plan.LibraryValidatesSchema, Is.True);
        });
    }

    [Test]
    public void JsonMode_PipelineUnsupportedKeyword_Rejects()
    {
        var profile = SchemaCapabilityProfile.Permissive;
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.JsonMode, PipelineIncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.RejectionReason, Does.Contain("unsupported pipeline keywords"));
        });
    }

    #endregion

    #region Prompt mode

    [Test]
    public void Prompt_AlwaysSupported()
    {
        var resolver = new EnforcementPlanResolver(
            SchemaCapabilityProfile.Permissive, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Prompt, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt));
            Assert.That(plan.ProviderEnforcesSchema, Is.False);
            Assert.That(plan.LibraryValidatesSchema, Is.True);
            Assert.That(plan.LibraryDeserializes, Is.True);
        });
    }

    [Test]
    public void Prompt_ProviderOnlyIncompatibleSchema_StillSupported()
    {
        var resolver = new EnforcementPlanResolver(
            SchemaCapabilityProfile.Permissive, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Prompt, ProviderOnlyIncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True,
                "Provider-only restrictions do not block Prompt — library validates locally");
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt));
            Assert.That(plan.LibraryValidatesSchema, Is.True);
        });
    }

    [Test]
    public void Prompt_PipelineUnsupportedKeyword_Rejects()
    {
        var resolver = new EnforcementPlanResolver(
            SchemaCapabilityProfile.Permissive, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Prompt, PipelineIncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.RejectionReason, Does.Contain("unsupported pipeline keywords"));
        });
    }

    #endregion

    #region Auto mode

    [Test]
    public void Auto_NativeStrict_CompatibleSchema_JsonFeature_ResolvesToStrict()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
            Assert.That(plan.ProviderEnforcesSchema, Is.True);
        });
    }

    [Test]
    public void Auto_NoNativeStrict_JsonFeature_CompatibleSchema_ResolvesToJsonMode()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = false };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
            Assert.That(plan.ProviderEnforcesSchema, Is.False);
        });
    }

    [Test]
    public void Auto_ProviderOnlyIncompatibleSchema_JsonFeature_FallsToJsonMode()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Auto, ProviderOnlyIncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True,
                "Provider-only restrictions skip Strict but JsonMode validates locally");
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
            Assert.That(plan.ProviderEnforcesSchema, Is.False);
            Assert.That(plan.LibraryValidatesSchema, Is.True);
        });
    }

    [Test]
    public void Auto_PipelineUnsupportedKeyword_AllPathsReject()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Auto, PipelineIncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "Pipeline keywords block all modes including fallbacks");
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.RejectionReason, Does.Contain("No permitted enforcement path"));
        });
    }

    [Test]
    public void Auto_NoJsonFeature_CompatibleSchema_ResolvesToPrompt()
    {
        var profile = SchemaCapabilityProfile.Permissive;
        var resolver = new EnforcementPlanResolver(profile, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt));
            Assert.That(plan.ProviderEnforcesSchema, Is.False);
        });
    }

    [Test]
    public void Auto_NoJsonFeature_ProviderOnlyIncompatibleSchema_FallsToPrompt()
    {
        var profile = SchemaCapabilityProfile.Permissive;
        var resolver = new EnforcementPlanResolver(profile, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, ProviderOnlyIncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True,
                "Provider-only restrictions do not block Prompt fallback");
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt));
        });
    }

    [Test]
    public void Auto_NoJsonFeature_PipelineUnsupportedKeyword_Rejects()
    {
        var profile = SchemaCapabilityProfile.Permissive;
        var resolver = new EnforcementPlanResolver(profile, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, PipelineIncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.RejectionReason, Does.Contain("No permitted enforcement path"));
        });
    }

    [Test]
    public void Auto_PermittedPaths_RestrictsToJsonModeAndPrompt()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var permitted = new[] { SchemaEnforcement.JsonMode, SchemaEnforcement.Prompt }.ToFrozenSet();
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature(), permitted);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode),
                "Strict is not permitted so Auto falls to JsonMode");
        });
    }

    [Test]
    public void Auto_PermittedPaths_PromptOnly_ResolvesToPrompt()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var permitted = new[] { SchemaEnforcement.Prompt }.ToFrozenSet();
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature(), permitted);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt));
        });
    }

    [Test]
    public void Auto_PermittedPaths_StrictOnly_IncompatibleSchema_Rejects()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var permitted = new[] { SchemaEnforcement.Strict }.ToFrozenSet();
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature(), permitted);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, ProviderOnlyIncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "Only Strict is permitted but schema is incompatible");
            Assert.That(plan.RejectionReason, Does.Contain("No permitted enforcement path"));
        });
    }

    [Test]
    public void Auto_PermittedPaths_Empty_Rejects()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var permitted = Array.Empty<SchemaEnforcement>().ToFrozenSet();
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature(), permitted);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "No paths are permitted, so Auto must reject");
            Assert.That(plan.RejectionReason, Does.Contain("No permitted enforcement path"));
        });
    }

    [Test]
    public void Auto_PermittedPaths_Null_UsesAllPaths()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature(), permittedAutoPaths: null);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict),
                "Null means all paths permitted — strongest path selected");
        });
    }

    #endregion

    #region Provider-route profiles (offline)

    [Test]
    public void ProviderRoute_OpenAi_StrictSupported_CompatibleSchema_ResolvesStrict()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            RequiresAdditionalPropertiesFalse = true,
            RequiresAllPropertiesRequired = true,
            SupportsAnyOf = false,
            SupportsRef = false
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
            Assert.That(plan.ProviderEnforcesSchema, Is.True);
        });
    }

    [Test]
    public void ProviderRoute_AzureOpenAi_StrictSupported_CompatibleSchema_ResolvesStrict()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            RequiresAdditionalPropertiesFalse = true,
            RequiresAllPropertiesRequired = true,
            SupportsAnyOf = false,
            SupportsRef = false
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation);

        Assert.That(plan.IsSupported, Is.True);
        Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
    }

    [Test]
    public void ProviderRoute_AzureAiInference_NoNativeStrict_FallsToJsonMode()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = false
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
        });
    }

    [Test]
    public void ProviderRoute_Anthropic_NoNativeStrict_NoJsonFeature_FallsToPrompt()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = false
        };
        var resolver = new EnforcementPlanResolver(profile, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt));
        });
    }

    [Test]
    public void ProviderRoute_Cohere_JsonFeature_NoNativeStrict_CompatibleSchema_AutoResolvesToJsonMode()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = false,
            SupportsConst = false
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
        });
    }

    #endregion

    #region Edge cases

    [Test]
    public void UnknownStrictSupport_WithJsonFeature_StrictRequested_Rejects()
    {
        var profile = SchemaCapabilityProfile.Permissive;
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "JSON feature alone is insufficient for Strict; native strict must be declared");
            Assert.That(plan.RejectionReason, Does.Contain("native strict"));
        });
    }

    [Test]
    public void NullProfile_ThrowsArgumentNull()
    {
        Assert.Throws<ArgumentNullException>(
            () => new EnforcementPlanResolver(null!, CreateJsonFeature()));
    }

    [Test]
    public void Resolver_ScopedToClient_DoesNotReuseCrossDeployment()
    {
        var openAiProfile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var azureAiProfile = new SchemaCapabilityProfile { SupportsNativeStrict = false };

        var openAiResolver = new EnforcementPlanResolver(openAiProfile, CreateJsonFeature());
        var azureAiResolver = new EnforcementPlanResolver(azureAiProfile, CreateJsonFeature());

        var openAiPlan = openAiResolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation);
        var azureAiPlan = azureAiResolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(openAiPlan.IsSupported, Is.True);
            Assert.That(azureAiPlan.IsSupported, Is.False,
                "Must not reuse guarantees across unrelated deployments");
        });
    }

    [Test]
    public void Strict_PipelineUnsupportedKeyword_Rejects()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, PipelineIncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.RejectionReason, Does.Contain("not compatible"),
                "Pipeline keywords cause IsCompatible=false which rejects Strict");
        });
    }

    [Test]
    public void Auto_RestrictedFallback_ZeroCallsOnRejection()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = false };
        var permitted = new[] { SchemaEnforcement.Strict }.ToFrozenSet();
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature(), permitted);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "Only Strict is permitted but no native strict support — zero calls");
            Assert.That(plan.ProviderEnforcesSchema, Is.False);
            Assert.That(plan.RejectionReason, Does.Contain("No permitted enforcement path"));
        });
    }

    #endregion

    #region Concrete adapter + resolver integration (nested minimum in anyOf)

    private static readonly JsonNode SchemaWithMinimumInAnyOf = JsonNode.Parse("""
        {
            "type": "object",
            "properties": {
                "value": {
                    "anyOf": [
                        { "type": "integer", "minimum": 0 },
                        { "type": "string" }
                    ]
                }
            },
            "required": ["value"]
        }
        """)!;

    private static readonly EnforcementPlan PreAdaptPlan = new()
    {
        RequestedMode = SchemaEnforcement.Auto,
        EffectiveMode = SchemaEnforcement.Auto
    };

    [Test]
    public void ConcreteAdapterResolver_NestedMinimumInDisabledAnyOf_JsonMode_Rejects()
    {
        var profile = new SchemaCapabilityProfile { SupportsAnyOf = false };
        var adapter = new SchemaAdapter(profile);
        var adaptationResult = adapter.Adapt(
            JsonNode.Parse(SchemaWithMinimumInAnyOf.ToJsonString())!, PreAdaptPlan);

        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());
        var plan = resolver.Resolve(SchemaEnforcement.JsonMode, adaptationResult);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "minimum is an unsupported pipeline keyword — JsonMode must reject");
            Assert.That(plan.RejectionReason, Does.Contain("unsupported pipeline keywords"));
        });
    }

    [Test]
    public void ConcreteAdapterResolver_NestedMinimumInDisabledAnyOf_Prompt_Rejects()
    {
        var profile = new SchemaCapabilityProfile { SupportsAnyOf = false };
        var adapter = new SchemaAdapter(profile);
        var adaptationResult = adapter.Adapt(
            JsonNode.Parse(SchemaWithMinimumInAnyOf.ToJsonString())!, PreAdaptPlan);

        var resolver = new EnforcementPlanResolver(profile, jsonOutputFeature: null);
        var plan = resolver.Resolve(SchemaEnforcement.Prompt, adaptationResult);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "minimum is an unsupported pipeline keyword — Prompt must reject");
            Assert.That(plan.RejectionReason, Does.Contain("unsupported pipeline keywords"));
        });
    }

    [Test]
    public void ConcreteAdapterResolver_NestedMinimumInDisabledAnyOf_Auto_Rejects()
    {
        var profile = new SchemaCapabilityProfile { SupportsAnyOf = false };
        var adapter = new SchemaAdapter(profile);
        var adaptationResult = adapter.Adapt(
            JsonNode.Parse(SchemaWithMinimumInAnyOf.ToJsonString())!, PreAdaptPlan);

        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());
        var plan = resolver.Resolve(SchemaEnforcement.Auto, adaptationResult);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "minimum blocks all paths — Auto must reject even with JsonMode available");
            Assert.That(plan.RejectionReason, Does.Contain("No permitted enforcement path"));
        });
    }

    [Test]
    public void ConcreteAdapterResolver_ProviderOnlyAnyOfWithoutPipelineKeyword_Auto_FallsToJsonMode()
    {
        var schemaWithoutPipelineKeyword = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": {
                        "anyOf": [
                            { "type": "integer" },
                            { "type": "string" }
                        ]
                    }
                },
                "required": ["value"]
            }
            """)!;

        var profile = new SchemaCapabilityProfile { SupportsAnyOf = false };
        var adapter = new SchemaAdapter(profile);
        var adaptationResult = adapter.Adapt(schemaWithoutPipelineKeyword, PreAdaptPlan);

        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());
        var plan = resolver.Resolve(SchemaEnforcement.Auto, adaptationResult);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True,
                "anyOf is provider-only — Auto should still fall to JsonMode");
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
        });
    }

    [Test]
    public void ConcreteAdapterResolver_NullableAnyOfDisabled_NestedMinimum_Auto_Rejects()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": {
                        "anyOf": [
                            { "type": "integer", "minimum": 0 },
                            { "type": "null" }
                        ]
                    }
                },
                "required": ["value"]
            }
            """)!;

        var profile = new SchemaCapabilityProfile
        {
            SupportsAnyOf = true,
            SupportsNullableAnyOf = false
        };
        var adapter = new SchemaAdapter(profile);
        var adaptationResult = adapter.Adapt(schema, PreAdaptPlan);

        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());
        var plan = resolver.Resolve(SchemaEnforcement.Auto, adaptationResult);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "minimum blocks all paths even when only nullable anyOf is the provider-only issue");
            Assert.That(plan.RejectionReason, Does.Contain("No permitted enforcement path"));
        });
    }

    #endregion

    #region PermittedAutoPaths snapshot

    [Test]
    public void PermittedAutoPaths_SnapshotAtConstruction_MutationDoesNotAffectResolver()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var mutableSet = new HashSet<SchemaEnforcement>
        {
            SchemaEnforcement.Strict,
            SchemaEnforcement.JsonMode,
            SchemaEnforcement.Prompt
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature(), mutableSet);

        mutableSet.Clear();

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True,
                "Clearing the source set after construction must not affect the resolver");
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
        });
    }

    [Test]
    public void PermittedAutoPaths_SnapshotAtConstruction_AdditionDoesNotAffectResolver()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var mutableSet = new HashSet<SchemaEnforcement> { SchemaEnforcement.Prompt };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature(), mutableSet);

        mutableSet.Add(SchemaEnforcement.Strict);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt),
                "Adding Strict to the source set after construction must not let Auto select Strict");
        });
    }

    #endregion

    #region Model binding — effectiveTarget vs DeclaredModelIdentifier

    [Test]
    public void Strict_ModelMatch_Succeeds()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation, "gpt-4o");

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
            Assert.That(plan.ProviderEnforcesSchema, Is.True);
        });
    }

    [Test]
    public void Strict_ModelMismatch_Rejects()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation, "gpt-3.5-turbo");

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.RejectionReason, Does.Contain("gpt-3.5-turbo"));
            Assert.That(plan.RejectionReason, Does.Contain("gpt-4o"));
            Assert.That(plan.RejectionReason, Does.Contain("does not match"));
        });
    }

    [Test]
    public void Strict_ModelMismatch_CaseInsensitive_Succeeds()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation, "GPT-4O");

        Assert.That(plan.IsSupported, Is.True);
    }

    [Test]
    public void Strict_NullDeclaredModel_ExplicitTarget_Rejects()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = null
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation, "any-model");

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "Profile has no declared model — cannot verify strict support for an explicit override");
            Assert.That(plan.RejectionReason, Does.Contain("no declared model identifier"));
            Assert.That(plan.RejectionReason, Does.Contain("any-model"));
        });
    }

    [Test]
    public void Strict_NullDeclaredModel_NullTarget_ConfiguredDefault_Succeeds()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = null
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation, null);

        Assert.That(plan.IsSupported, Is.True,
            "Null effective target = configured default, no override — strict is allowed");
    }

    [Test]
    public void Strict_NullEffectiveTarget_AssumedMatch_Succeeds()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Strict, CompatibleAdaptation, null);

        Assert.That(plan.IsSupported, Is.True,
            "Null effective target means client default — assumed to match declared profile");
    }

    [Test]
    public void Auto_ModelMismatch_ExcludesStrict_FallsToJsonMode()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation, "gpt-3.5-turbo");

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
            Assert.That(plan.ProviderEnforcesSchema, Is.False);
        });
    }

    [Test]
    public void Auto_ModelMismatch_NoJsonFeature_FallsToPrompt()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation, "gpt-3.5-turbo");

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt));
            Assert.That(plan.ProviderEnforcesSchema, Is.False);
        });
    }

    [Test]
    public void Auto_StrictOnlyPermitted_ModelMismatch_RejectsWithZeroCalls()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var permitted = new HashSet<SchemaEnforcement> { SchemaEnforcement.Strict };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature(), permitted);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation, "gpt-3.5-turbo");

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "Only Strict is permitted but model mismatches — zero calls");
            Assert.That(plan.RejectionReason, Does.Contain("No permitted enforcement path"));
        });
    }

    [Test]
    public void Auto_StrictAndPromptPermitted_ModelMismatch_SelectsPrompt_EvenWithJsonAvailable()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var permitted = new HashSet<SchemaEnforcement>
        {
            SchemaEnforcement.Strict,
            SchemaEnforcement.Prompt
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature(), permitted);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation, "gpt-3.5-turbo");

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt),
                "Strict excluded by model mismatch; JsonMode not permitted; Prompt is the fallback");
            Assert.That(plan.ProviderEnforcesSchema, Is.False);
        });
    }

    [Test]
    public void Auto_ModelMatch_SelectsStrict()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation, "gpt-4o");

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
            Assert.That(plan.ProviderEnforcesSchema, Is.True);
        });
    }

    [Test]
    public void Auto_NullDeclaredModel_ExplicitTarget_ExcludesStrict_FallsToJsonMode()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = null
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation, "any-model");

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
            Assert.That(plan.ProviderEnforcesSchema, Is.False,
                "Strict excluded because profile has no declared model for the explicit override");
        });
    }

    [Test]
    public void Auto_NullDeclaredModel_ExplicitTarget_StrictOnly_Rejects()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = null
        };
        var permitted = new HashSet<SchemaEnforcement> { SchemaEnforcement.Strict };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature(), permitted);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation, "any-model");

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "Only Strict permitted but no declared model for the explicit override — rejects");
            Assert.That(plan.RejectionReason, Does.Contain("No permitted enforcement path"));
        });
    }

    [Test]
    public void Auto_NullDeclaredModel_NullTarget_ConfiguredDefault_SelectsStrict()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = null
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Auto, CompatibleAdaptation, null);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict),
                "No override — configured default assumed to match, Strict is selected");
            Assert.That(plan.ProviderEnforcesSchema, Is.True);
        });
    }

    [Test]
    public void JsonMode_ModelMismatch_NoBindingCheck_Succeeds()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.JsonMode, CompatibleAdaptation, "gpt-3.5-turbo");

        Assert.That(plan.IsSupported, Is.True,
            "JsonMode never claims native enforcement — model binding is irrelevant");
    }

    [Test]
    public void Prompt_ModelMismatch_NoBindingCheck_Succeeds()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Prompt, CompatibleAdaptation, "gpt-3.5-turbo");

        Assert.That(plan.IsSupported, Is.True,
            "Prompt never claims native enforcement — model binding is irrelevant");
    }

    #endregion
}
