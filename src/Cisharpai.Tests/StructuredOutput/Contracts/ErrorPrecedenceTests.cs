using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.Tests.StructuredOutput.Contracts;

[TestFixture]
public class ErrorPrecedenceTests
{
    [Test]
    public void Higher_ProviderFailure_WinsOverEverything()
    {
        foreach (var other in Enum.GetValues<AttemptOutcome>())
        {
            var winner = ErrorPrecedence.Higher(AttemptOutcome.ProviderFailure, other);
            if (other == AttemptOutcome.Success)
                Assert.That(winner, Is.EqualTo(AttemptOutcome.ProviderFailure));
            else
                Assert.That(winner, Is.EqualTo(AttemptOutcome.ProviderFailure),
                    $"ProviderFailure should beat {other}");
        }
    }

    [Test]
    public void Higher_Refusal_BeatsNonTerminalOutcomes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ErrorPrecedence.Higher(AttemptOutcome.Refusal, AttemptOutcome.JsonSyntaxError),
                Is.EqualTo(AttemptOutcome.Refusal));
            Assert.That(ErrorPrecedence.Higher(AttemptOutcome.Refusal, AttemptOutcome.SchemaMismatch),
                Is.EqualTo(AttemptOutcome.Refusal));
            Assert.That(ErrorPrecedence.Higher(AttemptOutcome.Refusal, AttemptOutcome.BindingFailure),
                Is.EqualTo(AttemptOutcome.Refusal));
        });
    }

    [Test]
    public void Higher_Success_AlwaysLoses()
    {
        foreach (var other in Enum.GetValues<AttemptOutcome>())
        {
            var winner = ErrorPrecedence.Higher(AttemptOutcome.Success, other);
            Assert.That(winner, Is.EqualTo(other),
                $"Success should yield to {other}");
        }
    }

    [Test]
    public void Higher_IsCommutative()
    {
        var values = Enum.GetValues<AttemptOutcome>();
        foreach (var left in values)
        {
            foreach (var right in values)
            {
                var forward = ErrorPrecedence.Higher(left, right);
                var reverse = ErrorPrecedence.Higher(right, left);
                Assert.That(forward, Is.EqualTo(reverse),
                    $"Higher({left}, {right}) should equal Higher({right}, {left})");
            }
        }
    }

    [Test]
    public void IsTerminal_CorrectForAllOutcomes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ErrorPrecedence.IsTerminal(AttemptOutcome.ProviderFailure), Is.True);
            Assert.That(ErrorPrecedence.IsTerminal(AttemptOutcome.Refusal), Is.True);
            Assert.That(ErrorPrecedence.IsTerminal(AttemptOutcome.IncompleteResponse), Is.True);
            Assert.That(ErrorPrecedence.IsTerminal(AttemptOutcome.ConfigurationFailure), Is.True);
            Assert.That(ErrorPrecedence.IsTerminal(AttemptOutcome.JsonSyntaxError), Is.False);
            Assert.That(ErrorPrecedence.IsTerminal(AttemptOutcome.SchemaMismatch), Is.False);
            Assert.That(ErrorPrecedence.IsTerminal(AttemptOutcome.BindingFailure), Is.False);
            Assert.That(ErrorPrecedence.IsTerminal(AttemptOutcome.Success), Is.False);
        });
    }

    [Test]
    public void IsCorrectable_CorrectForAllOutcomes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ErrorPrecedence.IsCorrectable(AttemptOutcome.JsonSyntaxError), Is.True);
            Assert.That(ErrorPrecedence.IsCorrectable(AttemptOutcome.SchemaMismatch), Is.True);
            Assert.That(ErrorPrecedence.IsCorrectable(AttemptOutcome.BindingFailure), Is.True);
            Assert.That(ErrorPrecedence.IsCorrectable(AttemptOutcome.ProviderFailure), Is.False);
            Assert.That(ErrorPrecedence.IsCorrectable(AttemptOutcome.Refusal), Is.False);
            Assert.That(ErrorPrecedence.IsCorrectable(AttemptOutcome.IncompleteResponse), Is.False);
            Assert.That(ErrorPrecedence.IsCorrectable(AttemptOutcome.ConfigurationFailure), Is.False);
            Assert.That(ErrorPrecedence.IsCorrectable(AttemptOutcome.Success), Is.False);
        });
    }

    [Test]
    public void GetPrecedenceOrder_ContainsSevenErrorOutcomes()
    {
        var order = ErrorPrecedence.GetPrecedenceOrder();
        Assert.That(order, Has.Count.EqualTo(7));
        Assert.That(order, Does.Not.Contain(AttemptOutcome.Success));
    }

    [Test]
    public void GetPrecedenceOrder_ProviderFailureIsFirst()
    {
        var order = ErrorPrecedence.GetPrecedenceOrder();
        Assert.That(order[0], Is.EqualTo(AttemptOutcome.ProviderFailure));
    }

    [Test]
    public void GetPrecedenceOrder_BindingFailureIsLast()
    {
        var order = ErrorPrecedence.GetPrecedenceOrder();
        Assert.That(order[^1], Is.EqualTo(AttemptOutcome.BindingFailure));
    }

    [Test]
    public void GetPrecedenceOrder_ConfigurationFailureBeforeCorrectableErrors()
    {
        var order = ErrorPrecedence.GetPrecedenceOrder();
        var configIdx = order.ToList().IndexOf(AttemptOutcome.ConfigurationFailure);
        var jsonIdx = order.ToList().IndexOf(AttemptOutcome.JsonSyntaxError);
        Assert.That(configIdx, Is.LessThan(jsonIdx));
    }

    [Test]
    public void ConfigurationFailure_EnumValueIsSeven()
    {
        Assert.That((int)AttemptOutcome.ConfigurationFailure, Is.EqualTo(7));
    }

    [Test]
    public void GetPrecedenceOrder_IsImmutable_CannotCastToArray()
    {
        var order = ErrorPrecedence.GetPrecedenceOrder();
        Assert.That(order, Is.Not.InstanceOf<AttemptOutcome[]>(),
            "GetPrecedenceOrder must not expose the backing array");
    }

    [Test]
    public void GetPrecedenceOrder_ReturnsSameInstanceEachCall()
    {
        var first = ErrorPrecedence.GetPrecedenceOrder();
        var second = ErrorPrecedence.GetPrecedenceOrder();
        Assert.That(ReferenceEquals(first, second), Is.True,
            "Should return the same read-only wrapper each time");
    }
}
