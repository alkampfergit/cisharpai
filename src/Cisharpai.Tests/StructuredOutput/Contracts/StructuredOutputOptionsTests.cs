using System.Text.Json;
using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.Tests.StructuredOutput.Contracts;

[TestFixture]
public class StructuredOutputOptionsTests
{
    [Test]
    public void DefaultOptions_HaveStrictEnforcement()
    {
        var options = new StructuredOutputOptions();
        Assert.That(options.Enforcement, Is.EqualTo(SchemaEnforcement.Strict));
    }

    [Test]
    public void DefaultOptions_HaveZeroCorrectionAttempts()
    {
        var options = new StructuredOutputOptions();
        Assert.That(options.MaxCorrectionAttempts, Is.EqualTo(0));
    }

    [Test]
    public void DefaultOptions_HaveNullSchemaName()
    {
        var options = new StructuredOutputOptions();
        Assert.That(options.SchemaName, Is.Null);
    }

    [Test]
    public void DefaultOptions_HaveNullSerializerOptions()
    {
        var options = new StructuredOutputOptions();
        Assert.That(options.SerializerOptions, Is.Null);
    }

    [Test]
    public void DefaultOptions_HaveNullExplicitSchema()
    {
        var options = new StructuredOutputOptions();
        Assert.That(options.ExplicitSchema, Is.Null);
    }

    [Test]
    public void WithInit_Enforcement_ProducesNewInstance()
    {
        var original = new StructuredOutputOptions();
        var modified = original with { Enforcement = SchemaEnforcement.JsonMode };

        Assert.Multiple(() =>
        {
            Assert.That(modified.Enforcement, Is.EqualTo(SchemaEnforcement.JsonMode));
            Assert.That(original.Enforcement, Is.EqualTo(SchemaEnforcement.Strict));
        });
    }

    [Test]
    public void WithInit_AllProperties_ArePreserved()
    {
        var serializerOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var options = new StructuredOutputOptions
        {
            Enforcement = SchemaEnforcement.JsonMode,
            MaxCorrectionAttempts = 2,
            SchemaName = "test_schema",
            SerializerOptions = serializerOptions,
            ExplicitSchema = """{ "type": "object" }"""
        };

        Assert.Multiple(() =>
        {
            Assert.That(options.Enforcement, Is.EqualTo(SchemaEnforcement.JsonMode));
            Assert.That(options.MaxCorrectionAttempts, Is.EqualTo(2));
            Assert.That(options.SchemaName, Is.EqualTo("test_schema"));
            Assert.That(options.SerializerOptions, Is.SameAs(serializerOptions));
            Assert.That(options.ExplicitSchema, Is.EqualTo("""{ "type": "object" }"""));
        });
    }

    [Test]
    public void Record_Equality_WorksCorrectly()
    {
        var a = new StructuredOutputOptions { Enforcement = SchemaEnforcement.Prompt };
        var b = new StructuredOutputOptions { Enforcement = SchemaEnforcement.Prompt };

        Assert.That(a, Is.EqualTo(b));
    }

    [Test]
    public void Record_Inequality_WhenPropertiesDiffer()
    {
        var a = new StructuredOutputOptions { Enforcement = SchemaEnforcement.Strict };
        var b = new StructuredOutputOptions { Enforcement = SchemaEnforcement.JsonMode };

        Assert.That(a, Is.Not.EqualTo(b));
    }
}
