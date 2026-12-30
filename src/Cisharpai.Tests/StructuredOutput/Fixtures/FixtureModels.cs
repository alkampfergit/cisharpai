using System.Text.Json.Serialization;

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

// --- Polymorphic correction targets (shared across P1–P9 regression) ---

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(FixtureConcreteOrder), "concrete")]
public abstract class FixturePolymorphicTarget
{
    public int Amount { get; set; }
}

public sealed class FixtureConcreteOrder : FixturePolymorphicTarget
{
    public string? Detail { get; set; }
}

public abstract class FixtureAbstractTarget
{
    public string? Value { get; set; }
}

public sealed class FixturePolymorphicEnvelope
{
    public FixturePolymorphicTarget Order { get; set; } = default!;
}

public sealed class FixturePolymorphicListEnvelope
{
    public List<FixturePolymorphicTarget> Orders { get; set; } = default!;
}

public sealed class FixtureMixedEnvelope
{
    public FixturePolymorphicTarget Order { get; set; } = default!;
    public FixtureAbstractTarget Other { get; set; } = default!;
}

public sealed class FixtureRecursiveChildEnvelope
{
    public FixturePolymorphicTarget? Order { get; set; }
    public FixtureRecursiveChildEnvelope? Child { get; set; }
}

// --- P5: wire name "purchase", discriminator "kind" ---

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(P5ConcreteOrder), "concrete")]
public abstract class P5PolymorphicTarget
{
    public int Amount { get; set; }
}

public sealed class P5ConcreteOrder : P5PolymorphicTarget
{
    public string? Detail { get; set; }
}

public sealed class P5PurchaseEnvelope
{
    [JsonPropertyName("purchase")]
    public P5PolymorphicTarget Order { get; set; } = default!;
}
