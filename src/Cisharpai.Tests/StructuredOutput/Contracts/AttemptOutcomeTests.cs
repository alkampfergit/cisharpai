using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.Tests.StructuredOutput.Contracts;

[TestFixture]
public class AttemptOutcomeTests
{
    [TestCase(AttemptOutcome.Success)]
    [TestCase(AttemptOutcome.ProviderFailure)]
    [TestCase(AttemptOutcome.Refusal)]
    [TestCase(AttemptOutcome.IncompleteResponse)]
    [TestCase(AttemptOutcome.JsonSyntaxError)]
    [TestCase(AttemptOutcome.SchemaMismatch)]
    [TestCase(AttemptOutcome.BindingFailure)]
    [TestCase(AttemptOutcome.ConfigurationFailure)]
    public void AllValues_AreDefined(AttemptOutcome outcome)
    {
        Assert.That(Enum.IsDefined(outcome), Is.True);
    }

    [Test]
    public void Enum_HasExactlyEightValues()
    {
        var values = Enum.GetValues<AttemptOutcome>();
        Assert.That(values, Has.Length.EqualTo(8));
    }
}
