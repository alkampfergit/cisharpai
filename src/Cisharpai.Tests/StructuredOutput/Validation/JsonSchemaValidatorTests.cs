using System.Text.Json;
using System.Text.Json.Nodes;
using Cisharpai.StructuredOutput.Contracts;
using Cisharpai.StructuredOutput.Validation;
using Cisharpai.Tests.StructuredOutput.Fixtures;

namespace Cisharpai.Tests.StructuredOutput.Validation;

[TestFixture]
public class JsonSchemaValidatorTests
{
    private JsonSchemaValidator _validator = null!;

    [SetUp]
    public void SetUp() => _validator = new JsonSchemaValidator();

    private IReadOnlyList<ValidationDiagnostic> Validate(string json, string schema)
    {
        using var doc = JsonDocument.Parse(json);
        var schemaNode = JsonNode.Parse(schema)!;
        return _validator.Validate(doc.RootElement.Clone(), schemaNode);
    }

    // ===== Valid samples produce zero diagnostics =====

    [Test]
    public void ValidPurchaseOrder_NoDiagnostics()
    {
        var result = Validate(
            FixtureJsonSamples.ValidPurchaseOrder,
            CanonicalSchemaFixtures.PurchaseOrderSchema);

        Assert.That(result, Is.Empty);
    }

    [Test]
    public void ValidCompany_NoDiagnostics()
    {
        var result = Validate(
            FixtureJsonSamples.ValidCompany,
            CanonicalSchemaFixtures.CompanySchemaWithLocalRef);

        Assert.That(result, Is.Empty);
    }

    [Test]
    public void CompanyNullBilling_NoDiagnostics()
    {
        var result = Validate(
            FixtureJsonSamples.CompanyNullBilling,
            CanonicalSchemaFixtures.CompanySchemaWithLocalRef);

        Assert.That(result, Is.Empty);
    }

    [Test]
    public void NullabilityAllPresent_NoDiagnostics()
    {
        var result = Validate(
            FixtureJsonSamples.NullabilityAllPresent,
            CanonicalSchemaFixtures.NullabilitySchema);

        Assert.That(result, Is.Empty);
    }

    [Test]
    public void NullabilityOptionalOmitted_NoDiagnostics()
    {
        var result = Validate(
            FixtureJsonSamples.NullabilityOptionalOmitted,
            CanonicalSchemaFixtures.NullabilitySchema);

        Assert.That(result, Is.Empty);
    }

    [Test]
    public void ValidOrderStatus_NoDiagnostics()
    {
        var result = Validate(
            FixtureJsonSamples.ValidOrderStatus,
            CanonicalSchemaFixtures.OrderWithStatusSchema);

        Assert.That(result, Is.Empty);
    }

    [Test]
    public void TaggedRootChoiceLookup_NoDiagnostics()
    {
        var result = Validate(
            FixtureJsonSamples.TaggedRootChoiceLookup,
            CanonicalSchemaFixtures.TaggedRootChoiceSchema);

        Assert.That(result, Is.Empty);
    }

    [Test]
    public void TaggedRootChoiceCancel_NoDiagnostics()
    {
        var result = Validate(
            FixtureJsonSamples.TaggedRootChoiceCancel,
            CanonicalSchemaFixtures.TaggedRootChoiceSchema);

        Assert.That(result, Is.Empty);
    }

    [Test]
    public void TaggedPropertyChoiceCredit_NoDiagnostics()
    {
        var result = Validate(
            FixtureJsonSamples.TaggedPropertyChoiceCredit,
            CanonicalSchemaFixtures.TaggedPropertyChoiceSchema);

        Assert.That(result, Is.Empty);
    }

    [Test]
    public void TaggedPropertyChoiceBank_NoDiagnostics()
    {
        var result = Validate(
            FixtureJsonSamples.TaggedPropertyChoiceBank,
            CanonicalSchemaFixtures.TaggedPropertyChoiceSchema);

        Assert.That(result, Is.Empty);
    }

    // ===== Type mismatch =====

