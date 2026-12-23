using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.Tests.StructuredOutput.Contracts;

[TestFixture]
public class ValidationDiagnosticTests
{
    [Test]
    public void Create_WithAllFields_PreservesValues()
    {
        var diagnostic = new ValidationDiagnostic(
            InstancePath: "/Lines/0/Quantity",
            Message: "Expected integer, got string",
            SchemaPath: "/properties/Lines/items/properties/Quantity/type",
            Keyword: "type");

        Assert.Multiple(() =>
        {
            Assert.That(diagnostic.InstancePath, Is.EqualTo("/Lines/0/Quantity"));
            Assert.That(diagnostic.Message, Is.EqualTo("Expected integer, got string"));
            Assert.That(diagnostic.SchemaPath, Is.EqualTo("/properties/Lines/items/properties/Quantity/type"));
            Assert.That(diagnostic.Keyword, Is.EqualTo("type"));
        });
    }

    [Test]
    public void Create_WithMinimalFields_HasNullOptionals()
    {
        var diagnostic = new ValidationDiagnostic(
            InstancePath: "",
            Message: "Root must be an object");

        Assert.Multiple(() =>
        {
            Assert.That(diagnostic.InstancePath, Is.EqualTo(""));
            Assert.That(diagnostic.Message, Is.EqualTo("Root must be an object"));
            Assert.That(diagnostic.SchemaPath, Is.Null);
            Assert.That(diagnostic.Keyword, Is.Null);
        });
    }

    [Test]
    public void Record_Equality_WorksForIdenticalDiagnostics()
    {
        var a = new ValidationDiagnostic("/foo", "bar", "/schema/foo", "type");
        var b = new ValidationDiagnostic("/foo", "bar", "/schema/foo", "type");

        Assert.That(a, Is.EqualTo(b));
    }

    [Test]
    public void Record_Inequality_WhenPathDiffers()
    {
        var a = new ValidationDiagnostic("/foo", "bar");
        var b = new ValidationDiagnostic("/baz", "bar");

        Assert.That(a, Is.Not.EqualTo(b));
    }
}
