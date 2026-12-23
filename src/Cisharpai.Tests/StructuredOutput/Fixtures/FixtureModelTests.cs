using System.Text.Json;
using System.Text.Json.Serialization;
using Cisharpai.StructuredOutput;

namespace Cisharpai.Tests.StructuredOutput.Fixtures;

[TestFixture]
public class FixtureModelTests
{
    private static readonly JsonSerializerOptions CamelCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    [Test]
    public void PurchaseOrder_ValidJson_Deserializes()
    {
        var order = JsonSerializer.Deserialize<FixturePurchaseOrder>(
            FixtureJsonSamples.ValidPurchaseOrder, CamelCase);

        Assert.That(order, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(order!.OrderId, Is.EqualTo("PO-2026-001"));
            Assert.That(order.Customer.Name, Is.EqualTo("Contoso Ltd"));
            Assert.That(order.Items, Has.Count.EqualTo(2));
            Assert.That(order.Items[0].Quantity, Is.EqualTo(10));
            Assert.That(order.TotalAmount, Is.EqualTo(549.85m));
        });
    }

    [Test]
    public void PurchaseOrder_ValidJson_SchemaExportsSuccessfully()
    {
        var schema = SchemaExporter.GetJsonSchema<FixturePurchaseOrder>(CamelCase);
        Assert.That(schema, Is.Not.Null);

        var schemaJson = schema.ToJsonString();
        Assert.That(schemaJson, Does.Contain("orderId"));
        Assert.That(schemaJson, Does.Contain("customer"));
        Assert.That(schemaJson, Does.Contain("items"));
    }

    [Test]
    public void IdenticalShapedChoices_LookupAndCancel_HaveSameProperties()
    {
        var lookupSchema = SchemaExporter.GetJsonSchema<LookupOrder>(CamelCase);
        var cancelSchema = SchemaExporter.GetJsonSchema<CancelOrder>(CamelCase);

        Assert.That(lookupSchema.ToJsonString(), Is.EqualTo(cancelSchema.ToJsonString()),
            "LookupOrder and CancelOrder have identical schemas — " +
            "distinguishing them requires explicit type identification");
    }

    [Test]
    public void IdenticalShapedChoices_BothDeserializeFromSameJson()
    {
        var lookup = JsonSerializer.Deserialize<LookupOrder>(
            FixtureJsonSamples.LookupOrderJson, CamelCase);
        var cancel = JsonSerializer.Deserialize<CancelOrder>(
            FixtureJsonSamples.CancelOrderJson, CamelCase);

        Assert.Multiple(() =>
        {
            Assert.That(lookup, Is.Not.Null);
            Assert.That(cancel, Is.Not.Null);
            Assert.That(lookup!.OrderId, Is.EqualTo("42"));
            Assert.That(cancel!.OrderId, Is.EqualTo("42"));
            Assert.That((object)lookup, Is.Not.EqualTo((object)cancel),
                "Records of different types are never equal");
        });
    }

    [Test]
    public void NullabilityFixture_AllPresent_Deserializes()
    {
        var result = JsonSerializer.Deserialize<NullabilityFixture>(
            FixtureJsonSamples.NullabilityAllPresent, CamelCase);

        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result!.Required, Is.EqualTo("value"));
            Assert.That(result.RequiredNullable, Is.Null);
            Assert.That(result.Count, Is.EqualTo(5));
            Assert.That(result.OptionalCount, Is.Null);
        });
    }

    [Test]
    public void NullabilityFixture_OptionalOmitted_Deserializes()
    {
        var result = JsonSerializer.Deserialize<NullabilityFixture>(
            FixtureJsonSamples.NullabilityOptionalOmitted, CamelCase);

        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result!.Required, Is.EqualTo("value"));
            Assert.That(result.RequiredNullable, Is.Null);
            Assert.That(result.Count, Is.EqualTo(5));
            Assert.That(result.OptionalCount, Is.Null,
                "Omitted optional field should default to null");
        });
    }

    [Test]
    public void NullabilityFixture_MissingRequired_DeserializesWithDefaults()
    {
        var result = JsonSerializer.Deserialize<NullabilityFixture>(
            FixtureJsonSamples.NullabilityMissingRequired, CamelCase);

        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result!.Required, Is.Null,
                "STJ fills missing constructor params with defaults — schema validation must catch this");
            Assert.That(result.RequiredNullable, Is.Null);
            Assert.That(result.Count, Is.EqualTo(5));
            Assert.That(result.OptionalCount, Is.Null);
        });
    }

    [Test]
    public void NullabilityFixture_SchemaDistinguishesNullability()
    {
        var schema = SchemaExporter.GetJsonSchema<NullabilityFixture>(CamelCase);
        var schemaJson = schema.ToJsonString();

        Assert.That(schemaJson, Does.Contain("required"));
        Assert.That(schemaJson, Does.Contain("requiredNullable"));
    }

    [Test]
    public void CompanyFixture_LocalRef_Deserializes()
    {
        var company = JsonSerializer.Deserialize<FixtureCompany>(
            FixtureJsonSamples.ValidCompany, CamelCase);

        Assert.That(company, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(company!.Name, Is.EqualTo("Contoso Ltd"));
            Assert.That(company.HeadOffice.City, Is.EqualTo("Redmond"));
            Assert.That(company.BillingAddress, Is.Not.Null);
            Assert.That(company.BillingAddress!.City, Is.EqualTo("Seattle"));
        });
    }

    [Test]
    public void CompanyFixture_NullBilling_Deserializes()
    {
        var company = JsonSerializer.Deserialize<FixtureCompany>(
            FixtureJsonSamples.CompanyNullBilling, CamelCase);

        Assert.That(company, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(company!.Name, Is.EqualTo("Fabrikam Inc"));
            Assert.That(company.HeadOffice.City, Is.EqualTo("Bellevue"));
            Assert.That(company.BillingAddress, Is.Null);
        });
    }

    [Test]
    public void CompanyFixture_SchemaHasLocalRef()
    {
        var schema = SchemaExporter.GetJsonSchema<FixtureCompany>(CamelCase);
        var schemaJson = schema.ToJsonString();

        Assert.That(schemaJson, Does.Contain("headOffice"));
        Assert.That(schemaJson, Does.Contain("billingAddress"));
    }

    [Test]
    public void EnumFixture_ValidStatus_Deserializes()
    {
        var order = JsonSerializer.Deserialize<OrderWithStatus>(
            FixtureJsonSamples.ValidOrderStatus, CamelCase);

        Assert.That(order, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(order!.OrderId, Is.EqualTo("ORD-100"));
            Assert.That(order.Status, Is.EqualTo(OrderStatus.Shipped));
        });
    }

    [Test]
    public void MalformedJson_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<FixturePurchaseOrder>(
                FixtureJsonSamples.MalformedJson, CamelCase));
    }

    [Test]
    public void InvalidQuantity_FailsDeserialization()
    {
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<FixturePurchaseOrder>(
                FixtureJsonSamples.InvalidQuantityPurchaseOrder, CamelCase));
    }
}
