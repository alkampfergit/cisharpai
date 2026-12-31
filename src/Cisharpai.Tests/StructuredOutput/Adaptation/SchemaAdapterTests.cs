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

    // --- Finding 1: const/enum intersection ---

    [Test]
    public void Adapt_NoConst_ConstInEnum_RewritesToIntersection()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "status": {
                        "const": "active",
                        "enum": ["active", "inactive", "deleted"]
                    }
                },
                "required": ["status"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True);
            var statusNode = result.AdaptedSchema["properties"]!["status"]!.AsObject();
            Assert.That(statusNode.ContainsKey("const"), Is.False);
            var enumArray = statusNode["enum"]!.AsArray();
            Assert.That(enumArray, Has.Count.EqualTo(1));
            Assert.That(enumArray[0]!.GetValue<string>(), Is.EqualTo("active"));
        });
    }

    [Test]
    public void Adapt_NoConst_ConstNotInEnum_ReportsIncompatibility()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "status": {
                        "const": "archived",
                        "enum": ["active", "inactive", "deleted"]
                    }
                },
                "required": ["status"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "const" &&
                i.Message.Contains("not included in the existing enum")), Is.True);
        });
    }

    // --- Finding 2: schema-valued additionalProperties traversal ---

    [Test]
    public void Adapt_SchemaValuedAdditionalProperties_TraversesNestedSchema()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "name": { "type": "string" }
                },
                "required": ["name"],
                "additionalProperties": {
                    "type": "object",
                    "properties": {
                        "tag": { "$ref": "#/$defs/Tag" }
                    },
                    "required": ["tag"],
                    "additionalProperties": false
                },
                "$defs": {
                    "Tag": {
                        "type": "object",
                        "properties": {
                            "label": { "type": "string" }
                        },
                        "required": ["label"],
                        "additionalProperties": false
                    }
                }
            }
            """)!;

        var adapter = new SchemaAdapter(NoRefProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "$ref" &&
                i.InstancePath.Contains("additionalProperties")), Is.True);
        });
    }

    [Test]
    public void Adapt_SchemaValuedAdditionalProperties_WithAnyOf_Reports()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "id": { "type": "string" }
                },
                "required": ["id"],
                "additionalProperties": {
                    "anyOf": [
                        { "type": "string" },
                        { "type": "integer" }
                    ]
                }
            }
            """)!;

        var adapter = new SchemaAdapter(NoAnyOfProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "anyOf" &&
                i.InstancePath.Contains("additionalProperties")), Is.True);
        });
    }

    // --- Finding 3: JSON Pointer escaping ---

    [Test]
    public void Adapt_PropertyNameWithTilde_EscapedInPath()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "a~b": { "$ref": "#/$defs/X" }
                },
                "required": ["a~b"],
                "additionalProperties": false,
                "$defs": {
                    "X": {
                        "type": "object",
                        "properties": { "v": { "type": "string" } },
                        "required": ["v"],
                        "additionalProperties": false
                    }
                }
            }
            """)!;

        var adapter = new SchemaAdapter(NoRefProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.InstancePath.Contains("a~0b")), Is.True,
                "Tilde in property name must be escaped as ~0");
        });
    }

    [Test]
    public void Adapt_PropertyNameWithSlash_EscapedInPath()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "x/y": { "$ref": "#/$defs/Z" }
                },
                "required": ["x/y"],
                "additionalProperties": false,
                "$defs": {
                    "Z": {
                        "type": "object",
                        "properties": { "v": { "type": "string" } },
                        "required": ["v"],
                        "additionalProperties": false
                    }
                }
            }
            """)!;

        var adapter = new SchemaAdapter(NoRefProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.InstancePath.Contains("x~1y")), Is.True,
                "Slash in property name must be escaped as ~1");
        });
    }

    [Test]
    public void Adapt_DefinitionNameWithSpecialChars_EscapedInPath()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "ref": { "$ref": "#/$defs/My~Type/V1" }
                },
                "required": ["ref"],
                "additionalProperties": false,
                "$defs": {
                    "My~Type/V1": {
                        "type": "object",
                        "properties": {
                            "value": { "type": "string" }
                        },
                        "required": ["value"]
                    }
                }
            }
            """)!;

        var profile = new SchemaCapabilityProfile
        {
            RequiresAdditionalPropertiesFalse = true
        };
        var adapter = new SchemaAdapter(profile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.InstancePath.Contains("$defs/My~0Type~1V1")), Is.True,
                "Definition name must escape ~ to ~0 and / to ~1");
        });
    }

    // --- Finding 4: SupportsAnyOf=false catches nullable anyOf ---

    [Test]
    public void Adapt_NoAnyOf_NullableAnyOfPattern_ReportsAnyOfNotNullable()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": {
                        "anyOf": [
                            { "type": "string" },
                            { "type": "null" }
                        ]
                    }
                },
                "required": ["value"],
                "additionalProperties": false
            }
            """)!;

        var noAnyOfButNullableOk = new SchemaCapabilityProfile
        {
            SupportsAnyOf = false,
            SupportsNullableAnyOf = true
        };
        var adapter = new SchemaAdapter(noAnyOfButNullableOk);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "anyOf" &&
                i.Message == "Provider does not support anyOf."), Is.True,
                "SupportsAnyOf=false must block all anyOf, even nullable patterns");
        });
    }

    [Test]
    public void Adapt_SupportsAnyOfTrue_NullableAnyOfFalse_ReportsNullablePattern()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": {
                        "anyOf": [
                            { "type": "string" },
                            { "type": "null" }
                        ]
                    }
                },
                "required": ["value"],
                "additionalProperties": false
            }
            """)!;

        var profile = new SchemaCapabilityProfile
        {
            SupportsAnyOf = true,
            SupportsNullableAnyOf = false
        };
        var adapter = new SchemaAdapter(profile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "anyOf" &&
                i.Message.Contains("nullable anyOf")), Is.True);
        });
    }

    // --- Finding 5: array-valued type and implicit object schemas ---

    [Test]
    public void Adapt_ArrayValuedType_DoesNotThrow()
    {
        var schema = JsonNode.Parse("""
            {
                "type": ["string", "null"]
            }
            """)!;

        var adapter = new SchemaAdapter(StrictOpenAiLikeProfile);

        Assert.DoesNotThrow(() => adapter.Adapt(schema, StrictPlan));
    }

    [Test]
    public void Adapt_ArrayValuedTypeIncludingObject_AppliesObjectChecks()
    {
        var schema = JsonNode.Parse("""
            {
                "type": ["object", "null"],
                "properties": {
                    "name": { "type": "string" }
                },
                "required": ["name"]
            }
            """)!;

        var profile = new SchemaCapabilityProfile
        {
            RequiresAdditionalPropertiesFalse = true
        };
        var adapter = new SchemaAdapter(profile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "additionalProperties"), Is.True,
                "Object checks must apply when type array includes 'object'");
        });
    }

    [Test]
    public void Adapt_ImplicitObjectSchema_NoTypeButHasProperties_AppliesObjectChecks()
    {
        var schema = JsonNode.Parse("""
            {
                "properties": {
                    "name": { "type": "string" }
                },
                "required": ["name"]
            }
            """)!;

        var profile = new SchemaCapabilityProfile
        {
            RequiresAdditionalPropertiesFalse = true
        };
        var adapter = new SchemaAdapter(profile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "additionalProperties"), Is.True,
                "Object checks must apply to implicit object schemas without explicit type");
        });
    }

    [Test]
    public void Adapt_ArrayValuedType_NoObjectInArray_SkipsObjectChecks()
    {
        var schema = JsonNode.Parse("""
            {
                "type": ["string", "integer"]
            }
            """)!;

        var profile = new SchemaCapabilityProfile
        {
            RequiresAdditionalPropertiesFalse = true
        };
        var adapter = new SchemaAdapter(profile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True);
            Assert.That(result.Issues, Is.Empty,
                "Non-object type array should not trigger object checks");
        });
    }

    // --- Round 2 Finding 1: JSON Schema value equality in const/enum intersection ---

    [Test]
    public void Adapt_NoConst_ConstIntegerMatchesDecimalInEnum_RewritesToIntersection()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "code": {
                        "const": 1,
                        "enum": [1.0, 2.0, 3.0]
                    }
                },
                "required": ["code"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True,
                "1 and 1.0 are equal in JSON Schema — must rewrite");
            var codeNode = result.AdaptedSchema["properties"]!["code"]!.AsObject();
            Assert.That(codeNode.ContainsKey("const"), Is.False);
            var enumArray = codeNode["enum"]!.AsArray();
            Assert.That(enumArray, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void Adapt_NoConst_ConstObjectMatchesReorderedObjectInEnum_RewritesToIntersection()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "meta": {
                        "const": {"b": 2, "a": 1},
                        "enum": [{"a": 1, "b": 2}, {"c": 3}]
                    }
                },
                "required": ["meta"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True,
                "Reordered object properties must be recognized as equal");
            var metaNode = result.AdaptedSchema["properties"]!["meta"]!.AsObject();
            Assert.That(metaNode.ContainsKey("const"), Is.False);
            var enumArray = metaNode["enum"]!.AsArray();
            Assert.That(enumArray, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void Adapt_NoConst_ConstGenuinelyDisjointFromEnum_ReportsIncompatibility()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "code": {
                        "const": 42,
                        "enum": [1.0, 2.0, 3.0]
                    }
                },
                "required": ["code"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False,
                "42 is not in [1.0, 2.0, 3.0] — must report incompatibility");
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "const" &&
                i.Message.Contains("not included in the existing enum")), Is.True);
        });
    }

    // --- Round 4: exact JSON number comparison without decimal rounding ---

    [Test]
    public void Adapt_NoConst_TinyConstWithZeroInEnum_ReportsIncompatibility()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "precision": {
                        "const": 1e-29,
                        "enum": [0]
                    }
                },
                "required": ["precision"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False,
                "1e-29 and 0 are distinct — must report incompatibility");
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "const" &&
                i.Message.Contains("not included in the existing enum")), Is.True);
        });
    }

    [Test]
    public void Adapt_NoConst_DistinctHighPrecisionNumbers_ReportsIncompatibility()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": {
                        "const": 1.00000000000000000001,
                        "enum": [1.00000000000000000002]
                    }
                },
                "required": ["value"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False,
                "High-precision distinct numbers must not be rounded to equal");
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "const" &&
                i.Message.Contains("not included in the existing enum")), Is.True);
        });
    }

    [Test]
    public void Adapt_NoConst_EquivalentSpellings_RewritesToIntersection()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": {
                        "const": 1e-29,
                        "enum": [10e-30, 42]
                    }
                },
                "required": ["value"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True,
                "1e-29 and 10e-30 are mathematically equal — must rewrite");
            var node = result.AdaptedSchema["properties"]!["value"]!.AsObject();
            Assert.That(node.ContainsKey("const"), Is.False);
            var enumArray = node["enum"]!.AsArray();
            Assert.That(enumArray, Has.Count.EqualTo(1));
        });
    }

    // --- Round 4b: zero significand normalization ---

    [Test]
    public void Adapt_NoConst_ZeroMatchesZeroPointZero_RewritesToEnum()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": {
                        "const": 0,
                        "enum": [0.0]
                    }
                },
                "required": ["value"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True,
                "0 and 0.0 are mathematically equal — must rewrite");
            var node = result.AdaptedSchema["properties"]!["value"]!.AsObject();
            Assert.That(node.ContainsKey("const"), Is.False);
            var enumArray = node["enum"]!.AsArray();
            Assert.That(enumArray, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void Adapt_NoConst_NegativeZeroMatchesZero_RewritesToEnum()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": {
                        "const": -0.0,
                        "enum": [0]
                    }
                },
                "required": ["value"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True,
                "-0.0 and 0 are mathematically equal — must rewrite");
            var node = result.AdaptedSchema["properties"]!["value"]!.AsObject();
            Assert.That(node.ContainsKey("const"), Is.False);
            var enumArray = node["enum"]!.AsArray();
            Assert.That(enumArray, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void Adapt_NoConst_ZeroWithExponent_MatchesZero_RewritesToEnum()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": {
                        "const": 0e12,
                        "enum": [0]
                    }
                },
                "required": ["value"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True,
                "0e12 and 0 are mathematically equal — must rewrite");
            var node = result.AdaptedSchema["properties"]!["value"]!.AsObject();
            Assert.That(node.ContainsKey("const"), Is.False);
            var enumArray = node["enum"]!.AsArray();
            Assert.That(enumArray, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void Adapt_NoConst_TinyConstWithZeroInEnum_StillReportsIncompatibility()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "precision": {
                        "const": 1e-29,
                        "enum": [0]
                    }
                },
                "required": ["precision"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(NoConstProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False,
                "1e-29 and 0 are distinct — must still report incompatibility after zero fix");
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "const" &&
                i.Message.Contains("not included in the existing enum")), Is.True);
        });
    }

    // --- Round 2 Finding 2: multi-branch nullable anyOf detection ---

    [Test]
    public void Adapt_SupportsAnyOfTrue_NullableAnyOfFalse_ThreeBranchUnion_ReportsIncompatibility()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": {
                        "anyOf": [
                            { "type": "string" },
                            { "type": "integer" },
                            { "type": "null" }
                        ]
                    }
                },
                "required": ["value"],
                "additionalProperties": false
            }
            """)!;

        var profile = new SchemaCapabilityProfile
        {
            SupportsAnyOf = true,
            SupportsNullableAnyOf = false
        };
        var adapter = new SchemaAdapter(profile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False,
                "string/integer/null union must be detected as nullable anyOf");
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "anyOf" &&
                i.Message.Contains("nullable anyOf")), Is.True);
        });
    }

    [Test]
    public void Adapt_SupportsAnyOfTrue_NullableAnyOfFalse_NonNullableMultiBranch_IsCompatible()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": {
                        "anyOf": [
                            { "type": "string" },
                            { "type": "integer" },
                            { "type": "boolean" }
                        ]
                    }
                },
                "required": ["value"],
                "additionalProperties": false
            }
            """)!;

        var profile = new SchemaCapabilityProfile
        {
            SupportsAnyOf = true,
            SupportsNullableAnyOf = false
        };
        var adapter = new SchemaAdapter(profile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True,
                "string/integer/boolean union has no null branch — no incompatibility");
            Assert.That(result.Issues, Is.Empty);
        });
    }

    // --- Canonical input unchanged after all fixes ---

    [Test]
    public void Adapt_AllFixedScenarios_CanonicalInputUnchanged()
    {
        var canonical = JsonNode.Parse(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema)!;
        var originalJson = canonical.ToJsonString();

        _ = new SchemaAdapter(NoConstProfile).Adapt(canonical, StrictPlan);
        _ = new SchemaAdapter(NoAnyOfProfile).Adapt(canonical, StrictPlan);
        _ = new SchemaAdapter(NoRefProfile).Adapt(canonical, StrictPlan);

        Assert.That(canonical.ToJsonString(), Is.EqualTo(originalJson),
            "Canonical input must remain unchanged after all adaptations");
    }

    // --- Round 3: Unsupported keyword detection ---

    [Test]
    public void Adapt_RootUnsupportedKeyword_ReportsIncompatibility()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "integer",
                "minimum": 0
            }
            """)!;

        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "minimum" &&
                i.SchemaPath == "/minimum" &&
                i.Message.Contains("not recognized")), Is.True,
                "Root-level unsupported keyword must be reported");
        });
    }

    [Test]
    public void Adapt_NestedUnsupportedKeyword_ReportsWithCorrectPath()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "age": {
                        "type": "integer",
                        "minimum": 0,
                        "maximum": 150
                    }
                },
                "required": ["age"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "minimum" &&
                i.SchemaPath == "/properties/age/minimum"), Is.True,
                "Nested unsupported keyword must report the full path");
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "maximum" &&
                i.SchemaPath == "/properties/age/maximum"), Is.True,
                "Both unsupported keywords must be reported");
        });
    }

    [Test]
    public void Adapt_PropertyNamedMinimum_RemainsValid()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "minimum": { "type": "integer" }
                },
                "required": ["minimum"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True,
                "A property named 'minimum' is a property name, not a schema keyword");
            Assert.That(result.Issues, Is.Empty);
        });
    }

    [Test]
    public void Adapt_DefinitionNamedAfterUnsupportedKeyword_RemainsValid()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "value": { "$ref": "#/$defs/minimum" }
                },
                "required": ["value"],
                "additionalProperties": false,
                "$defs": {
                    "minimum": {
                        "type": "integer"
                    }
                }
            }
            """)!;

        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True,
                "A definition named 'minimum' is a definition name, not a schema keyword");
            Assert.That(result.Issues, Is.Empty);
        });
    }

    [Test]
    public void Adapt_LiteralDataInConstWithUnsupportedKeyNames_RemainsValid()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "config": {
                        "const": { "minimum": 0, "pattern": ".*" }
                    }
                },
                "required": ["config"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True,
                "Keys inside const literal data must not be treated as schema keywords");
            Assert.That(result.Issues, Is.Empty);
        });
    }

    [Test]
    public void Adapt_LiteralDataInDefaultWithUnsupportedKeyNames_RemainsValid()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "config": {
                        "type": "object",
                        "default": { "minimum": 10, "maxLength": 255 },
                        "properties": {
                            "value": { "type": "integer" }
                        },
                        "required": ["value"],
                        "additionalProperties": false
                    }
                },
                "required": ["config"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.True,
                "Keys inside default literal data must not be treated as schema keywords");
            Assert.That(result.Issues, Is.Empty);
        });
    }

    [Test]
    public void Adapt_UnsupportedKeyword_PreservesOriginalSchema()
    {
        var original = JsonNode.Parse("""
            {
                "type": "integer",
                "minimum": 0
            }
            """)!;
        var originalJson = original.ToJsonString();

        var adapter = new SchemaAdapter(PermissiveProfile);
        _ = adapter.Adapt(original, StrictPlan);

        Assert.That(original.ToJsonString(), Is.EqualTo(originalJson),
            "Original schema must not be modified when unsupported keywords are found");
    }

    [Test]
    public void Adapt_MultipleUnsupportedKeywords_ReportsAll()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "string",
                "minLength": 1,
                "maxLength": 100,
                "pattern": "^[a-z]+$"
            }
            """)!;

        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues, Has.Count.EqualTo(3));
            Assert.That(result.Issues.Select(i => i.Keyword),
                Is.EquivalentTo(new[] { "minLength", "maxLength", "pattern" }));
        });
    }

    [Test]
    public void Adapt_UnsupportedKeywordWithSpecialChars_EscapedInPath()
    {
        var schema = JsonNode.Parse("""
            {
                "type": "object",
                "properties": {
                    "x/y": {
                        "type": "integer",
                        "minimum": 0
                    }
                },
                "required": ["x/y"],
                "additionalProperties": false
            }
            """)!;

        var adapter = new SchemaAdapter(PermissiveProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "minimum" &&
                i.SchemaPath == "/properties/x~1y/minimum"), Is.True,
                "Path must escape / in property name before appending keyword");
        });
    }

    // --- anyOf branch traversal when anyOf is disabled ---

    [Test]
    public void Adapt_NoAnyOf_NestedMinimum_StillDetected()
    {
        var schema = JsonNode.Parse("""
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

        var adapter = new SchemaAdapter(NoAnyOfProfile);
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i => i.Keyword == "anyOf"), Is.True,
                "anyOf itself should be reported as unsupported");
            Assert.That(result.Issues.Any(i => i.Keyword == "minimum"), Is.True,
                "minimum inside anyOf branch must still be detected even when anyOf is disabled");
        });
    }

    [Test]
    public void Adapt_NullableAnyOfDisabled_NestedMinimum_StillDetected()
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
        var result = adapter.Adapt(schema, StrictPlan);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsCompatible, Is.False);
            Assert.That(result.Issues.Any(i =>
                i.Keyword == "anyOf" &&
                i.Message.Contains("nullable anyOf")), Is.True,
                "nullable anyOf should be reported as unsupported");
            Assert.That(result.Issues.Any(i => i.Keyword == "minimum"), Is.True,
                "minimum inside nullable anyOf branch must still be detected");
        });
    }
}
