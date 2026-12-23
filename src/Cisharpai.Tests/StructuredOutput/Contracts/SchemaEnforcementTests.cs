using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.Tests.StructuredOutput.Contracts;

[TestFixture]
public class SchemaEnforcementTests
{
    [TestCase(SchemaEnforcement.Strict)]
    [TestCase(SchemaEnforcement.JsonMode)]
    [TestCase(SchemaEnforcement.Prompt)]
    [TestCase(SchemaEnforcement.Auto)]
    public void AllValues_AreDefined(SchemaEnforcement mode)
    {
        Assert.That(Enum.IsDefined(mode), Is.True);
    }

    [Test]
    public void Enum_HasExactlyFourValues()
    {
        var values = Enum.GetValues<SchemaEnforcement>();
        Assert.That(values, Has.Length.EqualTo(4));
    }
}
