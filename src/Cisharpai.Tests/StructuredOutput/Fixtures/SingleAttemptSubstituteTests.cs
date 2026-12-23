using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.Tests.StructuredOutput.Fixtures;

[TestFixture]
public class SingleAttemptSubstituteTests
{
    [Test]
    public void ReturnsSuccess_ProducesSuccessAttempt()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsSuccess(FixtureJsonSamples.ValidPurchaseOrder);

        var attempt = sub.Execute();

        Assert.Multiple(() =>
        {
            Assert.That(attempt.Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(attempt.RawJson, Is.EqualTo(FixtureJsonSamples.ValidPurchaseOrder));
            Assert.That(attempt.PromptTokens, Is.GreaterThan(0));
            Assert.That(attempt.CompletionTokens, Is.GreaterThan(0));
            Assert.That(attempt.SourceResponse, Is.Not.Null);
            Assert.That(attempt.SourceResponse!.IsSuccess, Is.True);
        });
    }

    [Test]
    public void ReturnsFailure_ProducesSchemaMismatch()
    {
        var diagnostics = new[]
        {
            new ValidationDiagnostic("/Lines/0/Quantity", "Expected integer", Keyword: "type")
        };

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(
                AttemptOutcome.SchemaMismatch,
                rawJson: FixtureJsonSamples.InvalidQuantityPurchaseOrder,
                diagnostics: diagnostics);

        var attempt = sub.Execute();

        Assert.Multiple(() =>
        {
            Assert.That(attempt.Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));
            Assert.That(attempt.Diagnostics, Has.Count.EqualTo(1));
            Assert.That(attempt.Diagnostics[0].Keyword, Is.EqualTo("type"));
            Assert.That(attempt.RawJson, Is.Not.Null);
        });
    }

    [Test]
    public void ReturnsRefusal_ProducesRefusalAttempt()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsRefusal("Safety concern");

        var attempt = sub.Execute();

        Assert.Multiple(() =>
        {
            Assert.That(attempt.Outcome, Is.EqualTo(AttemptOutcome.Refusal));
            Assert.That(attempt.SourceResponse, Is.Not.Null);
            Assert.That(attempt.SourceResponse!.Refusal, Is.EqualTo("Safety concern"));
        });
    }

    [Test]
    public void Chaining_ProducesSequentialOutcomes()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.JsonSyntaxError, rawJson: FixtureJsonSamples.MalformedJson)
            .ReturnsSuccess(FixtureJsonSamples.ValidPurchaseOrder);

        Assert.That(sub.Remaining, Is.EqualTo(2));

        var first = sub.Execute();
        Assert.That(first.Outcome, Is.EqualTo(AttemptOutcome.JsonSyntaxError));
        Assert.That(sub.Remaining, Is.EqualTo(1));

        var second = sub.Execute();
        Assert.That(second.Outcome, Is.EqualTo(AttemptOutcome.Success));
        Assert.That(sub.Remaining, Is.EqualTo(0));
    }

    [Test]
    public void Execute_WhenEmpty_Throws()
    {
        var sub = new SingleAttemptSubstitute();

        Assert.Throws<InvalidOperationException>(() => sub.Execute());
    }

    [Test]
    public void ProviderFailure_SetsSourceResponseError()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(
                AttemptOutcome.ProviderFailure,
                errorMessage: "Service unavailable");

        var attempt = sub.Execute();

        Assert.Multiple(() =>
        {
            Assert.That(attempt.Outcome, Is.EqualTo(AttemptOutcome.ProviderFailure));
            Assert.That(attempt.SourceResponse, Is.Not.Null);
            Assert.That(attempt.SourceResponse!.IsSuccess, Is.False);
            Assert.That(attempt.SourceResponse.ErrorMessage, Is.EqualTo("Service unavailable"));
        });
    }

    [Test]
    public void CustomTokenCounts_ArePreserved()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsSuccess(
                FixtureJsonSamples.ValidPurchaseOrder,
                promptTokens: 500,
                completionTokens: 200);

        var attempt = sub.Execute();

        Assert.Multiple(() =>
        {
            Assert.That(attempt.PromptTokens, Is.EqualTo(500));
            Assert.That(attempt.CompletionTokens, Is.EqualTo(200));
        });
    }
}
