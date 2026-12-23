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

    // --- Finding 2: snapshot caller-provided collections ---

    [Test]
    public void Successful_MultipleAttempts_SnapshotsAttemptList()
    {
        var mutableList = new List<StructuredOutputAttempt>
        {
            new()
            {
                Outcome = AttemptOutcome.Success,
                EffectiveMode = SchemaEnforcement.Strict,
                RawJson = """{ "orderId": "42" }""",
                PromptTokens = 10,
                CompletionTokens = 20
            }
        };

        var order = new LookupOrder("42");
        var result = StructuredOutputResult<LookupOrder>.Successful(
            order, SchemaEnforcement.Strict, mutableList);

        mutableList.Add(new StructuredOutputAttempt
        {
            Outcome = AttemptOutcome.SchemaMismatch,
            EffectiveMode = SchemaEnforcement.Strict,
            PromptTokens = 5,
            CompletionTokens = 5
        });

        Assert.That(result.Attempts, Has.Count.EqualTo(1),
            "Mutating the source list after creation must not affect the result");
    }

    [Test]
    public void Failed_SnapshotsAttemptAndDiagnosticLists()
    {
        var diag = new ValidationDiagnostic("/test", "error", Keyword: "type");
        var mutableDiagnostics = new List<ValidationDiagnostic> { diag };
        var mutableAttempts = new List<StructuredOutputAttempt>
        {
            new()
            {
                Outcome = AttemptOutcome.SchemaMismatch,
                EffectiveMode = SchemaEnforcement.JsonMode,
                Diagnostics = [diag],
                PromptTokens = 10,
                CompletionTokens = 20
            }
        };

        var result = StructuredOutputResult<FixturePurchaseOrder>.Failed(
            AttemptOutcome.SchemaMismatch,
            SchemaEnforcement.JsonMode,
            mutableAttempts,
            mutableDiagnostics);

        mutableAttempts.Clear();
        mutableDiagnostics.Clear();

        Assert.Multiple(() =>
        {
            Assert.That(result.Attempts, Has.Count.EqualTo(1),
                "Clearing source attempts must not affect the result");
            Assert.That(result.Diagnostics, Has.Count.EqualTo(1),
                "Clearing source diagnostics must not affect the result");
        });
    }

    [Test]
    public void Attempt_SnapshotsDiagnostics()
    {
        var mutableDiag = new List<ValidationDiagnostic>
        {
            new("/path", "original error")
        };

        var attempt = new StructuredOutputAttempt
        {
            Outcome = AttemptOutcome.SchemaMismatch,
            EffectiveMode = SchemaEnforcement.Strict,
            Diagnostics = mutableDiag
        };

        mutableDiag.Add(new ValidationDiagnostic("/other", "added later"));

        Assert.That(attempt.Diagnostics, Has.Count.EqualTo(1),
            "Mutating the source list after construction must not affect the attempt");
    }

    // --- Finding 3: preserve final-attempt diagnostics by default ---

    [Test]
    public void Failed_NullDiagnostics_InheritsFromFinalAttempt()
    {
        var attemptDiagnostics = new[]
        {
            new ValidationDiagnostic("/Lines/0/Quantity", "Expected integer", Keyword: "type")
        };
        var attempt = new StructuredOutputAttempt
        {
            Outcome = AttemptOutcome.SchemaMismatch,
            EffectiveMode = SchemaEnforcement.JsonMode,
            RawJson = FixtureJsonSamples.InvalidQuantityPurchaseOrder,
            Diagnostics = attemptDiagnostics,
            PromptTokens = 100,
            CompletionTokens = 50
        };

        var result = StructuredOutputResult<FixturePurchaseOrder>.Failed(
            AttemptOutcome.SchemaMismatch,
            SchemaEnforcement.JsonMode,
            [attempt]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Has.Count.EqualTo(1),
                "When diagnostics param is null, final attempt's diagnostics should be used");
            Assert.That(result.Diagnostics[0].InstancePath, Is.EqualTo("/Lines/0/Quantity"));
            Assert.That(result.Diagnostics[0].Keyword, Is.EqualTo("type"));
        });
    }

    [Test]
    public void Failed_ExplicitDiagnostics_OverrideFinalAttempt()
    {
        var attemptDiag = new ValidationDiagnostic("/attempt", "attempt-level");
        var explicitDiag = new ValidationDiagnostic("/explicit", "caller-override");
        var attempt = new StructuredOutputAttempt
        {
            Outcome = AttemptOutcome.SchemaMismatch,
            EffectiveMode = SchemaEnforcement.JsonMode,
            Diagnostics = [attemptDiag],
            PromptTokens = 10,
            CompletionTokens = 20
        };

        var result = StructuredOutputResult<FixturePurchaseOrder>.Failed(
            AttemptOutcome.SchemaMismatch,
            SchemaEnforcement.JsonMode,
            [attempt],
            diagnostics: [explicitDiag]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
            Assert.That(result.Diagnostics[0].InstancePath, Is.EqualTo("/explicit"),
                "Explicit diagnostics must override final attempt diagnostics");
        });
    }

    [Test]
    public void Failed_ZeroAttempts_PreflightCase_HasEmptyDiagnostics()
    {
        var result = StructuredOutputResult<FixturePurchaseOrder>.Failed(
            AttemptOutcome.ProviderFailure,
            SchemaEnforcement.Strict,
            [],
            errorMessage: "Preflight rejected: provider does not support strict mode");

        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Is.Empty);
            Assert.That(result.Attempts, Is.Empty);
            Assert.That(result.RawResponseJson, Is.Null);
            Assert.That(result.PromptTokens, Is.EqualTo(0));
            Assert.That(result.CompletionTokens, Is.EqualTo(0));
            Assert.That(result.ErrorMessage, Does.Contain("Preflight"));
        });
    }

    // --- Finding 3 (round 2): init accessors snapshot on every construction path ---

    [Test]
    public void InitAccessor_Diagnostics_SnapshotsMutableList()
    {
        var mutableDiag = new List<ValidationDiagnostic>
        {
            new("/path", "error", Keyword: "type")
        };

        var result = new StructuredOutputResult<LookupOrder>
        {
            IsSuccess = false,
            Outcome = AttemptOutcome.SchemaMismatch,
            EffectiveMode = SchemaEnforcement.JsonMode,
            Diagnostics = mutableDiag
        };

        mutableDiag.Add(new ValidationDiagnostic("/other", "added later"));

        Assert.That(result.Diagnostics, Has.Count.EqualTo(1),
            "Init accessor must snapshot the diagnostics list");
    }

    [Test]
    public void InitAccessor_Attempts_SnapshotsMutableList()
    {
        var mutableAttempts = new List<StructuredOutputAttempt>
        {
            new()
            {
                Outcome = AttemptOutcome.Success,
                EffectiveMode = SchemaEnforcement.Strict,
                PromptTokens = 10,
                CompletionTokens = 20
            }
        };

        var result = new StructuredOutputResult<LookupOrder>
        {
            IsSuccess = true,
            Outcome = AttemptOutcome.Success,
            EffectiveMode = SchemaEnforcement.Strict,
            Attempts = mutableAttempts
        };

        mutableAttempts.Add(new StructuredOutputAttempt
        {
            Outcome = AttemptOutcome.SchemaMismatch,
            EffectiveMode = SchemaEnforcement.Strict,
            PromptTokens = 5,
            CompletionTokens = 5
        });

        Assert.That(result.Attempts, Has.Count.EqualTo(1),
            "Init accessor must snapshot the attempts list");
    }

    [Test]
    public void WithExpression_Diagnostics_SnapshotsMutableList()
    {
        var original = StructuredOutputResult<LookupOrder>.Successful(
            new LookupOrder("42"),
            SchemaEnforcement.Strict,
            new StructuredOutputAttempt
            {
                Outcome = AttemptOutcome.Success,
                EffectiveMode = SchemaEnforcement.Strict,
                PromptTokens = 10,
                CompletionTokens = 20
            });

        var mutableDiag = new List<ValidationDiagnostic>
        {
            new("/test", "via with-expression")
        };

        var copy = original with { Diagnostics = mutableDiag };
        mutableDiag.Clear();

        Assert.That(copy.Diagnostics, Has.Count.EqualTo(1),
            "with-expression must trigger the snapshotting init accessor");
    }

    [Test]
    public void SingleAttemptFactory_Attempts_CannotCastToMutableList()
    {
        var result = StructuredOutputResult<LookupOrder>.Successful(
            new LookupOrder("42"),
            SchemaEnforcement.Strict,
            new StructuredOutputAttempt
            {
                Outcome = AttemptOutcome.Success,
                EffectiveMode = SchemaEnforcement.Strict,
                PromptTokens = 10,
                CompletionTokens = 20
            });

        Assert.That(result.Attempts, Is.Not.InstanceOf<List<StructuredOutputAttempt>>(),
            "Single-attempt factory must not expose a mutable List<T>");
    }
}
