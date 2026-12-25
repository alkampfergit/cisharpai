using System.Text.Json.Nodes;
using Cisharpai.StructuredOutput.Adaptation;
using Cisharpai.StructuredOutput.Contracts;
using Cisharpai.Tests.StructuredOutput.Fixtures;

namespace Cisharpai.Tests.StructuredOutput.Adaptation;

[TestFixture]
public class SchemaAdapterTests
{
    private static readonly EnforcementPlan StrictPlan = new()
    {
        RequestedMode = SchemaEnforcement.Strict,
        EffectiveMode = SchemaEnforcement.Strict,
        ProviderEnforcesSchema = true
    };

    private static readonly SchemaCapabilityProfile PermissiveProfile =
        SchemaCapabilityProfile.Permissive;

    private static readonly SchemaCapabilityProfile StrictOpenAiLikeProfile = new()
    {
        RequiresAdditionalPropertiesFalse = true,
        RequiresAllPropertiesRequired = true,
        SupportsAnyOf = true,
        SupportsRef = true,
        SupportsConst = true,
        SupportsNullableAnyOf = true
    };

    private static readonly SchemaCapabilityProfile NoAnyOfProfile = new()
    {
        SupportsAnyOf = false,
        SupportsNullableAnyOf = false
    };

    private static readonly SchemaCapabilityProfile NoRefProfile = new()
    {
        SupportsRef = false
    };

    private static readonly SchemaCapabilityProfile NoConstProfile = new()
    {
        SupportsConst = false
    };

    // --- Deep-clone independence ---

    [Test]
    public void Adapt_DeepClones_OriginalIsNotMutated()
    {
        var original = JsonNode.Parse(CanonicalSchemaFixtures.PurchaseOrderSchema)!;
        var originalJson = original.ToJsonString();

        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(original, StrictPlan);

        result.AdaptedSchema["injected"] = "test";

        Assert.That(original.ToJsonString(), Is.EqualTo(originalJson));
    }

    [Test]
    public void Adapt_SameInput_DifferentProfiles_YieldIndependentResults()
    {
        var canonical = JsonNode.Parse(CanonicalSchemaFixtures.PurchaseOrderSchema)!;

        var adapter1 = new SchemaAdapter(PermissiveProfile);
        var adapter2 = new SchemaAdapter(StrictOpenAiLikeProfile);

        var result1 = adapter1.Adapt(canonical, StrictPlan);
        var result2 = adapter2.Adapt(canonical, StrictPlan);

        result1.AdaptedSchema["marker1"] = true;
        result2.AdaptedSchema["marker2"] = true;

        Assert.Multiple(() =>
        {
            Assert.That(result1.AdaptedSchema["marker2"], Is.Null,
                "Result 2 mutation must not affect result 1");
            Assert.That(result2.AdaptedSchema["marker1"], Is.Null,
                "Result 1 mutation must not affect result 2");
            Assert.That(canonical["marker1"], Is.Null,
                "Original must not be affected by result 1");
            Assert.That(canonical["marker2"], Is.Null,
                "Original must not be affected by result 2");
        });
    }

    // --- Permissive profile ---

