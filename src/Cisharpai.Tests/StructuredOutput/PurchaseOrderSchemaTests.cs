using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Cisharpai.StructuredOutput;

namespace Cisharpai.Tests.StructuredOutput;

public record Customer(string Name, string Email);

public record LineItem(string ProductName, int Quantity, decimal UnitPrice);

public record PurchaseOrder(
    string OrderId,
    DateTimeOffset OrderDate,
    Customer Customer,
    IReadOnlyList<LineItem> Items,
    decimal TotalAmount);

[TestFixture]
public class PurchaseOrderSchemaTests
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private static readonly string ValidPurchaseOrderJson = """
        {
            "orderId": "PO-2026-001",
            "orderDate": "2026-12-22T10:30:00+00:00",
            "customer": {
                "name": "Contoso Ltd",
                "email": "orders@contoso.com"
            },
            "items": [
                {
                    "productName": "Widget A",
                    "quantity": 10,
                    "unitPrice": 29.99
                },
                {
                    "productName": "Widget B",
                    "quantity": 5,
                    "unitPrice": 49.99
                }
            ],
            "totalAmount": 549.85
        }
        """;

    [Test]
    public void ExportSchema_PurchaseOrder_ReturnsValidJsonSchema()
    {
        var schema = SchemaExporter.GetJsonSchema<PurchaseOrder>(SerializerOptions);

        Assert.That(schema, Is.Not.Null);

        var schemaObj = schema.AsObject();
        AssertTypeContains(schemaObj, "object");

        var properties = schemaObj["properties"]?.AsObject();
        Assert.That(properties, Is.Not.Null);
        Assert.That(properties!, Has.Count.GreaterThanOrEqualTo(5));
        Assert.That(properties.ContainsKey("orderId"), Is.True);
        Assert.That(properties.ContainsKey("orderDate"), Is.True);
        Assert.That(properties.ContainsKey("customer"), Is.True);
        Assert.That(properties.ContainsKey("items"), Is.True);
        Assert.That(properties.ContainsKey("totalAmount"), Is.True);
    }

    [Test]
    public void ExportSchema_PurchaseOrder_CustomerIsNestedObject()
    {
        var schema = SchemaExporter.GetJsonSchema<PurchaseOrder>(SerializerOptions);

        var customerSchema = schema["properties"]?["customer"];
        Assert.That(customerSchema, Is.Not.Null);
        AssertTypeContains(customerSchema!.AsObject(), "object");

        var customerProps = customerSchema["properties"]?.AsObject();
        Assert.That(customerProps, Is.Not.Null);
        Assert.That(customerProps!.ContainsKey("name"), Is.True);
        Assert.That(customerProps.ContainsKey("email"), Is.True);
    }

    [Test]
    public void ExportSchema_PurchaseOrder_ItemsIsArrayOfObjects()
    {
        var schema = SchemaExporter.GetJsonSchema<PurchaseOrder>(SerializerOptions);

        var itemsSchema = schema["properties"]?["items"];
        Assert.That(itemsSchema, Is.Not.Null);
        AssertTypeContains(itemsSchema!.AsObject(), "array");

        var itemSchema = itemsSchema["items"];
        Assert.That(itemSchema, Is.Not.Null);
        AssertTypeContains(itemSchema!.AsObject(), "object");

        var itemProps = itemSchema["properties"]?.AsObject();
        Assert.That(itemProps, Is.Not.Null);
        Assert.That(itemProps!.ContainsKey("productName"), Is.True);
        Assert.That(itemProps.ContainsKey("quantity"), Is.True);
        Assert.That(itemProps.ContainsKey("unitPrice"), Is.True);
    }

    [Test]
    public void ExportSchema_PurchaseOrder_HasRequiredFields()
    {
        var schema = SchemaExporter.GetJsonSchema<PurchaseOrder>(SerializerOptions);

        var required = schema["required"]?.AsArray();
        Assert.That(required, Is.Not.Null);

        var requiredNames = required!.Select(n => n?.GetValue<string>()).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(requiredNames, Does.Contain("orderId"));
            Assert.That(requiredNames, Does.Contain("orderDate"));
            Assert.That(requiredNames, Does.Contain("customer"));
            Assert.That(requiredNames, Does.Contain("items"));
            Assert.That(requiredNames, Does.Contain("totalAmount"));
        });
    }

    [Test]
    public void ExportSchema_PurchaseOrder_SchemaIsValidJson()
    {
        var schema = SchemaExporter.GetJsonSchema<PurchaseOrder>(SerializerOptions);
        var jsonString = schema.ToJsonString();

        Assert.That(jsonString, Is.Not.Null.And.Not.Empty);
        Assert.DoesNotThrow(() => JsonNode.Parse(jsonString));
    }

    [Test]
    public void Deserialize_ValidPurchaseOrder_RoundTrips()
    {
        var order = JsonSerializer.Deserialize<PurchaseOrder>(ValidPurchaseOrderJson, SerializerOptions);

        Assert.That(order, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(order!.OrderId, Is.EqualTo("PO-2026-001"));
            Assert.That(order.OrderDate.Year, Is.EqualTo(2026));
            Assert.That(order.Customer.Name, Is.EqualTo("Contoso Ltd"));
            Assert.That(order.Customer.Email, Is.EqualTo("orders@contoso.com"));
            Assert.That(order.Items, Has.Count.EqualTo(2));
            Assert.That(order.Items[0].ProductName, Is.EqualTo("Widget A"));
            Assert.That(order.Items[0].Quantity, Is.EqualTo(10));
            Assert.That(order.Items[0].UnitPrice, Is.EqualTo(29.99m));
            Assert.That(order.Items[1].ProductName, Is.EqualTo("Widget B"));
            Assert.That(order.TotalAmount, Is.EqualTo(549.85m));
        });
    }

    [Test]
    public void Deserialize_ValidPurchaseOrder_MatchesExportedSchema()
    {
        var schema = SchemaExporter.GetJsonSchema<PurchaseOrder>(SerializerOptions);
        var schemaJson = schema.ToJsonString();

        var order = JsonSerializer.Deserialize<PurchaseOrder>(ValidPurchaseOrderJson, SerializerOptions);

        Assert.That(order, Is.Not.Null);
        Assert.That(schemaJson, Does.Contain("orderId"));
        Assert.That(schemaJson, Does.Contain("customer"));
        Assert.That(schemaJson, Does.Contain("items"));

        var reserialized = JsonSerializer.Serialize(order, SerializerOptions);
        var roundTripped = JsonSerializer.Deserialize<PurchaseOrder>(reserialized, SerializerOptions);
        Assert.That(roundTripped, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(roundTripped!.OrderId, Is.EqualTo(order!.OrderId));
            Assert.That(roundTripped.Customer, Is.EqualTo(order.Customer));
            Assert.That(roundTripped.TotalAmount, Is.EqualTo(order.TotalAmount));
            Assert.That(roundTripped.Items, Has.Count.EqualTo(order.Items.Count));
            Assert.That(roundTripped.Items[0], Is.EqualTo(order.Items[0]));
            Assert.That(roundTripped.Items[1], Is.EqualTo(order.Items[1]));
        });
    }

    [Test]
    public void ExportSchema_NonGeneric_MatchesGeneric()
    {
        var genericSchema = SchemaExporter.GetJsonSchema<PurchaseOrder>(SerializerOptions);
#pragma warning disable CA2263
        var nonGenericSchema = SchemaExporter.GetJsonSchema(typeof(PurchaseOrder), SerializerOptions);
#pragma warning restore CA2263

        Assert.That(nonGenericSchema.ToJsonString(), Is.EqualTo(genericSchema.ToJsonString()));
    }

    [Test]
    public void ExportSchema_DefaultOptions_ReturnsSchema()
    {
        var schema = SchemaExporter.GetJsonSchema<PurchaseOrder>();

        Assert.That(schema, Is.Not.Null);
        AssertTypeContains(schema.AsObject(), "object");
    }

    [Test]
    public void ExportSchema_CallerOptions_RemainMutable()
    {
        var callerOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        SchemaExporter.GetJsonSchema<PurchaseOrder>(callerOptions);

        Assert.That(callerOptions.IsReadOnly, Is.False,
            "Caller-owned JsonSerializerOptions must not be made read-only by SchemaExporter");
        Assert.DoesNotThrow(() => callerOptions.WriteIndented = true,
            "Caller should still be able to mutate their options after export");
    }

    [Test]
    public void ExportSchema_ConfiguredResolver_IsPreserved()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        var callerOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = resolver
        };

        var schema = SchemaExporter.GetJsonSchema<PurchaseOrder>(callerOptions);

        Assert.That(schema, Is.Not.Null);
        AssertTypeContains(schema.AsObject(), "object");
        Assert.That(callerOptions.TypeInfoResolver, Is.SameAs(resolver),
            "Caller's TypeInfoResolver must not be replaced");
        Assert.That(callerOptions.IsReadOnly, Is.False,
            "Caller-owned options with a configured resolver must not be made read-only");
    }

    [Test]
    public void ExportSchema_ConfiguredResolver_ProducesIdenticalSchema()
    {
        var optionsWithoutResolver = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };
        var optionsWithResolver = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver()
        };

        var schemaWithout = SchemaExporter.GetJsonSchema<PurchaseOrder>(optionsWithoutResolver);
        var schemaWith = SchemaExporter.GetJsonSchema<PurchaseOrder>(optionsWithResolver);

        Assert.That(schemaWith.ToJsonString(), Is.EqualTo(schemaWithout.ToJsonString()));
    }

    private static void AssertTypeContains(JsonObject schemaObj, string expectedType)
    {
        var typeNode = schemaObj["type"];
        Assert.That(typeNode, Is.Not.Null);

        if (typeNode is JsonArray typeArray)
        {
            var types = typeArray.Select(n => n?.GetValue<string>()).ToList();
            Assert.That(types, Does.Contain(expectedType));
        }
        else
        {
            Assert.That(typeNode!.GetValue<string>(), Is.EqualTo(expectedType));
        }
    }
}
