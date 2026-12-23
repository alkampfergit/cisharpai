namespace Cisharpai.Tests.StructuredOutput.Fixtures;

/// <summary>
/// Hand-authored canonical JSON Schema strings for structured-output tests.
/// These are independent of <see cref="Cisharpai.StructuredOutput.SchemaExporter"/>
/// and define the expected schema shape that validation, adaptation and
/// diagnostic paths are tested against.
/// </summary>
public static class CanonicalSchemaFixtures
{
    public const string PurchaseOrderSchema = """
        {
            "type": "object",
            "properties": {
                "orderId": { "type": "string" },
                "orderDate": { "type": "string" },
                "customer": {
                    "type": "object",
                    "properties": {
                        "name": { "type": "string" },
                        "email": { "type": "string" }
                    },
                    "required": ["name", "email"],
                    "additionalProperties": false
                },
                "items": {
                    "type": "array",
                    "items": {
                        "type": "object",
                        "properties": {
                            "productName": { "type": "string" },
                            "quantity": { "type": "integer" },
                            "unitPrice": { "type": "number" }
                        },
                        "required": ["productName", "quantity", "unitPrice"],
                        "additionalProperties": false
                    }
                },
                "totalAmount": { "type": "number" }
            },
            "required": ["orderId", "orderDate", "customer", "items", "totalAmount"],
            "additionalProperties": false
        }
        """;

    public const string CompanySchemaWithLocalRef = """
        {
            "type": "object",
            "properties": {
                "name": { "type": "string" },
                "headOffice": { "$ref": "#/$defs/Address" },
                "billingAddress": {
                    "anyOf": [
                        { "$ref": "#/$defs/Address" },
                        { "type": "null" }
                    ]
                }
            },
            "required": ["name", "headOffice", "billingAddress"],
            "additionalProperties": false,
            "$defs": {
                "Address": {
                    "type": "object",
                    "properties": {
                        "street": { "type": "string" },
                        "city": { "type": "string" },
                        "postalCode": { "type": "string" }
                    },
                    "required": ["street", "city", "postalCode"],
                    "additionalProperties": false
                }
            }
        }
        """;

    public const string NullabilitySchema = """
        {
            "type": "object",
            "properties": {
                "required": { "type": "string" },
                "requiredNullable": {
                    "anyOf": [
                        { "type": "string" },
                        { "type": "null" }
                    ]
                },
                "count": { "type": "integer" },
                "optionalCount": {
                    "anyOf": [
                        { "type": "integer" },
                        { "type": "null" }
                    ]
                }
            },
            "required": ["required", "requiredNullable", "count"],
            "additionalProperties": false
        }
        """;

    public const string OrderWithStatusSchema = """
        {
            "type": "object",
            "properties": {
                "orderId": { "type": "string" },
                "status": {
                    "type": "string",
                    "enum": ["Pending", "Confirmed", "Shipped", "Cancelled"]
                }
            },
            "required": ["orderId", "status"],
            "additionalProperties": false
        }
        """;

    public const string LookupOrderSchema = """
        {
            "type": "object",
            "properties": {
                "orderId": { "type": "string" }
            },
            "required": ["orderId"],
            "additionalProperties": false
        }
        """;

    public const string CancelOrderSchema = """
        {
            "type": "object",
            "properties": {
                "orderId": { "type": "string" }
            },
            "required": ["orderId"],
            "additionalProperties": false
        }
        """;

    /// <summary>
    /// Root-level tagged choice: a discriminated union where the "action"
    /// property selects between structurally identical schemas. The
    /// discriminator tag is the only way to tell LookupOrder from CancelOrder.
    /// </summary>
    public const string TaggedRootChoiceSchema = """
        {
            "anyOf": [
                {
                    "type": "object",
                    "properties": {
                        "action": { "const": "lookup" },
                        "orderId": { "type": "string" }
                    },
                    "required": ["action", "orderId"],
                    "additionalProperties": false
                },
                {
                    "type": "object",
                    "properties": {
                        "action": { "const": "cancel" },
                        "orderId": { "type": "string" }
                    },
                    "required": ["action", "orderId"],
                    "additionalProperties": false
                }
            ]
        }
        """;

    /// <summary>
    /// Property-level tagged choice: the "payment" property uses anyOf
    /// with a discriminator tag ("method") to select between Credit
    /// and Bank payment shapes.
    /// </summary>
    public const string TaggedPropertyChoiceSchema = """
        {
            "type": "object",
            "properties": {
                "orderId": { "type": "string" },
                "payment": {
                    "anyOf": [
                        {
                            "type": "object",
                            "properties": {
                                "method": { "const": "credit" },
                                "amount": { "type": "number" },
                                "cardLast4": { "type": "string" }
                            },
                            "required": ["method", "amount", "cardLast4"],
                            "additionalProperties": false
                        },
                        {
                            "type": "object",
                            "properties": {
                                "method": { "const": "bank" },
                                "amount": { "type": "number" },
                                "routingNumber": { "type": "string" }
                            },
                            "required": ["method", "amount", "routingNumber"],
                            "additionalProperties": false
                        }
                    ]
                }
            },
            "required": ["orderId", "payment"],
            "additionalProperties": false
        }
        """;
}
