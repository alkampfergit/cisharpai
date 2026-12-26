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

    private static readonly SchemaAdaptationResult IncompatibleAdaptation = new()
    {
        AdaptedSchema = JsonNode.Parse("""{"type":"object"}""")!,
        IsCompatible = false,
        Issues = [new ValidationDiagnostic("$.items", "anyOf is not supported")]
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

        var plan = resolver.Resolve(SchemaEnforcement.Strict, IncompatibleAdaptation);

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
    public void JsonMode_IncompatibleSchema_Rejects()
    {
        var profile = SchemaCapabilityProfile.Permissive;
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.JsonMode, IncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.RejectionReason, Does.Contain("unsupported keywords"));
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
    public void Prompt_IncompatibleSchema_StillSupported()
    {
        var resolver = new EnforcementPlanResolver(
            SchemaCapabilityProfile.Permissive, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Prompt, IncompatibleAdaptation);

        Assert.That(plan.IsSupported, Is.True);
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
    public void Auto_IncompatibleSchema_JsonFeature_SkipsStrictAndJsonMode_ResolvesToPrompt()
    {
        var profile = new SchemaCapabilityProfile { SupportsNativeStrict = true };
        var resolver = new EnforcementPlanResolver(profile, CreateJsonFeature());

        var plan = resolver.Resolve(SchemaEnforcement.Auto, IncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False,
                "Auto rejects when schema is incompatible — no path qualifies without compatible schema");
            Assert.That(plan.RequestedMode, Is.EqualTo(SchemaEnforcement.Auto));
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
    public void Auto_NoJsonFeature_IncompatibleSchema_Rejects()
    {
        var profile = SchemaCapabilityProfile.Permissive;
        var resolver = new EnforcementPlanResolver(profile, jsonOutputFeature: null);

        var plan = resolver.Resolve(SchemaEnforcement.Auto, IncompatibleAdaptation);

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.RejectionReason, Does.Contain("No permitted enforcement path"));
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

    #endregion
}