    [Test]
    public void Adapt_PermissiveProfile_PurchaseOrder_IsCompatible()
    {
        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.PurchaseOrderSchema)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True);
            Assert.That(result.Issues, Is.Empty);
        });
    }

    [Test]
    public void Adapt_PermissiveProfile_CompanySchemaWithLocalRef_IsCompatible()
    {
        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.CompanySchemaWithLocalRef)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True);
            Assert.That(result.Issues, Is.Empty);
        });
    }

    [Test]
    public void Adapt_PermissiveProfile_NullabilitySchema_IsCompatible()
    {
        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.NullabilitySchema)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True);
            Assert.That(result.Issues, Is.Empty);
        });
    }

    [Test]
    public void Adapt_PermissiveProfile_TaggedRootChoiceSchema_IsCompatible()
    {
        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.TaggedRootChoiceSchema)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True);
            Assert.That(result.Issues, Is.Empty);
        });
    }

    [Test]
    public void Adapt_PermissiveProfile_TaggedPropertyChoiceSchema_IsCompatible()
    {
        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True);
            Assert.That(result.Issues, Is.Empty);
        });
    }

    // --- Strict OpenAI-like profile ---

    [Test]
    public void Adapt_StrictProfile_PurchaseOrder_IsCompatible()
    {
        var adapter = new SchemaAdapter(StrictOpenAiLikeProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.PurchaseOrderSchema)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True);
            Assert.That(result.Issues, Is.Empty);
        });
    }

    [Test]
    public void Adapt_StrictProfile_NullabilitySchema_ReportsOptionalProperty()
    {
        var adapter = new SchemaAdapter(StrictOpenAiLikeProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.NullabilitySchema)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues, Has.Count.EqualTo(1));
            Assert.That(result.Issues[0].InstancePath, Is.EqualTo(""));
            Assert.That(result.Issues[0].Keyword, Is.EqualTo("required"));
            Assert.That(result.Issues[0].Message, Does.Contain("optionalCount"));
        });
    }

    // --- No anyOf support ---

    [Test]
    public void Adapt_NoAnyOf_NullabilitySchema_ReportsNullableAnyOf()
    {
        var adapter = new SchemaAdapter(NoAnyOfProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.NullabilitySchema)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "anyOf" &&
                i.InstancePath.Contains("requiredNullable")), Is.True);
        });
    }

    [Test]
    public void Adapt_NoAnyOf_TaggedRootChoiceSchema_ReportsIncompatibility()
    {
        var adapter = new SchemaAdapter(NoAnyOfProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.TaggedRootChoiceSchema)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i => i.Keyword == "anyOf"), Is.True);
        });
    }

    [Test]
    public void Adapt_NoAnyOf_TaggedPropertyChoiceSchema_ReportsNestedPaymentAnyOf()
    {
        var adapter = new SchemaAdapter(NoAnyOfProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "anyOf" &&
                i.InstancePath.Contains("payment")), Is.True,
                "Must report the nested payment/anyOf path");
        });
    }

    // --- No $ref support ---

    [Test]
    public void Adapt_NoRef_CompanySchema_ReportsRefUsage()
    {
        var adapter = new SchemaAdapter(NoRefProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.CompanySchemaWithLocalRef)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i => i.Keyword == "$ref"), Is.True);
            Assert.That(result.Issues.Any(i => i.Message.Contains("#/$defs/Address")), Is.True);
        });
    }

    // --- No const support (equivalent rewrite) ---

    [Test]
    public void Adapt_NoConst_TaggedRootChoice_RewritesConstToEnum()
    {
        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.TaggedRootChoiceSchema)!, StrictPlan);

        Assert.That(result.IsCompatible, Is.True,
            "const → enum is an equivalent rewrite, should be compatible");

        var anyOfArray = result.AdaptedSchema["anyOf"]!.AsArray();
        var firstBranch = anyOfArray[0]!.AsObject();

        var actionNode = firstBranch["properties"]!["action"]!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That(actionNode.ContainsKey("const"), Is.False,
                "const should have been removed");
            var enumArray = actionNode["enum"]!.AsArray();
            Assert.That(enumArray, Has.Count.EqualTo(1));
            Assert.That(enumArray[0]!.GetValue<string>(), Is.EqualTo("lookup"));
        });
    }

    [Test]
    public void Adapt_NoConst_TaggedPropertyChoice_RewritesNestedConstToEnum()
    {
        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema)!, StrictPlan);

        Assert.That(result.IsCompatible, Is.True);

        var payment = result.AdaptedSchema["properties"]!["payment"]!;
        var creditBranch = payment["anyOf"]![0]!.AsObject();
        var methodNode = creditBranch["properties"]!["method"]!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That(methodNode.ContainsKey("const"), Is.False);
            var enumArray = methodNode["enum"]!.AsArray();
            Assert.That(enumArray[0]!.GetValue<string>(), Is.EqualTo("credit"));
        });
    }

    // --- additionalProperties enforcement ---

    [Test]
    public void Adapt_RequiresAdditionalPropertiesFalse_ObjectMissingIt_Reports()
    {
        var schemaJson = """
            {
                "type": "object",
                "properties": {
                    "name": { "type": "string" }
                },
                "required": ["name"]
            }
            """;

        var profile = new SchemaCapabilityProfile
        {
            RequiresAdditionalPropertiesFalse = true
        };
        var adapter = new SchemaAdapter(profile);
        var result = adapter.Adapt(JsonNode.Parse(schemaJson)!, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues[0].Keyword, Is.EqualTo("additionalProperties"));
            Assert.That(result.Issues[0].InstancePath, Is.EqualTo(""));
        });
    }

    // --- Constructor guard ---

    [Test]
    public void Constructor_NullProfile_Throws()
    {
        Assert.That(() => new SchemaAdapter(null!),
            Throws.TypeOf<ArgumentNullException>());
    }

    [Test]
    public void Adapt_NullSchema_Throws()
    {
        var adapter = new SchemaAdapter(PermissiveProfile);
        Assert.That(() => adapter.Adapt(null!, StrictPlan),
            Throws.TypeOf<ArgumentNullException>());
    }

    [Test]
    public void Adapt_NullPlan_Throws()
    {
        var adapter = new SchemaAdapter(PermissiveProfile);
        Assert.That(() => adapter.Adapt(JsonNode.Parse("{}")!, null!),
            Throws.TypeOf<ArgumentNullException>());
    }

    // --- Same canonical input reused across profiles ---

    [Test]
    public void Adapt_SameCanonicalInput_AcrossMultipleProfiles_AllIndependent()
    {
        var canonical = JsonNode.Parse(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema)!;
        var originalJson = canonical.ToJsonString();

        var permissiveAdapter = new SchemaAdapter(PermissiveProfile);
        var noAnyOfAdapter = new SchemaAdapter(NoAnyOfProfile);
        var noConstAdapter = new SchemaAdapter(NoConstProfile);
        var noRefAdapter = new SchemaAdapter(NoRefProfile);

        var r1 = permissiveAdapter.Adapt(canonical, StrictPlan);
        var r2 = noAnyOfAdapter.Adapt(canonical, StrictPlan);
        var r3 = noConstAdapter.Adapt(canonical, StrictPlan);
        var r4 = noRefAdapter.Adapt(canonical, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(canonical.ToJsonString(), Is.EqualTo(originalJson),
                "Original must remain untouched after all adaptations");

            Assert.That(r1.IsCompatible, Is.True, "Permissive profile");
            Assert.That(r2.IsCompatible, Is.False, "No-anyOf profile should report issues");
            Assert.That(r3.IsCompatible, Is.True, "No-const rewrites are equivalent");
            Assert.That(r4.IsCompatible, Is.True, "No-ref profile — schema has no $ref");
        });
    }

    // --- Nested identifier/payload pairing ---

    [Test]
    public void Adapt_TaggedPropertyChoice_NestedIdentifierPayloadPairing()
    {
        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(
            JsonNode.Parse(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema)!, StrictPlan);

        var payment = result.AdaptedSchema["properties"]!["payment"]!;
        var anyOf = payment["anyOf"]!.AsArray();

        Assert.That(anyOf, Has.Count.EqualTo(2));

        var creditBranch = anyOf[0]!.AsObject();
        var bankBranch = anyOf[1]!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That(creditBranch["properties"]!["method"]!["const"]!.GetValue<string>(),
                Is.EqualTo("credit"), "Credit branch identifier");
            Assert.That(creditBranch["properties"]!["cardLast4"], Is.Not.Null,
                "Credit branch payload property");

            Assert.That(bankBranch["properties"]!["method"]!["const"]!.GetValue<string>(),
                Is.EqualTo("bank"), "Bank branch identifier");
            Assert.That(bankBranch["properties"]!["routingNumber"], Is.Not.Null,
                "Bank branch payload property");
        });
    }

    // --- OrderWithStatusSchema (enum, no special constructs) ---

    [Test]
    public void Adapt_AllProfiles_OrderWithStatusSchema()
    {
        var canonical = JsonNode.Parse(CanonicalSchemaFixtures.OrderWithStatusSchema)!;

        var permissive = new SchemaAdapter(PermissiveProfile).Adapt(canonical, StrictPlan);
        var strict = new SchemaAdapter(StrictOpenAiLikeProfile).Adapt(canonical, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(permissive.IsCompatible, Is.True);
            Assert.That(strict.IsCompatible, Is.True);
        });
    }
}
