using Cisharpai.Models;
using Cisharpai.StructuredOutput.Contracts;
using Cisharpai.Tests.StructuredOutput.Fixtures;

namespace Cisharpai.Tests.StructuredOutput.Contracts;

[TestFixture]
public class StructuredOutputResultTests
{
    [Test]
    public void Successful_SingleAttempt_SetsAllFields()
    {
        var attempt = new StructuredOutputAttempt
        {
            Outcome = AttemptOutcome.Success,
            EffectiveMode = SchemaEnforcement.Strict,
            RawJson = """{ "orderId": "42" }""",
            PromptTokens = 100,
            CompletionTokens = 50
        };

        var order = new LookupOrder("42");
        var result = StructuredOutputResult<LookupOrder>.Successful(
            order, SchemaEnforcement.Strict, attempt);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.Not.Null);
            Assert.That(result.Value!.OrderId, Is.EqualTo("42"));
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
            Assert.That(result.Diagnostics, Is.Empty);
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.PromptTokens, Is.EqualTo(100));
            Assert.That(result.CompletionTokens, Is.EqualTo(50));
            Assert.That(result.RawResponseJson, Is.EqualTo("""{ "orderId": "42" }"""));
            Assert.That(result.ErrorMessage, Is.Null);
            Assert.That(result.Refusal, Is.Null);
        });
    }

    [Test]
    public void Successful_MultipleAttempts_SumsTokens()
    {
        var attempts = new[]
        {
            new StructuredOutputAttempt
            {
                Outcome = AttemptOutcome.SchemaMismatch,
                EffectiveMode = SchemaEnforcement.Strict,
                RawJson = """{ "orderId": "42", "quantity": "three" }""",
                PromptTokens = 100,
                CompletionTokens = 50
            },
            new StructuredOutputAttempt
            {
                Outcome = AttemptOutcome.Success,
                EffectiveMode = SchemaEnforcement.Strict,
                RawJson = """{ "orderId": "42" }""",
                PromptTokens = 120,
                CompletionTokens = 40
            }
        };

        var order = new LookupOrder("42");
        var result = StructuredOutputResult<LookupOrder>.Successful(
            order, SchemaEnforcement.Strict, attempts);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(220));
            Assert.That(result.CompletionTokens, Is.EqualTo(90));
            Assert.That(result.RawResponseJson, Is.EqualTo("""{ "orderId": "42" }"""));
        });
    }

    [Test]
    public void Failed_PreservesOutcomeAndDiagnostics()
    {
        var diagnostics = new[]
        {
            new ValidationDiagnostic("/Lines/0/Quantity", "Expected integer, got string", Keyword: "type")
        };
        var attempt = new StructuredOutputAttempt
        {
            Outcome = AttemptOutcome.SchemaMismatch,
            EffectiveMode = SchemaEnforcement.JsonMode,
            RawJson = FixtureJsonSamples.InvalidQuantityPurchaseOrder,
            Diagnostics = diagnostics,
            PromptTokens = 100,
            CompletionTokens = 50
        };

        var result = StructuredOutputResult<FixturePurchaseOrder>.Failed(
            AttemptOutcome.SchemaMismatch,
            SchemaEnforcement.JsonMode,
            [attempt],
            diagnostics,
            errorMessage: "Schema validation failed");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Value, Is.Null);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
            Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
            Assert.That(result.Diagnostics[0].InstancePath, Is.EqualTo("/Lines/0/Quantity"));
            Assert.That(result.ErrorMessage, Is.EqualTo("Schema validation failed"));
            Assert.That(result.Refusal, Is.Null);
        });
    }

    [Test]
    public void Failed_Refusal_PreservesRefusalReason()
    {
        var attempt = new StructuredOutputAttempt
        {
            Outcome = AttemptOutcome.Refusal,
            EffectiveMode = SchemaEnforcement.Strict,
            PromptTokens = 50,
            CompletionTokens = 10,
            SourceResponse = new ChatCompletionResponse(
                Content: string.Empty,
                Model: "test-model",
                PromptTokens: 50,
                CompletionTokens: 10,
                Refusal: "I cannot generate this content.")
        };

        var result = StructuredOutputResult<FixturePurchaseOrder>.Failed(
            AttemptOutcome.Refusal,
            SchemaEnforcement.Strict,
            [attempt],
            refusal: "I cannot generate this content.");

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Refusal));
            Assert.That(result.Refusal, Is.EqualTo("I cannot generate this content."));
        });
    }

    [Test]
    public void Failed_ProviderFailure_HasZeroTokensWhenNoAttempts()
    {
        var attempt = new StructuredOutputAttempt
        {
            Outcome = AttemptOutcome.ProviderFailure,
            EffectiveMode = SchemaEnforcement.Strict,
            PromptTokens = 0,
            CompletionTokens = 0,
            SourceResponse = ChatCompletionResponse.Error("Service unavailable")
        };

        var result = StructuredOutputResult<FixturePurchaseOrder>.Failed(
            AttemptOutcome.ProviderFailure,
            SchemaEnforcement.Strict,
            [attempt],
            errorMessage: "Service unavailable");

        Assert.Multiple(() =>
        {
            Assert.That(result.PromptTokens, Is.EqualTo(0));
            Assert.That(result.CompletionTokens, Is.EqualTo(0));
            Assert.That(result.ErrorMessage, Is.EqualTo("Service unavailable"));
        });
    }
}
