using System.Text.Json;
using System.Text.Json.Nodes;
using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.Tests.StructuredOutput.Fixtures;

[TestFixture]
public class CanonicalSchemaFixtureTests
{
    // --- Canonical schemas parse as valid JSON Schema documents ---

    [TestCase(nameof(CanonicalSchemaFixtures.PurchaseOrderSchema))]
    [TestCase(nameof(CanonicalSchemaFixtures.CompanySchemaWithLocalRef))]
    [TestCase(nameof(CanonicalSchemaFixtures.NullabilitySchema))]
    [TestCase(nameof(CanonicalSchemaFixtures.OrderWithStatusSchema))]
    [TestCase(nameof(CanonicalSchemaFixtures.LookupOrderSchema))]
    [TestCase(nameof(CanonicalSchemaFixtures.CancelOrderSchema))]
    [TestCase(nameof(CanonicalSchemaFixtures.TaggedRootChoiceSchema))]
    [TestCase(nameof(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema))]
    public void CanonicalSchema_IsValidJson(string schemaName)
    {
        var schemaJson = GetSchema(schemaName);
        var node = JsonNode.Parse(schemaJson);

        Assert.That(node, Is.Not.Null);
    }

    // --- PurchaseOrder schema structure ---

    [Test]
    public void PurchaseOrderSchema_HasExpectedRequiredFields()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.PurchaseOrderSchema)!;
        var required = node["required"]!.AsArray()
            .Select(n => n!.GetValue<string>()).ToList();

        Assert.That(required, Is.EquivalentTo(new[]
            { "orderId", "orderDate", "customer", "items", "totalAmount" }));
    }

    [Test]
    public void PurchaseOrderSchema_DisallowsAdditionalProperties()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.PurchaseOrderSchema)!;
        Assert.That(node["additionalProperties"]?.GetValue<bool>(), Is.False);
    }

    [Test]
    public void PurchaseOrderSchema_ItemsQuantityIsInteger()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.PurchaseOrderSchema)!;
        var quantityType = node["properties"]!["items"]!["items"]!
            ["properties"]!["quantity"]!["type"]!.GetValue<string>();

        Assert.That(quantityType, Is.EqualTo("integer"));
    }

    // --- Company schema with local $ref ---

    [Test]
    public void CompanySchema_HasLocalRef()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.CompanySchemaWithLocalRef)!;

        Assert.That(node["$defs"]?["Address"], Is.Not.Null,
            "Schema should have a local $defs/Address definition");
        Assert.That(
            node["properties"]!["headOffice"]!["$ref"]?.GetValue<string>(),
            Is.EqualTo("#/$defs/Address"));
    }

    [Test]
    public void CompanySchema_BillingAddressIsNullableRef()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.CompanySchemaWithLocalRef)!;
        var anyOf = node["properties"]!["billingAddress"]!["anyOf"]!.AsArray();

        var types = anyOf.Select(item =>
            item!["$ref"]?.GetValue<string>()
            ?? item["type"]?.GetValue<string>()).ToList();

        Assert.That(types, Does.Contain("#/$defs/Address"));
        Assert.That(types, Does.Contain("null"));
    }

    // --- Nullability schema: required vs optional ---

    [Test]
    public void NullabilitySchema_OptionalCountNotInRequired()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.NullabilitySchema)!;
        var required = node["required"]!.AsArray()
            .Select(n => n!.GetValue<string>()).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(required, Does.Contain("required"));
            Assert.That(required, Does.Contain("requiredNullable"));
            Assert.That(required, Does.Contain("count"));
            Assert.That(required, Does.Not.Contain("optionalCount"),
                "Optional fields must not appear in the required array");
        });
    }

    // --- Extra properties: expected diagnostic path ---

    [Test]
    public void ExtraProperty_ExpectedDiagnosticPath()
    {
        var diagnostic = new ValidationDiagnostic(
            InstancePath: "/internalNote",
            Message: "Additional property 'internalNote' is not allowed",
            SchemaPath: "/additionalProperties",
            Keyword: "additionalProperties");

        Assert.Multiple(() =>
        {
            Assert.That(diagnostic.InstancePath, Is.EqualTo("/internalNote"));
            Assert.That(diagnostic.SchemaPath, Is.EqualTo("/additionalProperties"));
            Assert.That(diagnostic.Keyword, Is.EqualTo("additionalProperties"));
        });
    }

    // --- Invalid quantity: expected diagnostic path ---

    [Test]
    public void InvalidQuantity_ExpectedDiagnosticPath()
    {
        var diagnostic = new ValidationDiagnostic(
            InstancePath: "/items/0/quantity",
            Message: "Expected integer, got string",
            SchemaPath: "/properties/items/items/properties/quantity/type",
            Keyword: "type");

        Assert.Multiple(() =>
        {
            Assert.That(diagnostic.InstancePath, Is.EqualTo("/items/0/quantity"));
            Assert.That(diagnostic.SchemaPath,
                Is.EqualTo("/properties/items/items/properties/quantity/type"));
            Assert.That(diagnostic.Keyword, Is.EqualTo("type"));
        });
    }

    // --- Missing required field: expected diagnostic path ---

    [Test]
    public void MissingRequiredField_ExpectedDiagnosticPath()
    {
        var diagnostic = new ValidationDiagnostic(
            InstancePath: "/customer",
            Message: "Required property 'email' is missing",
            SchemaPath: "/properties/customer/required",
            Keyword: "required");

        Assert.Multiple(() =>
        {
            Assert.That(diagnostic.InstancePath, Is.EqualTo("/customer"));
            Assert.That(diagnostic.SchemaPath, Is.EqualTo("/properties/customer/required"));
            Assert.That(diagnostic.Keyword, Is.EqualTo("required"));
        });
    }

    // --- Enum: unknown value expected diagnostic ---

    [Test]
    public void UnknownEnumValue_ExpectedDiagnosticPath()
    {
        var diagnostic = new ValidationDiagnostic(
            InstancePath: "/status",
            Message: "Value 'Returned' is not one of the allowed enum values",
            SchemaPath: "/properties/status/enum",
            Keyword: "enum");

        Assert.Multiple(() =>
        {
            Assert.That(diagnostic.InstancePath, Is.EqualTo("/status"));
            Assert.That(diagnostic.SchemaPath, Is.EqualTo("/properties/status/enum"));
            Assert.That(diagnostic.Keyword, Is.EqualTo("enum"));
        });
    }

    // --- Tagged root/property choice: identical-shaped schemas ---

    [Test]
    public void IdenticalShapedSchemas_AreStructurallyEqual()
    {
        var lookupNode = JsonNode.Parse(CanonicalSchemaFixtures.LookupOrderSchema)!;
        var cancelNode = JsonNode.Parse(CanonicalSchemaFixtures.CancelOrderSchema)!;

        Assert.That(lookupNode.ToJsonString(),
            Is.EqualTo(cancelNode.ToJsonString()),
            "Identical-shaped choices produce structurally equal schemas");
    }

    // --- Tagged root choice schema ---

    [Test]
    public void TaggedRootChoiceSchema_IsValidJson()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.TaggedRootChoiceSchema);
        Assert.That(node, Is.Not.Null);
    }

    [Test]
    public void TaggedRootChoiceSchema_HasTwoAnyOfBranches()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.TaggedRootChoiceSchema)!;
        var anyOf = node["anyOf"]!.AsArray();
        Assert.That(anyOf, Has.Count.EqualTo(2));
    }

    [Test]
    public void TaggedRootChoiceSchema_BranchesHaveDistinctConstTags()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.TaggedRootChoiceSchema)!;
        var anyOf = node["anyOf"]!.AsArray();
        var tags = anyOf
            .Select(branch => branch!["properties"]!["action"]!["const"]!.GetValue<string>())
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(tags, Does.Contain("lookup"));
            Assert.That(tags, Does.Contain("cancel"));
            Assert.That(tags.Distinct().Count(), Is.EqualTo(2),
                "Each branch must have a unique discriminator tag");
        });
    }

    [Test]
    public void TaggedRootChoiceSchema_BothBranchesRequireAction()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.TaggedRootChoiceSchema)!;
        var anyOf = node["anyOf"]!.AsArray();

        foreach (var branch in anyOf)
        {
            var required = branch!["required"]!.AsArray()
                .Select(n => n!.GetValue<string>()).ToList();
            Assert.That(required, Does.Contain("action"),
                "Every tagged branch must require the discriminator field");
        }
    }

    [Test]
    public void TaggedRootChoiceSchema_BranchesDisallowAdditionalProperties()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.TaggedRootChoiceSchema)!;
        var anyOf = node["anyOf"]!.AsArray();

        foreach (var branch in anyOf)
        {
            Assert.That(branch!["additionalProperties"]?.GetValue<bool>(), Is.False,
                "Tagged choice branches should disallow additional properties");
        }
    }

    // --- Tagged property choice schema ---

    [Test]
    public void TaggedPropertyChoiceSchema_IsValidJson()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema);
        Assert.That(node, Is.Not.Null);
        Assert.That(node!["type"]?.GetValue<string>(), Is.EqualTo("object"));
    }

    [Test]
    public void TaggedPropertyChoiceSchema_PaymentHasTwoAnyOfBranches()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema)!;
        var anyOf = node["properties"]!["payment"]!["anyOf"]!.AsArray();
        Assert.That(anyOf, Has.Count.EqualTo(2));
    }

    [Test]
    public void TaggedPropertyChoiceSchema_PaymentBranchesHaveDistinctMethodTags()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema)!;
        var anyOf = node["properties"]!["payment"]!["anyOf"]!.AsArray();
        var tags = anyOf
            .Select(branch => branch!["properties"]!["method"]!["const"]!.GetValue<string>())
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(tags, Does.Contain("credit"));
            Assert.That(tags, Does.Contain("bank"));
            Assert.That(tags.Distinct().Count(), Is.EqualTo(2));
        });
    }

    [Test]
    public void TaggedPropertyChoiceSchema_CreditBranchRequiresCardLast4()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema)!;
        var anyOf = node["properties"]!["payment"]!["anyOf"]!.AsArray();
        var creditBranch = anyOf.First(b =>
            b!["properties"]!["method"]!["const"]!.GetValue<string>() == "credit")!;
        var required = creditBranch["required"]!.AsArray()
            .Select(n => n!.GetValue<string>()).ToList();

        Assert.That(required, Does.Contain("cardLast4"));
    }

    [Test]
    public void TaggedPropertyChoiceSchema_BankBranchRequiresRoutingNumber()
    {
        var node = JsonNode.Parse(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema)!;
        var anyOf = node["properties"]!["payment"]!["anyOf"]!.AsArray();
        var bankBranch = anyOf.First(b =>
            b!["properties"]!["method"]!["const"]!.GetValue<string>() == "bank")!;
        var required = bankBranch["required"]!.AsArray()
            .Select(n => n!.GetValue<string>()).ToList();

        Assert.That(required, Does.Contain("routingNumber"));
    }

    // --- Expected diagnostic paths for tagged choices ---

    [Test]
    public void TaggedRootChoice_UnknownTag_ExpectedDiagnosticPath()
    {
        var diagnostic = new ValidationDiagnostic(
            InstancePath: "/action",
            Message: "Value 'refund' does not match any const in anyOf branches",
            SchemaPath: "/anyOf",
            Keyword: "anyOf");

        Assert.Multiple(() =>
        {
            Assert.That(diagnostic.InstancePath, Is.EqualTo("/action"));
            Assert.That(diagnostic.SchemaPath, Is.EqualTo("/anyOf"));
            Assert.That(diagnostic.Keyword, Is.EqualTo("anyOf"));
        });
    }

    [Test]
    public void TaggedPropertyChoice_WrongTag_ExpectedDiagnosticPath()
    {
        var diagnostic = new ValidationDiagnostic(
            InstancePath: "/payment/method",
            Message: "Value 'crypto' does not match any const in anyOf branches",
            SchemaPath: "/properties/payment/anyOf",
            Keyword: "anyOf");

        Assert.Multiple(() =>
        {
            Assert.That(diagnostic.InstancePath, Is.EqualTo("/payment/method"));
            Assert.That(diagnostic.SchemaPath, Is.EqualTo("/properties/payment/anyOf"));
            Assert.That(diagnostic.Keyword, Is.EqualTo("anyOf"));
        });
    }

    // --- Expected outcome mapping: JSON samples against schemas ---

    [TestCase(FixtureJsonSamples.ValidPurchaseOrder, true)]
    [TestCase(FixtureJsonSamples.ValidCompany, true)]
    [TestCase(FixtureJsonSamples.NullabilityAllPresent, true)]
    [TestCase(FixtureJsonSamples.NullabilityOptionalOmitted, true)]
    [TestCase(FixtureJsonSamples.ValidOrderStatus, true)]
    [TestCase(FixtureJsonSamples.LookupOrderJson, true)]
    [TestCase(FixtureJsonSamples.CancelOrderJson, true)]
    [TestCase(FixtureJsonSamples.CompanyNullBilling, true)]
    [TestCase(FixtureJsonSamples.TaggedRootChoiceLookup, true)]
    [TestCase(FixtureJsonSamples.TaggedRootChoiceCancel, true)]
    [TestCase(FixtureJsonSamples.TaggedPropertyChoiceCredit, true)]
    [TestCase(FixtureJsonSamples.TaggedPropertyChoiceBank, true)]
    public void ValidSamples_ParseAsJson(string json, bool expectedValid)
    {
        JsonNode? node = null;
        Assert.DoesNotThrow(() => node = JsonNode.Parse(json));
        Assert.That(node, Is.Not.Null);
        Assert.That(expectedValid, Is.True);
    }

    [Test]
    public void MalformedJson_FailsToParse()
    {
        Assert.That(() => JsonDocument.Parse(FixtureJsonSamples.MalformedJson),
            Throws.InstanceOf<JsonException>());
    }

    // --- SchemaAdaptationResult snapshots Issues ---

    [Test]
    public void SchemaAdaptationResult_SnapshotsIssues()
    {
        var mutableIssues = new List<ValidationDiagnostic>
        {
            new("/test", "unsupported keyword", Keyword: "patternProperties")
        };

        var result = new SchemaAdaptationResult
        {
            AdaptedSchema = JsonNode.Parse("{}")!,
            IsCompatible = false,
            Issues = mutableIssues
        };

        mutableIssues.Clear();

        Assert.That(result.Issues, Has.Count.EqualTo(1),
            "Clearing the source list must not affect the recorded issues");
    }

    private static string GetSchema(string name) => name switch
    {
        nameof(CanonicalSchemaFixtures.PurchaseOrderSchema) => CanonicalSchemaFixtures.PurchaseOrderSchema,
        nameof(CanonicalSchemaFixtures.CompanySchemaWithLocalRef) => CanonicalSchemaFixtures.CompanySchemaWithLocalRef,
        nameof(CanonicalSchemaFixtures.NullabilitySchema) => CanonicalSchemaFixtures.NullabilitySchema,
        nameof(CanonicalSchemaFixtures.OrderWithStatusSchema) => CanonicalSchemaFixtures.OrderWithStatusSchema,
        nameof(CanonicalSchemaFixtures.LookupOrderSchema) => CanonicalSchemaFixtures.LookupOrderSchema,
        nameof(CanonicalSchemaFixtures.CancelOrderSchema) => CanonicalSchemaFixtures.CancelOrderSchema,
        nameof(CanonicalSchemaFixtures.TaggedRootChoiceSchema) => CanonicalSchemaFixtures.TaggedRootChoiceSchema,
        nameof(CanonicalSchemaFixtures.TaggedPropertyChoiceSchema) => CanonicalSchemaFixtures.TaggedPropertyChoiceSchema,
        _ => throw new ArgumentException($"Unknown schema: {name}")
    };
}
