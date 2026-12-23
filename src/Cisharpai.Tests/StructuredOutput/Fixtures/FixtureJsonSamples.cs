namespace Cisharpai.Tests.StructuredOutput.Fixtures;

/// <summary>
/// Hand-authored JSON samples for testing structured-output validation,
/// binding and error paths. Each sample is paired with the fixture model
/// it targets. Samples are independent of exporter output.
/// </summary>
public static class FixtureJsonSamples
{
    // ---- Purchase Order: valid ----
    public const string ValidPurchaseOrder = """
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

    // ---- Purchase Order: invalid quantity (string instead of int) ----
    public const string InvalidQuantityPurchaseOrder = """
        {
            "orderId": "PO-2026-002",
            "orderDate": "2026-12-22T10:30:00+00:00",
            "customer": {
                "name": "Contoso Ltd",
                "email": "orders@contoso.com"
            },
            "items": [
                {
                    "productName": "Widget A",
                    "quantity": "three",
                    "unitPrice": 29.99
                }
            ],
            "totalAmount": 89.97
        }
        """;

    // ---- Purchase Order: missing required field ----
    public const string MissingFieldPurchaseOrder = """
        {
            "orderId": "PO-2026-003",
            "orderDate": "2026-12-22T10:30:00+00:00",
            "customer": {
                "name": "Contoso Ltd"
            },
            "items": [],
            "totalAmount": 0
        }
        """;

    // ---- Purchase Order: extra property ----
    public const string ExtraPropertyPurchaseOrder = """
        {
            "orderId": "PO-2026-004",
            "orderDate": "2026-12-22T10:30:00+00:00",
            "customer": {
                "name": "Contoso Ltd",
                "email": "orders@contoso.com"
            },
            "items": [],
            "totalAmount": 0,
            "internalNote": "not in schema"
        }
        """;

    // ---- Malformed JSON ----
    public const string MalformedJson = """
        { "orderId": "PO-broken", "items": [
        """;

    // ---- Identical-shaped choices: LookupOrder ----
    public const string LookupOrderJson = """
        { "orderId": "42" }
        """;

    // ---- Identical-shaped choices: CancelOrder ----
    public const string CancelOrderJson = """
        { "orderId": "42" }
        """;

    // ---- Nullability: all fields present, nullable is null ----
    public const string NullabilityAllPresent = """
        {
            "required": "value",
            "requiredNullable": null,
            "count": 5,
            "optionalCount": null
        }
        """;

    // ---- Nullability: optional field omitted entirely ----
    public const string NullabilityOptionalOmitted = """
        {
            "required": "value",
            "requiredNullable": null,
            "count": 5
        }
        """;

    // ---- Nullability: missing required nullable ----
    public const string NullabilityMissingRequired = """
        {
            "count": 5
        }
        """;

    // ---- Nullability: null in non-nullable field ----
    public const string NullabilityWrongNull = """
        {
            "required": null,
            "requiredNullable": null,
            "count": 5,
            "optionalCount": null
        }
        """;

    // ---- Local $ref: valid company ----
    public const string ValidCompany = """
        {
            "name": "Contoso Ltd",
            "headOffice": {
                "street": "1 Main St",
                "city": "Redmond",
                "postalCode": "98052"
            },
            "billingAddress": {
                "street": "2 Finance Ave",
                "city": "Seattle",
                "postalCode": "98101"
            }
        }
        """;

    // ---- Local $ref: billing address is null (nullable ref) ----
    public const string CompanyNullBilling = """
        {
            "name": "Fabrikam Inc",
            "headOffice": {
                "street": "5 Innovation Way",
                "city": "Bellevue",
                "postalCode": "98004"
            },
            "billingAddress": null
        }
        """;

    // ---- Enum: valid status ----
    public const string ValidOrderStatus = """
        { "orderId": "ORD-100", "status": "Shipped" }
        """;

    // ---- Enum: unknown choice ----
    public const string UnknownEnumValue = """
        { "orderId": "ORD-101", "status": "Returned" }
        """;

    // ---- Provider refusal (simulated raw response) ----
    public const string RefusalResponse = """
        {
            "id": "chatcmpl-refusal",
            "choices": [{
                "message": { "refusal": "I cannot generate this content." },
                "finish_reason": "stop"
            }]
        }
        """;
}