    [Test]
    public void InvalidQuantity_ReportsTypeMismatch()
    {
        var result = Validate(
            FixtureJsonSamples.InvalidQuantityPurchaseOrder,
            CanonicalSchemaFixtures.PurchaseOrderSchema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        var typeDiag = result.First(d => d.Keyword == "type");
        Assert.Multiple(() =>
        {
            Assert.That(typeDiag.InstancePath, Is.EqualTo("/items/0/quantity"));
            Assert.That(typeDiag.Message, Does.Contain("integer"));
            Assert.That(typeDiag.Message, Does.Contain("string"));
        });
    }

    [Test]
    public void StringWhereNumberExpected_ReportsTypeMismatch()
    {
        var schema = """{ "type": "object", "properties": { "age": { "type": "number" } }, "required": ["age"] }""";
        var json = """{ "age": "twenty" }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        Assert.That(result[0].Keyword, Is.EqualTo("type"));
        Assert.That(result[0].InstancePath, Is.EqualTo("/age"));
    }

    [Test]
    public void BooleanTypeValidation_TrueIsValid()
    {
        var schema = """{ "type": "object", "properties": { "flag": { "type": "boolean" } }, "required": ["flag"] }""";
        var json = """{ "flag": true }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty);
    }

    [Test]
    public void BooleanTypeValidation_StringIsInvalid()
    {
        var schema = """{ "type": "object", "properties": { "flag": { "type": "boolean" } }, "required": ["flag"] }""";
        var json = """{ "flag": "yes" }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].Keyword, Is.EqualTo("type"));
    }

    [Test]
    public void IntegerAcceptsWholeNumber()
    {
        var schema = """{ "type": "object", "properties": { "count": { "type": "integer" } }, "required": ["count"] }""";
        var json = """{ "count": 5 }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty);
    }

    [Test]
    public void IntegerRejectsDecimal()
    {
        var schema = """{ "type": "object", "properties": { "count": { "type": "integer" } }, "required": ["count"] }""";
        var json = """{ "count": 5.5 }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].Keyword, Is.EqualTo("type"));
    }

    // ===== Required fields =====

    [Test]
    public void MissingRequiredField_ReportsRequired()
    {
        var result = Validate(
            FixtureJsonSamples.MissingFieldPurchaseOrder,
            CanonicalSchemaFixtures.PurchaseOrderSchema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        var reqDiag = result.First(d => d.Keyword == "required");
        Assert.Multiple(() =>
        {
            Assert.That(reqDiag.InstancePath, Is.EqualTo("/customer"));
            Assert.That(reqDiag.Message, Does.Contain("email"));
        });
    }

    [Test]
    public void NullabilityMissingRequired_ReportsMultipleMissing()
    {
        var result = Validate(
            FixtureJsonSamples.NullabilityMissingRequired,
            CanonicalSchemaFixtures.NullabilitySchema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(2));
        var missingNames = result
            .Where(d => d.Keyword == "required")
            .Select(d => d.Message)
            .ToList();
        Assert.That(missingNames, Has.Some.Contains("required"));
        Assert.That(missingNames, Has.Some.Contains("requiredNullable"));
    }

    // ===== Nullable fields =====

    [Test]
    public void NullInNonNullableField_ReportsTypeMismatch()
    {
        var result = Validate(
            FixtureJsonSamples.NullabilityWrongNull,
            CanonicalSchemaFixtures.NullabilitySchema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        var typeDiag = result.First(d => d.Keyword == "type");
        Assert.That(typeDiag.InstancePath, Is.EqualTo("/required"));
    }

    [Test]
    public void NullInNullableAnyOfField_NoDiagnostics()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "value": {
                        "anyOf": [
                            { "type": "integer" },
                            { "type": "null" }
                        ]
                    }
                },
                "required": ["value"]
            }
            """;
        var result = Validate("""{ "value": null }""", schema);
        Assert.That(result, Is.Empty);
    }

    // ===== Additional properties =====

    [Test]
    public void ExtraProperty_ReportsAdditionalProperties()
    {
        var result = Validate(
            FixtureJsonSamples.ExtraPropertyPurchaseOrder,
            CanonicalSchemaFixtures.PurchaseOrderSchema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        var apDiag = result.First(d => d.Keyword == "additionalProperties");
        Assert.Multiple(() =>
        {
            Assert.That(apDiag.InstancePath, Is.EqualTo("/internalNote"));
            Assert.That(apDiag.Message, Does.Contain("internalNote"));
        });
    }

    // ===== Enum =====

    [Test]
    public void UnknownEnumValue_ReportsEnumMismatch()
    {
        var result = Validate(
            FixtureJsonSamples.UnknownEnumValue,
            CanonicalSchemaFixtures.OrderWithStatusSchema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        var enumDiag = result.First(d => d.Keyword == "enum");
        Assert.Multiple(() =>
        {
            Assert.That(enumDiag.InstancePath, Is.EqualTo("/status"));
            Assert.That(enumDiag.Message, Does.Contain("Returned"));
        });
    }

    // ===== Const =====

    [Test]
    public void ConstMatch_NoDiagnostics()
    {
        var schema = """
            { "type": "object", "properties": { "action": { "const": "lookup" } }, "required": ["action"] }
            """;
        var json = """{ "action": "lookup" }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty);
    }

    [Test]
    public void ConstMismatch_ReportsConst()
    {
        var schema = """
            { "type": "object", "properties": { "action": { "const": "lookup" } }, "required": ["action"] }
            """;
        var json = """{ "action": "cancel" }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].Keyword, Is.EqualTo("const"));
    }

    // ===== AnyOf / tagged choices =====

    [Test]
    public void TaggedRootChoiceUnknownTag_ReportsAnyOfMismatch()
    {
        var result = Validate(
            FixtureJsonSamples.TaggedRootChoiceUnknownTag,
            CanonicalSchemaFixtures.TaggedRootChoiceSchema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        var anyOfDiag = result.First(d => d.Keyword == "anyOf");
        Assert.That(anyOfDiag.InstancePath, Is.EqualTo(""));
    }

    [Test]
    public void TaggedPropertyChoiceWrongTag_ReportsAnyOfMismatch()
    {
        var result = Validate(
            FixtureJsonSamples.TaggedPropertyChoiceWrongTag,
            CanonicalSchemaFixtures.TaggedPropertyChoiceSchema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
    }

    // ===== Local $ref =====

    [Test]
    public void LocalRef_ValidatesReferencedSchema()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "addr": { "$ref": "#/$defs/Addr" }
                },
                "required": ["addr"],
                "$defs": {
                    "Addr": {
                        "type": "object",
                        "properties": { "city": { "type": "string" } },
                        "required": ["city"],
                        "additionalProperties": false
                    }
                }
            }
            """;
        var json = """{ "addr": { "city": "Seattle" } }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty);
    }

    [Test]
    public void LocalRef_MissingRequiredInRef_ReportsRequired()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "addr": { "$ref": "#/$defs/Addr" }
                },
                "required": ["addr"],
                "$defs": {
                    "Addr": {
                        "type": "object",
                        "properties": { "city": { "type": "string" } },
                        "required": ["city"],
                        "additionalProperties": false
                    }
                }
            }
            """;
        var json = """{ "addr": {} }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        Assert.That(result.Any(d => d.Keyword == "required"), Is.True);
    }

    [Test]
    public void LocalRef_InvalidReference_ReportsAtPreflight()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "addr": { "$ref": "#/$defs/Missing" }
                },
                "required": ["addr"],
                "$defs": {}
            }
            """;
        var json = """{ "addr": {} }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        Assert.That(result[0].Message, Does.Contain("cannot be resolved"));
    }

    [Test]
    public void ExternalRef_RejectsAtPreflight()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "addr": { "$ref": "https://example.com/schema.json" }
                },
                "required": ["addr"]
            }
            """;
        var json = """{ "addr": {} }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        Assert.That(result[0].Message, Does.Contain("not supported"));
    }

    // ===== Reference cycle detection =====

    [Test]
    public void NonProgressingReferenceCycle_DetectedAtPreflight()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "value": { "$ref": "#/$defs/A" }
                },
                "$defs": {
                    "A": { "$ref": "#/$defs/B" },
                    "B": { "$ref": "#/$defs/A" }
                }
            }
            """;
        var json = """{ "value": {} }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        Assert.That(result.Any(d => d.Message.Contains("cycle", StringComparison.OrdinalIgnoreCase)), Is.True);
    }

    // ===== Depth limit =====

    [Test]
    public void DeeplyNestedSchema_DetectedAtPreflight()
    {
        JsonNode inner = new JsonObject { ["type"] = "string" };
        for (int i = 0; i < 70; i++)
        {
            inner = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["x"] = inner }
            };
        }

        using var doc = JsonDocument.Parse("""{ "x": "value" }""");
        var result = _validator.Validate(doc.RootElement.Clone(), inner);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        Assert.That(result.Any(d => d.Message.Contains("depth", StringComparison.OrdinalIgnoreCase)), Is.True);
    }

    // ===== Unsupported keywords =====

    [Test]
    public void UnsupportedKeyword_RejectedAtPreflight()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "name": { "type": "string", "minLength": 1 }
                },
                "required": ["name"]
            }
            """;
        var json = """{ "name": "" }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        Assert.That(result[0].Keyword, Is.EqualTo("minLength"));
        Assert.That(result[0].Message, Does.Contain("not recognized"));
    }

    // ===== Null schema argument =====

    [Test]
    public void NullSchema_ThrowsArgumentNullException()
    {
        using var doc = JsonDocument.Parse("{}");
        Assert.Throws<ArgumentNullException>(() =>
            _validator.Validate(doc.RootElement, null!));
    }

    // ===== Root type mismatch =====

    [Test]
    public void RootTypeMismatch_ReportsType()
    {
        var schema = """{ "type": "object" }""";
        var json = """[ 1, 2 ]""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].Keyword, Is.EqualTo("type"));
        Assert.That(result[0].InstancePath, Is.EqualTo(""));
    }

    // ===== Both-target cross-check: valid and invalid on same schema =====

    [Test]
    public void SameSchema_ValidThenInvalid_ProducesCorrectResults()
    {
        var validResult = Validate(
            FixtureJsonSamples.ValidPurchaseOrder,
            CanonicalSchemaFixtures.PurchaseOrderSchema);
        var invalidResult = Validate(
            FixtureJsonSamples.InvalidQuantityPurchaseOrder,
            CanonicalSchemaFixtures.PurchaseOrderSchema);

        Assert.Multiple(() =>
        {
            Assert.That(validResult, Is.Empty, "Valid JSON should produce no diagnostics");
            Assert.That(invalidResult, Is.Not.Empty, "Invalid JSON should produce diagnostics");
        });
    }

    // ===== Null value in nullable anyOf =====

    [Test]
    public void NullableAnyOf_WithNullValue_NoDiagnostics()
    {
        var schema = """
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
                "required": ["value"]
            }
            """;
        var json = """{ "value": null }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty);
    }

    [Test]
    public void NullableAnyOf_WithStringValue_NoDiagnostics()
    {
        var schema = """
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
                "required": ["value"]
            }
            """;
        var json = """{ "value": "hello" }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty);
    }

    // ===== Items validation for arrays =====

    [Test]
    public void ArrayItems_TypeMismatchInElement_Reports()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "nums": {
                        "type": "array",
                        "items": { "type": "integer" }
                    }
                },
                "required": ["nums"]
            }
            """;
        var json = """{ "nums": [1, "two", 3] }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].InstancePath, Is.EqualTo("/nums/1"));
        Assert.That(result[0].Keyword, Is.EqualTo("type"));
    }

    // ===== Annotation keywords are allowed =====

    [Test]
    public void AnnotationKeywords_AreNotRejected()
    {
        var schema = """
            {
                "type": "object",
                "title": "Test",
                "description": "A test schema",
                "$schema": "https://json-schema.org/draft/2020-12/schema",
                "properties": {
                    "name": { "type": "string", "title": "Name", "description": "The name" }
                },
                "required": ["name"]
            }
            """;
        var json = """{ "name": "test" }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty);
    }

    // ===== Company schema with $ref validates fully =====

    [Test]
    public void CompanySchema_MissingCityInRef_Reports()
    {
        var json = """
            {
                "name": "Contoso Ltd",
                "headOffice": {
                    "street": "1 Main St",
                    "postalCode": "98052"
                },
                "billingAddress": null
            }
            """;
        var result = Validate(json, CanonicalSchemaFixtures.CompanySchemaWithLocalRef);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        Assert.That(result.Any(d => d.Keyword == "required" && d.Message.Contains("city")), Is.True);
    }

    // ===== AdditionalProperties in nested object =====

    [Test]
    public void NestedExtraProperty_Reports()
    {
        var json = """
            {
                "orderId": "PO-1",
                "orderDate": "2026-01-01",
                "customer": {
                    "name": "Test",
                    "email": "test@test.com",
                    "phone": "555-1234"
                },
                "items": [],
                "totalAmount": 0
            }
            """;
        var result = Validate(json, CanonicalSchemaFixtures.PurchaseOrderSchema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        var apDiag = result.First(d => d.Keyword == "additionalProperties");
        Assert.That(apDiag.InstancePath, Is.EqualTo("/customer/phone"));
    }

    // ===== Finding-to-Test Map =====
    // F1 (Progressing recursion vs non-progressing cycles):
    //   ProgressingRecursion_FiniteChildren_NoDiagnostics
    //   ProgressingRecursion_InvalidNestedChild_Reports
    //   ProgressingRecursion_NotFlaggedAtPreflight
    //   MutualAliasLoop_DetectedAtPreflight
    // F2 (AnyOf sibling constraints):
    //   AnyOfWithSiblingRequired_EnforcesRequired
    //   AnyOfWithSiblingRequired_ValidInstance_NoDiagnostics
    // F3 ($ref sibling constraints):
    //   RefWithSiblingRequired_EnforcesSiblingRequired
    //   RefWithSiblingRequired_ValidInstance_NoDiagnostics
    // F4 (Semantic JSON equality):
    //   EnumIntegerMatchesDecimalEquivalent
    //   EnumSmallExponentDoesNotMatchZero
    //   ConstIntegerMatchesDecimalEquivalent
    //   EnumReorderedObjectMatches
    //   EnumDifferentArrayOrderDoesNotMatch
    // F5 (Schema-valued additionalProperties):
    //   AdditionalPropertiesSchema_ValidExtra_NoDiagnostics
    //   AdditionalPropertiesSchema_InvalidExtra_Reports
    //   AdditionalPropertiesSchema_MultipleExtras_ProperPaths
    // F6 (Negative array pointer indices):
    //   NegativeArrayIndex_InRef_ReportsUnresolvedAtPreflight

    // ===== F1: Progressing recursion =====

    [Test]
    public void ProgressingRecursion_FiniteChildren_NoDiagnostics()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "name": { "type": "string" },
                    "children": {
                        "type": "array",
                        "items": { "$ref": "#/$defs/TreeNode" }
                    }
                },
                "required": ["name"],
                "$defs": {
                    "TreeNode": {
                        "type": "object",
                        "properties": {
                            "name": { "type": "string" },
                            "children": {
                                "type": "array",
                                "items": { "$ref": "#/$defs/TreeNode" }
                            }
                        },
                        "required": ["name"]
                    }
                }
            }
            """;
        var json = """
            {
                "name": "root",
                "children": [
                    {
                        "name": "child1",
                        "children": [
                            { "name": "grandchild", "children": [] }
                        ]
                    }
                ]
            }
            """;
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty);
    }

    [Test]
    public void ProgressingRecursion_InvalidNestedChild_Reports()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "name": { "type": "string" },
                    "children": {
                        "type": "array",
                        "items": { "$ref": "#/$defs/TreeNode" }
                    }
                },
                "required": ["name"],
                "$defs": {
                    "TreeNode": {
                        "type": "object",
                        "properties": {
                            "name": { "type": "string" },
                            "children": {
                                "type": "array",
                                "items": { "$ref": "#/$defs/TreeNode" }
                            }
                        },
                        "required": ["name"]
                    }
                }
            }
            """;
        var json = """
            {
                "name": "root",
                "children": [
                    {
                        "name": 123,
                        "children": []
                    }
                ]
            }
            """;
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        var typeDiag = result.First(d => d.Keyword == "type");
        Assert.That(typeDiag.InstancePath, Is.EqualTo("/children/0/name"));
    }

    [Test]
    public void ProgressingRecursion_NotFlaggedAtPreflight()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "name": { "type": "string" },
                    "children": {
                        "type": "array",
                        "items": { "$ref": "#/$defs/TreeNode" }
                    }
                },
                "required": ["name"],
                "$defs": {
                    "TreeNode": {
                        "type": "object",
                        "properties": {
                            "name": { "type": "string" },
                            "children": {
                                "type": "array",
                                "items": { "$ref": "#/$defs/TreeNode" }
                            }
                        },
                        "required": ["name"]
                    }
                }
            }
            """;
        var json = """{ "name": "leaf", "children": [] }""";
        var result = Validate(json, schema);

        Assert.That(result.Any(d => d.Message.Contains("cycle", StringComparison.OrdinalIgnoreCase)), Is.False,
            "Progressing recursion should not be flagged as a cycle");
        Assert.That(result.Any(d => d.Message.Contains("depth", StringComparison.OrdinalIgnoreCase)), Is.False,
            "Progressing recursion should not hit the depth limit");
    }

    [Test]
    public void MutualAliasLoop_DetectedAtPreflight()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "value": { "$ref": "#/$defs/A" }
                },
                "$defs": {
                    "A": { "$ref": "#/$defs/B" },
                    "B": { "$ref": "#/$defs/C" },
                    "C": { "$ref": "#/$defs/A" }
                }
            }
            """;
        var json = """{ "value": {} }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        Assert.That(result.Any(d => d.Message.Contains("cycle", StringComparison.OrdinalIgnoreCase)), Is.True);
    }

    // ===== F2: AnyOf sibling constraints =====

    [Test]
    public void AnyOfWithSiblingRequired_EnforcesRequired()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "mode": { "type": "string" }
                },
                "required": ["mode", "extra"],
                "anyOf": [
                    { "properties": { "x": { "type": "integer" } } },
                    { "properties": { "y": { "type": "string" } } }
                ]
            }
            """;
        var json = """{ "mode": "test", "x": 1 }""";
        var result = Validate(json, schema);

        Assert.That(result.Any(d => d.Keyword == "required" && d.Message.Contains("extra")), Is.True,
            "Sibling required must be enforced alongside anyOf");
    }

    [Test]
    public void AnyOfWithSiblingRequired_ValidInstance_NoDiagnostics()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "mode": { "type": "string" },
                    "extra": { "type": "string" }
                },
                "required": ["mode", "extra"],
                "anyOf": [
                    { "properties": { "x": { "type": "integer" } } },
                    { "properties": { "y": { "type": "string" } } }
                ]
            }
            """;
        var json = """{ "mode": "test", "extra": "ok", "x": 1 }""";
        var result = Validate(json, schema);

        Assert.That(result.Where(d => d.Keyword == "required"), Is.Empty);
    }

    // ===== F3: $ref sibling constraints =====

    [Test]
    public void RefWithSiblingRequired_EnforcesSiblingRequired()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "data": {
                        "$ref": "#/$defs/Payload",
                        "required": ["id"]
                    }
                },
                "required": ["data"],
                "$defs": {
                    "Payload": {
                        "type": "object",
                        "properties": {
                            "id": { "type": "string" },
                            "value": { "type": "integer" }
                        }
                    }
                }
            }
            """;
        var json = """{ "data": { "value": 42 } }""";
        var result = Validate(json, schema);

        Assert.That(result.Any(d => d.Keyword == "required" && d.Message.Contains("id")), Is.True,
            "Sibling required on $ref node must be enforced");
    }

    [Test]
    public void RefWithSiblingRequired_ValidInstance_NoDiagnostics()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "data": {
                        "$ref": "#/$defs/Payload",
                        "required": ["id"]
                    }
                },
                "required": ["data"],
                "$defs": {
                    "Payload": {
                        "type": "object",
                        "properties": {
                            "id": { "type": "string" },
                            "value": { "type": "integer" }
                        }
                    }
                }
            }
            """;
        var json = """{ "data": { "id": "abc", "value": 42 } }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty);
    }

    // ===== F4: Semantic JSON equality =====

    [Test]
    public void EnumIntegerMatchesDecimalEquivalent()
    {
        var schema = """
            { "type": "object", "properties": { "v": { "type": "number", "enum": [1] } }, "required": ["v"] }
            """;
        var json = """{ "v": 1.0 }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty, "1 and 1.0 are the same number");
    }

    [Test]
    public void EnumSmallExponentDoesNotMatchZero()
    {
        var schema = """
            { "type": "object", "properties": { "v": { "type": "number", "enum": [1e-29] } }, "required": ["v"] }
            """;
        var json = """{ "v": 0 }""";
        var result = Validate(json, schema);
        Assert.That(result.Any(d => d.Keyword == "enum"), Is.True, "1e-29 and 0 are different numbers");
    }

    [Test]
    public void ConstIntegerMatchesDecimalEquivalent()
    {
        var schema = """
            { "type": "object", "properties": { "v": { "type": "number", "const": 1 } }, "required": ["v"] }
            """;
        var json = """{ "v": 1.0 }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty, "const 1 should match instance 1.0");
    }

    [Test]
    public void EnumReorderedObjectMatches()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "v": { "enum": [{"a": 1, "b": 2}] }
                },
                "required": ["v"]
            }
            """;
        var json = """{ "v": {"b": 2, "a": 1} }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty, "Reordered object properties should match semantically");
    }

    [Test]
    public void EnumDifferentArrayOrderDoesNotMatch()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "v": { "enum": [[1, 2]] }
                },
                "required": ["v"]
            }
            """;
        var json = """{ "v": [2, 1] }""";
        var result = Validate(json, schema);
        Assert.That(result.Any(d => d.Keyword == "enum"), Is.True, "Array order matters");
    }

    // ===== F5: Schema-valued additionalProperties =====

    [Test]
    public void AdditionalPropertiesSchema_ValidExtra_NoDiagnostics()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "name": { "type": "string" }
                },
                "required": ["name"],
                "additionalProperties": { "type": "string" }
            }
            """;
        var json = """{ "name": "test", "extra": "ok" }""";
        var result = Validate(json, schema);
        Assert.That(result, Is.Empty);
    }

    [Test]
    public void AdditionalPropertiesSchema_InvalidExtra_Reports()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "name": { "type": "string" }
                },
                "required": ["name"],
                "additionalProperties": { "type": "string" }
            }
            """;
        var json = """{ "name": "test", "count": 42 }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        var typeDiag = result.First(d => d.Keyword == "type");
        Assert.Multiple(() =>
        {
            Assert.That(typeDiag.InstancePath, Is.EqualTo("/count"));
            Assert.That(typeDiag.SchemaPath, Does.Contain("additionalProperties"));
        });
    }

    [Test]
    public void AdditionalPropertiesSchema_MultipleExtras_ProperPaths()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "id": { "type": "string" }
                },
                "required": ["id"],
                "additionalProperties": { "type": "integer" }
            }
            """;
        var json = """{ "id": "x", "a": "not-int", "b": "also-not" }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(2));
        var paths = result.Where(d => d.Keyword == "type").Select(d => d.InstancePath).ToList();
        Assert.That(paths, Does.Contain("/a"));
        Assert.That(paths, Does.Contain("/b"));
    }

    // ===== F6: Negative array pointer indices =====

    [Test]
    public void NegativeArrayIndex_InRef_ReportsUnresolvedAtPreflight()
    {
        var schema = """
            {
                "type": "object",
                "properties": {
                    "value": { "$ref": "#/anyOf/-1" }
                },
                "anyOf": [
                    { "type": "string" }
                ]
            }
            """;
        var json = """{ "value": "test" }""";
        var result = Validate(json, schema);

        Assert.That(result, Has.Count.GreaterThanOrEqualTo(1));
        Assert.That(result.Any(d => d.Message.Contains("cannot be resolved")), Is.True,
            "Negative index should return unresolved-reference diagnostic");
    }
}
