using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.Tests.StructuredOutput.Contracts;

[TestFixture]
public class EnforcementPlanTests
{
    [Test]
    public void SupportedPlan_StrictMode_SetsExpectedDefaults()
    {
        var plan = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Strict,
            EffectiveMode = SchemaEnforcement.Strict,
            ProviderEnforcesSchema = true,
            LibraryDeserializes = true
        };

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.RejectionReason, Is.Null);
            Assert.That(plan.ProviderEnforcesSchema, Is.True);
            Assert.That(plan.LibraryValidatesSchema, Is.True,
                "Local validation is required in every mode, including strict");
            Assert.That(plan.LibraryDeserializes, Is.True);
        });
    }

    [Test]
    public void DefaultLibraryValidatesSchema_IsTrue()
    {
        var plan = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Strict,
            EffectiveMode = SchemaEnforcement.Strict
        };

        Assert.That(plan.LibraryValidatesSchema, Is.True,
            "LibraryValidatesSchema defaults to true for all modes");
    }

    [Test]
    public void SupportedPlan_JsonMode_LibraryValidates()
    {
        var plan = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false,
            LibraryValidatesSchema = true,
            LibraryDeserializes = true
        };

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.True);
            Assert.That(plan.ProviderEnforcesSchema, Is.False);
            Assert.That(plan.LibraryValidatesSchema, Is.True);
        });
    }

    [Test]
    public void UnsupportedPlan_HasRejectionReason()
    {
        var plan = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Strict,
            EffectiveMode = SchemaEnforcement.Strict,
            IsSupported = false,
            RejectionReason = "Provider does not support strict JSON Schema enforcement"
        };

        Assert.Multiple(() =>
        {
            Assert.That(plan.IsSupported, Is.False);
            Assert.That(plan.RejectionReason, Is.Not.Null.And.Not.Empty);
        });
    }

    [Test]
    public void ExplicitSchema_WithoutType_DoesNotDeserialize()
    {
        var plan = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false,
            LibraryValidatesSchema = true,
            LibraryDeserializes = false
        };

        Assert.That(plan.LibraryDeserializes, Is.False);
    }

    [Test]
    public void DefaultLibraryDeserializes_IsTrue()
    {
        var plan = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Strict,
            EffectiveMode = SchemaEnforcement.Strict
        };

        Assert.That(plan.LibraryDeserializes, Is.True);
    }

    [Test]
    public void Record_WithExpression_ProducesNewInstance()
    {
        var original = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Auto,
            EffectiveMode = SchemaEnforcement.Auto
        };
        var modified = original with { EffectiveMode = SchemaEnforcement.JsonMode };

        Assert.Multiple(() =>
        {
            Assert.That(modified.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
            Assert.That(original.EffectiveMode, Is.EqualTo(SchemaEnforcement.Auto));
        });
    }
}
