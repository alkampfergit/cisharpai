namespace Cisharpai.Tests.StructuredOutput.Fixtures;

// --- Purchase Order (the "order example" shared across all branches) ---

public sealed record FixtureCustomer(string Name, string Email);

public sealed record FixtureLineItem(string ProductName, int Quantity, decimal UnitPrice);

public sealed record FixturePurchaseOrder(
    string OrderId,
    DateTimeOffset OrderDate,
    FixtureCustomer Customer,
    IReadOnlyList<FixtureLineItem> Items,
    decimal TotalAmount);

// --- Identical-shaped choices (#124) ---
// Two unrelated actions with identical fields.
// A consumer must distinguish them without guessing from the JSON shape.

public sealed record LookupOrder(string OrderId);

public sealed record CancelOrder(string OrderId);

// --- Required nullable vs. optional fields ---

public sealed record NullabilityFixture(
    string Required,
    string? RequiredNullable,
    int Count,
    int? OptionalCount = null);

// --- Local $ref references ---
// A schema that uses $ref to reference nested definitions.

public sealed record FixtureAddress(
    string Street,
    string City,
    string PostalCode);

public sealed record FixtureCompany(
    string Name,
    FixtureAddress HeadOffice,
    FixtureAddress? BillingAddress);

// --- Enum fixture ---

public enum OrderStatus
{
    Pending,
    Confirmed,
    Shipped,
    Cancelled
}

public sealed record OrderWithStatus(
    string OrderId,
    OrderStatus Status);

// --- Property declared as object (for allowed-type choices) ---

public sealed record OrderDecision(
    string Summary,
    object Action);

// --- Property declared as a base class ---

public abstract record PaymentBase(string Method, decimal Amount);

public sealed record CreditPayment(string Method, decimal Amount, string CardLast4)
    : PaymentBase(Method, Amount);

public sealed record BankPayment(string Method, decimal Amount, string RoutingNumber)
    : PaymentBase(Method, Amount);

public sealed record OrderWithPayment(
    string OrderId,
    PaymentBase Payment);
