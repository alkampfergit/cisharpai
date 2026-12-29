using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Cisharpai.Features.Chat;
using Cisharpai.Models;
using Cisharpai.StructuredOutput.Attempts;
using Cisharpai.StructuredOutput.Contracts;
using Cisharpai.StructuredOutput.Correction;
using Cisharpai.Tests.StructuredOutput.Fixtures;
using NSubstitute;

namespace Cisharpai.Tests.StructuredOutput.Correction;

[TestFixture]
public sealed class CorrectionOrchestratorTests
{
    private sealed record TestOrder(int Amount);

    private static readonly ChatCompletionRequest DefaultRequest = new(
        Messages: new[]
        {
            new LlmMessage(LlmRole.System, "You are a helpful assistant."),
            new LlmMessage(LlmRole.User, "Extract the order.")
        });

    private static Func<ChatCompletionRequest, StructuredOutputOptions, CancellationToken,
        Task<StructuredOutputResult<T>>> WrapSubstitute<T>(
        SingleAttemptSubstitute sub,
        Action<int, ChatCompletionRequest>? onCall = null)
    {
        var callCount = 0;
        return (req, opts, ct) =>
        {
            callCount++;
            onCall?.Invoke(callCount, req);

            var attempt = sub.Execute();

            if (attempt.Outcome == AttemptOutcome.Success)
            {
                var value = JsonSerializer.Deserialize<T>(attempt.RawJson!);
                return Task.FromResult(
                    StructuredOutputResult<T>.Successful(value!, attempt.EffectiveMode, attempt));
            }

            return Task.FromResult(
                StructuredOutputResult<T>.Failed(
                    attempt.Outcome,
                    attempt.EffectiveMode,
                    [attempt],
                    attempt.Diagnostics,
                    attempt.SourceResponse?.ErrorMessage,
                    attempt.SourceResponse?.Refusal));
        };
    }

    // ── Invalid → Valid ────────────────────────────────────────────────

    [Test]
    public async Task InvalidThenValid_SucceedsOnSecondAttempt()
    {
        var diagnostics = new List<ValidationDiagnostic>
        {
            new("/Amount", "Expected integer, got string")
        };

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.SchemaMismatch,
                rawJson: "{\"Amount\":\"not-a-number\"}",
                diagnostics: diagnostics,
                promptTokens: 15, completionTokens: 25)
            .ReturnsSuccess("{\"Amount\":42}",
                promptTokens: 20, completionTokens: 30);

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options, WrapSubstitute<TestOrder>(sub));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value!.Amount, Is.EqualTo(42));
        Assert.That(result.Attempts, Has.Count.EqualTo(2));
        Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));
        Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
        Assert.That(result.PromptTokens, Is.EqualTo(35));
        Assert.That(result.CompletionTokens, Is.EqualTo(55));
    }

    // ── Repeated Invalid → Exhaustion ──────────────────────────────────

    [Test]
    public async Task RepeatedInvalid_ExhaustsAndReturnsAllAttempts()
    {
        var diagnostics = new List<ValidationDiagnostic>
        {
            new("/Amount", "Expected integer, got string")
        };

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.SchemaMismatch,
                rawJson: "{\"Amount\":\"bad1\"}", diagnostics: diagnostics,
                promptTokens: 10, completionTokens: 20)
            .ReturnsFailure(AttemptOutcome.SchemaMismatch,
                rawJson: "{\"Amount\":\"bad2\"}", diagnostics: diagnostics,
                promptTokens: 10, completionTokens: 20)
            .ReturnsFailure(AttemptOutcome.SchemaMismatch,
                rawJson: "{\"Amount\":\"bad3\"}", diagnostics: diagnostics,
                promptTokens: 10, completionTokens: 20);

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options, WrapSubstitute<TestOrder>(sub));

        Assert.That(result.IsSuccess, Is.False);
        Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));
        Assert.That(result.Attempts, Has.Count.EqualTo(3));
        Assert.That(result.PromptTokens, Is.EqualTo(30));
        Assert.That(result.CompletionTokens, Is.EqualTo(60));
    }

    [Test]
    public async Task RepeatedInvalid_ExactCallCount()
    {
        var callCount = 0;
        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.JsonSyntaxError, rawJson: "not json")
            .ReturnsFailure(AttemptOutcome.JsonSyntaxError, rawJson: "still not json")
            .ReturnsFailure(AttemptOutcome.JsonSyntaxError, rawJson: "nope");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };

        await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, _) => callCount = n));

        Assert.That(callCount, Is.EqualTo(3));
        Assert.That(sub.Remaining, Is.EqualTo(0));
    }

    // ── Zero Budget ────────────────────────────────────────────────────

    [Test]
    public async Task ZeroBudget_Success_PassesThrough()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsSuccess("{\"Amount\":1}");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 0 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options, WrapSubstitute<TestOrder>(sub));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Attempts, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ZeroBudget_Failure_SingleAttemptOnly()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.SchemaMismatch, rawJson: "{}");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 0 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options, WrapSubstitute<TestOrder>(sub));

        Assert.That(result.IsSuccess, Is.False);
        Assert.That(result.Attempts, Has.Count.EqualTo(1));
        Assert.That(sub.Remaining, Is.EqualTo(0));
    }

    // ── Negative Budget ────────────────────────────────────────────────

    [Test]
    public void NegativeBudget_ThrowsBeforeDispatch()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsSuccess("{\"Amount\":1}");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = -1 };

        Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
                DefaultRequest, options, WrapSubstitute<TestOrder>(sub)));

        Assert.That(sub.Remaining, Is.EqualTo(1), "No calls should have been made");
    }

    // ── Terminal Outcomes ───────────────────────────────────────────────

    [TestCase(AttemptOutcome.ProviderFailure)]
    [TestCase(AttemptOutcome.Refusal)]
    [TestCase(AttemptOutcome.IncompleteResponse)]
    [TestCase(AttemptOutcome.ConfigurationFailure)]
    public async Task TerminalOutcome_StopsImmediately(AttemptOutcome terminal)
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(terminal, errorMessage: "terminal stop");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 3 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options, WrapSubstitute<TestOrder>(sub));

        Assert.That(result.IsSuccess, Is.False);
        Assert.That(result.Outcome, Is.EqualTo(terminal));
        Assert.That(result.Attempts, Has.Count.EqualTo(1));
        Assert.That(sub.Remaining, Is.EqualTo(0));
    }

    [Test]
    public async Task Refusal_PreservesRefusalReason()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsRefusal("I cannot produce harmful content.");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options, WrapSubstitute<TestOrder>(sub));

        Assert.That(result.IsSuccess, Is.False);
        Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Refusal));
        Assert.That(result.Refusal, Is.EqualTo("I cannot produce harmful content."));
    }

    // ── Cancellation ───────────────────────────────────────────────────

    [Test]
    public void Cancellation_BeforeFirstAttempt_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var sub = new SingleAttemptSubstitute()
            .ReturnsSuccess("{\"Amount\":1}");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
                DefaultRequest, options, WrapSubstitute<TestOrder>(sub), cts.Token));

        Assert.That(sub.Remaining, Is.EqualTo(1), "No calls should have been made");
    }

    [Test]
    public void Cancellation_BetweenAttempts_ThrowsAfterFirstCall()
    {
        using var cts = new CancellationTokenSource();

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.SchemaMismatch, rawJson: "{}")
            .ReturnsSuccess("{\"Amount\":42}");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        var callCount = 0;
        Func<ChatCompletionRequest, StructuredOutputOptions, CancellationToken,
            Task<StructuredOutputResult<TestOrder>>> executor = (req, opts, ct) =>
        {
            callCount++;
            var attempt = sub.Execute();

            if (callCount == 1)
                cts.Cancel();

            if (attempt.Outcome == AttemptOutcome.Success)
            {
                return Task.FromResult(
                    StructuredOutputResult<TestOrder>.Successful(
                        JsonSerializer.Deserialize<TestOrder>(attempt.RawJson!)!,
                        attempt.EffectiveMode, attempt));
            }

            return Task.FromResult(
                StructuredOutputResult<TestOrder>.Failed(
                    attempt.Outcome, attempt.EffectiveMode, [attempt],
                    attempt.Diagnostics));
        };

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
                DefaultRequest, options, executor, cts.Token));

        Assert.That(callCount, Is.EqualTo(1), "Only one call before cancellation");
    }

    // ── Caller Messages Unchanged ──────────────────────────────────────

    [Test]
    public async Task CallerMessages_NotMutated()
    {
        var originalMessages = new List<LlmMessage>
        {
            new(LlmRole.System, "System prompt"),
            new(LlmRole.User, "Extract order from: 42 widgets")
        }.AsReadOnly();

        var request = new ChatCompletionRequest(Messages: originalMessages);
        var messagesBefore = originalMessages.ToList();

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.SchemaMismatch, rawJson: "{\"Amount\":\"bad\"}")
            .ReturnsSuccess("{\"Amount\":42}");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            request, options, WrapSubstitute<TestOrder>(sub));

        Assert.That(request.Messages, Has.Count.EqualTo(messagesBefore.Count));
        for (var i = 0; i < messagesBefore.Count; i++)
        {
            Assert.That(request.Messages[i].Role, Is.EqualTo(messagesBefore[i].Role));
            Assert.That(request.Messages[i].Content, Is.EqualTo(messagesBefore[i].Content));
        }
    }

    // ── Ordered Usage ──────────────────────────────────────────────────

    [Test]
    public async Task OrderedUsage_AcrossFailedAndSuccessful()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.SchemaMismatch,
                rawJson: "{\"Amount\":\"x\"}",
                diagnostics: [new ValidationDiagnostic("/Amount", "wrong type")],
                promptTokens: 100, completionTokens: 50)
            .ReturnsFailure(AttemptOutcome.BindingFailure,
                rawJson: "{\"Amount\":null}",
                diagnostics: [new ValidationDiagnostic("/Amount", "null not allowed")],
                promptTokens: 120, completionTokens: 60)
            .ReturnsSuccess("{\"Amount\":42}",
                promptTokens: 140, completionTokens: 70);

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options, WrapSubstitute<TestOrder>(sub));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Attempts, Has.Count.EqualTo(3));

        Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));
        Assert.That(result.Attempts[0].PromptTokens, Is.EqualTo(100));
        Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
        Assert.That(result.Attempts[1].PromptTokens, Is.EqualTo(120));
        Assert.That(result.Attempts[2].Outcome, Is.EqualTo(AttemptOutcome.Success));
        Assert.That(result.Attempts[2].PromptTokens, Is.EqualTo(140));

        Assert.That(result.PromptTokens, Is.EqualTo(360));
        Assert.That(result.CompletionTokens, Is.EqualTo(180));
    }

    // ── Feedback Content ───────────────────────────────────────────────

    [Test]
    public async Task Feedback_IncludesDiagnosticPaths()
    {
        ChatCompletionRequest? correctionRequest = null;

        var diagnostics = new List<ValidationDiagnostic>
        {
            new("/Lines/0/Quantity", "Expected integer, got string"),
            new("/CustomerName", "Required property missing")
        };

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.SchemaMismatch,
                rawJson: "{\"bad\":true}", diagnostics: diagnostics)
            .ReturnsSuccess("{\"Amount\":1}");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, req) =>
            {
                if (n == 2) correctionRequest = req;
            }));

        Assert.That(correctionRequest, Is.Not.Null);

        var msgs = correctionRequest!.Messages;
        Assert.That(msgs, Has.Count.EqualTo(4));

        Assert.That(msgs[0].Role, Is.EqualTo(LlmRole.System));
        Assert.That(msgs[1].Role, Is.EqualTo(LlmRole.User));
        Assert.That(msgs[2].Role, Is.EqualTo(LlmRole.Assistant));
        Assert.That(msgs[2].Content, Is.EqualTo("{\"bad\":true}"));
        Assert.That(msgs[3].Role, Is.EqualTo(LlmRole.User));
        Assert.That(msgs[3].Content, Does.Contain("/Lines/0/Quantity"));
        Assert.That(msgs[3].Content, Does.Contain("/CustomerName"));
        Assert.That(msgs[3].Content, Does.Contain("validation errors"));
    }

    [Test]
    public async Task Feedback_WithoutDiagnostics_UsesGenericMessage()
    {
        ChatCompletionRequest? correctionRequest = null;

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.JsonSyntaxError, rawJson: "not-json")
            .ReturnsSuccess("{\"Amount\":1}");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, req) =>
            {
                if (n == 2) correctionRequest = req;
            }));

        Assert.That(correctionRequest, Is.Not.Null);
        var feedbackMsg = correctionRequest!.Messages[^1];
        Assert.That(feedbackMsg.Content, Does.Contain("not valid JSON"));
    }

    // ── int.MaxValue Budget ──────────────────────────────────────────────

    [Test]
    public async Task MaxValueBudget_FirstCallSuccess_ExecutesOnce()
    {
        var callCount = 0;
        var sub = new SingleAttemptSubstitute()
            .ReturnsSuccess("{\"Amount\":99}");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = int.MaxValue };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, _) => callCount = n));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value!.Amount, Is.EqualTo(99));
        Assert.That(result.Attempts, Has.Count.EqualTo(1));
        Assert.That(callCount, Is.EqualTo(1));
    }

    // ── Unsupported Mode / Schema at Zero Budget ───────────────────────

    [Test]
    public async Task ZeroBudget_PreflightRejection_PreservesDiagnosticsWithNoCalls()
    {
        var diagnostics = new List<ValidationDiagnostic>
        {
            new("$.mode", "Requested enforcement mode is not supported by the provider"),
            new("$.schema", "Schema contains unsupported keywords: oneOf")
        };

        var callCount = 0;

        Func<ChatCompletionRequest, StructuredOutputOptions, CancellationToken,
            Task<StructuredOutputResult<TestOrder>>> executor = (_, _, _) =>
        {
            callCount++;
            return Task.FromResult(
                StructuredOutputResult<TestOrder>.Failed(
                    AttemptOutcome.ProviderFailure,
                    SchemaEnforcement.Strict,
                    attempts: Array.Empty<StructuredOutputAttempt>(),
                    diagnostics: diagnostics,
                    errorMessage: "Preflight rejected: unsupported mode"));
        };

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 0 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options, executor);

        Assert.That(result.IsSuccess, Is.False);
        Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ProviderFailure));
        Assert.That(result.ErrorMessage, Is.EqualTo("Preflight rejected: unsupported mode"));
        Assert.That(result.Attempts, Is.Empty);
        Assert.That(callCount, Is.EqualTo(1));

        Assert.That(result.Diagnostics, Has.Count.EqualTo(2));
        Assert.That(result.Diagnostics[0].InstancePath, Is.EqualTo("$.mode"));
        Assert.That(result.Diagnostics[0].Message,
            Does.Contain("not supported by the provider"));
        Assert.That(result.Diagnostics[1].InstancePath, Is.EqualTo("$.schema"));
        Assert.That(result.Diagnostics[1].Message,
            Does.Contain("unsupported keywords"));
    }

    // ── Configuration vs Correctable Binding ─────────────────────────

    [Test]
    public async Task ConfigurationFailure_StopsAfterOneCall()
    {
        var callCount = 0;
        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.ConfigurationFailure,
                rawJson: "{\"Amount\":42}",
                diagnostics: [new ValidationDiagnostic("$", "Abstract types cannot be deserialized")],
                promptTokens: 10, completionTokens: 20)
            .ReturnsSuccess("{\"Amount\":1}");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 3 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, _) => callCount = n));

        Assert.That(result.IsSuccess, Is.False);
        Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
        Assert.That(result.Attempts, Has.Count.EqualTo(1));
        Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
        Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
        Assert.That(result.PromptTokens, Is.EqualTo(10));
        Assert.That(result.CompletionTokens, Is.EqualTo(20));
        Assert.That(callCount, Is.EqualTo(1));
        Assert.That(sub.Remaining, Is.EqualTo(1));
    }

    [Test]
    public async Task CorrectableBindingFailure_RetriesUntilSuccess()
    {
        var callCount = 0;
        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.BindingFailure,
                rawJson: "{\"Amount\":null}",
                diagnostics: [new ValidationDiagnostic("$.Amount", "Cannot deserialize null to int")],
                promptTokens: 10, completionTokens: 20)
            .ReturnsFailure(AttemptOutcome.BindingFailure,
                rawJson: "{\"Amount\":\"text\"}",
                diagnostics: [new ValidationDiagnostic("$.Amount", "Cannot convert string to int")],
                promptTokens: 12, completionTokens: 22)
            .ReturnsSuccess("{\"Amount\":42}",
                promptTokens: 14, completionTokens: 24);

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, _) => callCount = n));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value!.Amount, Is.EqualTo(42));
        Assert.That(result.Attempts, Has.Count.EqualTo(3));
        Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
        Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
        Assert.That(result.Attempts[2].Outcome, Is.EqualTo(AttemptOutcome.Success));
        Assert.That(callCount, Is.EqualTo(3));
        Assert.That(result.PromptTokens, Is.EqualTo(36));
        Assert.That(result.CompletionTokens, Is.EqualTo(66));
        Assert.That(sub.Remaining, Is.EqualTo(0));
    }

    // ── Polymorphic Binding — Missing Discriminator Corrected ────────

    [Test]
    public async Task PolymorphicBindingFailure_GenericBinding_CorrectedOnRetry()
    {
        var callCount = 0;
        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.BindingFailure,
                rawJson: """{"Amount":42}""",
                diagnostics: [new ValidationDiagnostic("$", "Missing type discriminator for polymorphic type")],
                promptTokens: 15, completionTokens: 25)
            .ReturnsSuccess("""{"Amount":42}""",
                promptTokens: 20, completionTokens: 30);

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, _) => callCount = n));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    [Test]
    public async Task ConfigurationFailure_UnsupportedContract_ExactlyOneCall()
    {
        var callCount = 0;
        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.ConfigurationFailure,
                rawJson: """{"Value":"test"}""",
                diagnostics: [new ValidationDiagnostic("$", "Abstract types without polymorphic metadata cannot be deserialized")],
                promptTokens: 10, completionTokens: 20)
            .ReturnsSuccess("""{"Amount":1}""");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 3 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, _) => callCount = n));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
            Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
            Assert.That(sub.Remaining, Is.EqualTo(1));
        });
    }

    // ── Blank Assistant Messages ──────────────────────────────────────

    [Test]
    public async Task BlankResponse_ThenValid_SkipsAssistantMessageRetainsFeedback()
    {
        ChatCompletionRequest? correctionRequest = null;
        var callCount = 0;

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.JsonSyntaxError,
                rawJson: "   ",
                promptTokens: 10, completionTokens: 5)
            .ReturnsSuccess("{\"Amount\":7}",
                promptTokens: 15, completionTokens: 10);

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, req) =>
            {
                callCount = n;
                if (n == 2) correctionRequest = req;
            }));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value!.Amount, Is.EqualTo(7));
        Assert.That(callCount, Is.EqualTo(2));

        Assert.That(correctionRequest, Is.Not.Null);
        var msgs = correctionRequest!.Messages;
        Assert.That(msgs, Has.Count.EqualTo(3));
        Assert.That(msgs[0].Role, Is.EqualTo(LlmRole.System));
        Assert.That(msgs[1].Role, Is.EqualTo(LlmRole.User));
        Assert.That(msgs[2].Role, Is.EqualTo(LlmRole.User));
        Assert.That(msgs[2].Content, Does.Contain("not valid JSON"));
    }

    [Test]
    public async Task EmptyResponse_ThenValid_SkipsAssistantMessage()
    {
        ChatCompletionRequest? correctionRequest = null;

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.JsonSyntaxError,
                rawJson: "",
                promptTokens: 10, completionTokens: 5)
            .ReturnsSuccess("{\"Amount\":3}",
                promptTokens: 15, completionTokens: 10);

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, req) =>
            {
                if (n == 2) correctionRequest = req;
            }));

        Assert.That(correctionRequest, Is.Not.Null);
        var msgs = correctionRequest!.Messages;
        Assert.That(msgs, Has.Count.EqualTo(3));
        Assert.That(msgs.Any(m => m.Role == LlmRole.Assistant), Is.False);
    }

    [Test]
    public async Task NullRawJson_ThenValid_SkipsAssistantMessage()
    {
        ChatCompletionRequest? correctionRequest = null;

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.BindingFailure,
                rawJson: null,
                promptTokens: 10, completionTokens: 5)
            .ReturnsSuccess("{\"Amount\":5}",
                promptTokens: 15, completionTokens: 10);

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, req) =>
            {
                if (n == 2) correctionRequest = req;
            }));

        Assert.That(correctionRequest, Is.Not.Null);
        var msgs = correctionRequest!.Messages;
        Assert.That(msgs, Has.Count.EqualTo(3));
        Assert.That(msgs.Any(m => m.Role == LlmRole.Assistant), Is.False);
    }

    // ── Primitive Remains Independently Callable ───────────────────────

    [Test]
    public async Task SingleAttemptPrimitive_StillCallableDirectly()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsSuccess("{\"Amount\":7}");

        var attempt = sub.Execute();

        Assert.That(attempt.Outcome, Is.EqualTo(AttemptOutcome.Success));
        Assert.That(attempt.RawJson, Is.EqualTo("{\"Amount\":7}"));
    }

    // ── End-to-End: Nested Polymorphic Correction with Real Executor ─

    [Test]
    public async Task Envelope_MissingDiscriminator_CorrectedOnRetry_Generic()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate<PolymorphicEnvelope>(
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""{"Order":{"Amount":42}}""", 15, 25),
            MakeResponse("""{"Order":{"$type":"concrete","Amount":42}}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Order, Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value.Order.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].SourceResponse, Is.Not.Null);
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    [Test]
    public async Task Envelope_MissingDiscriminator_CorrectedOnRetry_RuntimeType()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutorDelegate(
            typeof(PolymorphicEnvelope),
            onCall: (n, _) => callCount = n,
            MakeResponse("""{"Order":{"Amount":42}}""", 15, 25),
            MakeResponse("""{"Order":{"$type":"concrete","Amount":42}}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var envelope = (PolymorphicEnvelope)result.Value!;
            Assert.That(envelope.Order, Is.InstanceOf<ConcreteOrder>());
            Assert.That(envelope.Order.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    [Test]
    public async Task ListOfPolymorphic_MissingDiscriminator_CorrectedOnRetry()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutorDelegate<List<PolymorphicTarget>>(
            onCall: (n, _) => callCount = n,
            MakeResponse("""[{"Amount":42}]""", 15, 25),
            MakeResponse("""[{"$type":"concrete","Amount":42}]""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(1));
            Assert.That(result.Value![0], Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value[0].Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    [Test]
    public async Task CollectionEnvelope_ValidFirstMissingSecond_CorrectedOnRetry()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutorDelegate<PolymorphicListEnvelope>(
            onCall: (n, _) => callCount = n,
            MakeResponse("""{"Orders":[{"$type":"concrete","Amount":10},{"Amount":20}]}""", 15, 25),
            MakeResponse("""{"Orders":[{"$type":"concrete","Amount":10},{"$type":"concrete","Amount":20}]}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Orders, Has.Count.EqualTo(2));
            Assert.That(result.Value.Orders[0], Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value.Orders[0].Amount, Is.EqualTo(10));
            Assert.That(result.Value.Orders[1], Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value.Orders[1].Amount, Is.EqualTo(20));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task Envelope_ZeroCorrections_ReturnsBindingFailure_ExactlyOneCall()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutorDelegate<PolymorphicEnvelope>(
            onCall: (n, _) => callCount = n,
            MakeResponse("""{"Order":{"Amount":42}}""", 10, 20));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 0 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task NegativeControl_UnsupportedAbstract_ConfigurationFailure_ExactlyOneCall()
    {
        var callCount = 0;

        var (execute, remaining) = CreateRealExecutorDelegate<MixedEnvelope>(
            onCall: (n, _) => callCount = n,
            MakeResponse("""{"Order":{"$type":"concrete","Amount":42},"Other":{"Value":"test"}}""", 10, 20),
            MakeResponse("""{"Order":{"$type":"concrete","Amount":1},"Other":{"Value":"x"}}"""));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 3 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
            Assert.That(remaining, Has.Count.EqualTo(1));
        });
    }

    // ── Defect 1: Selected Derived Type ───────────────────────────────

    [Test]
    public async Task SelectedDerived_UnsupportedAbstract_ConfigurationFailure_ExactlyOneCall()
    {
        var callCount = 0;

        var (execute, remaining) = CreateRealExecutorDelegate<SelectableWithUnsupported>(
            onCall: (n, _) => callCount = n,
            MakeResponse("""{"$type":"derived","Id":1,"Unsupported":{"Value":"test"}}""", 10, 20),
            MakeResponse("""{"$type":"derived","Id":1,"Unsupported":{"Value":"x"}}"""));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 3 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
            Assert.That(remaining, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task SelectedDerived_UnsupportedAbstract_ConfigurationFailure_ExactlyOneCall_RuntimeType()
    {
        var callCount = 0;

        var (execute, remaining) = CreateRealExecutorDelegate(
            typeof(SelectableWithUnsupported),
            onCall: (n, _) => callCount = n,
            MakeResponse("""{"$type":"derived","Id":1,"Unsupported":{"Value":"test"}}""", 10, 20),
            MakeResponse("""{"$type":"derived","Id":1,"Unsupported":{"Value":"x"}}"""));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 3 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
            Assert.That(remaining, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task SelectedDerived_NestedPolymorphicCorrected_Generic()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate<SelectableWithCorrectable>(
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""{"$type":"derived","Id":1,"Nested":{"Amount":42}}""", 15, 25),
            MakeResponse("""{"$type":"derived","Id":1,"Nested":{"$type":"concrete","Amount":42}}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var derived = (DerivedWithNestedPolymorphic)result.Value!;
            Assert.That(derived.Nested, Is.InstanceOf<ConcreteOrder>());
            Assert.That(derived.Nested.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    [Test]
    public async Task SelectedDerived_NestedPolymorphicCorrected_RuntimeType()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate(
            typeof(SelectableWithCorrectable),
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""{"$type":"derived","Id":1,"Nested":{"Amount":42}}""", 15, 25),
            MakeResponse("""{"$type":"derived","Id":1,"Nested":{"$type":"concrete","Amount":42}}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var derived = (DerivedWithNestedPolymorphic)result.Value!;
            Assert.That(derived.Nested, Is.InstanceOf<ConcreteOrder>());
            Assert.That(derived.Nested.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    // ── Self-registered concrete base ──────────────────────────────────

    [Test]
    public async Task SelfRegistered_UnsupportedAbstract_ConfigurationFailure_ExactlyOneCall()
    {
        var callCount = 0;

        var (execute, remaining) = CreateRealExecutorDelegate<SelfRegisteredWithAbstract>(
            onCall: (n, _) => callCount = n,
            MakeResponse("""{"$type":"self","Id":1,"Unsupported":{"Value":"test"}}""", 10, 20),
            MakeResponse("""{"$type":"self","Id":1,"Unsupported":{"Value":"x"}}"""));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 3 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
            Assert.That(remaining, Has.Count.EqualTo(1));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task SelfRegistered_UnsupportedAbstract_ConfigurationFailure_ExactlyOneCall_RuntimeType()
    {
        var callCount = 0;

        var (execute, remaining) = CreateRealExecutorDelegate(
            typeof(SelfRegisteredWithAbstract),
            onCall: (n, _) => callCount = n,
            MakeResponse("""{"$type":"self","Id":1,"Unsupported":{"Value":"test"}}""", 10, 20),
            MakeResponse("""{"$type":"self","Id":1,"Unsupported":{"Value":"x"}}"""));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 3 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
            Assert.That(remaining, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task SelfRegistered_NestedPolymorphicCorrected_Generic()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate<SelfRegisteredWithPolymorphic>(
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""{"$type":"self","Id":1,"Nested":{"Amount":42}}""", 15, 25),
            MakeResponse("""{"$type":"self","Id":1,"Nested":{"$type":"concrete","Amount":42}}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Id, Is.EqualTo(1));
            Assert.That(result.Value.Nested, Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value.Nested.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    [Test]
    public async Task SelfRegistered_NestedPolymorphicCorrected_RuntimeType()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate(
            typeof(SelfRegisteredWithPolymorphic),
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""{"$type":"self","Id":1,"Nested":{"Amount":42}}""", 15, 25),
            MakeResponse("""{"$type":"self","Id":1,"Nested":{"$type":"concrete","Amount":42}}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var value = (SelfRegisteredWithPolymorphic)result.Value!;
            Assert.That(value.Id, Is.EqualTo(1));
            Assert.That(value.Nested, Is.InstanceOf<ConcreteOrder>());
            Assert.That(value.Nested.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    // ── Defect 2: Repeated CLR Types ───────────────────────────────────

    [Test]
    public async Task ListOfEnvelopes_MissingSecondDiscriminator_CorrectedOnRetry()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate<List<PolymorphicEnvelope>>(
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""[{"Order":{"$type":"concrete","Amount":10}},{"Order":{"Amount":20}}]""", 15, 25),
            MakeResponse("""[{"Order":{"$type":"concrete","Amount":10}},{"Order":{"$type":"concrete","Amount":20}}]""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(2));
            Assert.That(result.Value![0].Order, Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value[0].Order.Amount, Is.EqualTo(10));
            Assert.That(result.Value[1].Order, Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value[1].Order.Amount, Is.EqualTo(20));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    [Test]
    public async Task ListOfEnvelopes_MissingSecondDiscriminator_CorrectedOnRetry_RuntimeType()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate(
            typeof(List<PolymorphicEnvelope>),
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""[{"Order":{"$type":"concrete","Amount":10}},{"Order":{"Amount":20}}]""", 15, 25),
            MakeResponse("""[{"Order":{"$type":"concrete","Amount":10}},{"Order":{"$type":"concrete","Amount":20}}]""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var list = (List<PolymorphicEnvelope>)result.Value!;
            Assert.That(list, Has.Count.EqualTo(2));
            Assert.That(list[0].Order, Is.InstanceOf<ConcreteOrder>());
            Assert.That(list[0].Order.Amount, Is.EqualTo(10));
            Assert.That(list[1].Order, Is.InstanceOf<ConcreteOrder>());
            Assert.That(list[1].Order.Amount, Is.EqualTo(20));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    [Test]
    public async Task RecursiveEnvelope_MissingDiscriminator_CorrectedOnRetry()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate<RecursiveEnvelope>(
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""{"Order":{"Amount":42},"Nested":null}""", 15, 25),
            MakeResponse("""{"Order":{"$type":"concrete","Amount":42},"Nested":null}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Order, Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value.Order.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    [Test]
    public async Task ListOfEnvelopes_ZeroBudget_ReturnsBindingFailure_ExactlyOneCall()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutorDelegate<List<PolymorphicEnvelope>>(
            onCall: (n, _) => callCount = n,
            MakeResponse("""[{"Order":{"$type":"concrete","Amount":10}},{"Order":{"Amount":20}}]""", 10, 20));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 0 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
        });
    }

    // ── Defect 3: Dictionary Values ────────────────────────────────────

    [Test]
    public async Task Dictionary_MissingDiscriminator_CorrectedOnRetry_Generic()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate<Dictionary<string, PolymorphicTarget>>(
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""{"key1":{"$type":"concrete","Amount":10},"key2":{"Amount":20}}""", 15, 25),
            MakeResponse("""{"key1":{"$type":"concrete","Amount":10},"key2":{"$type":"concrete","Amount":20}}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(2));
            Assert.That(result.Value!["key1"], Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value["key1"].Amount, Is.EqualTo(10));
            Assert.That(result.Value["key2"], Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value["key2"].Amount, Is.EqualTo(20));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    [Test]
    public async Task Dictionary_MissingDiscriminator_CorrectedOnRetry_RuntimeType()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate(
            typeof(Dictionary<string, PolymorphicTarget>),
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""{"key1":{"$type":"concrete","Amount":10},"key2":{"Amount":20}}""", 15, 25),
            MakeResponse("""{"key1":{"$type":"concrete","Amount":10},"key2":{"$type":"concrete","Amount":20}}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var dict = (Dictionary<string, PolymorphicTarget>)result.Value!;
            Assert.That(dict, Has.Count.EqualTo(2));
            Assert.That(dict["key1"], Is.InstanceOf<ConcreteOrder>());
            Assert.That(dict["key1"].Amount, Is.EqualTo(10));
            Assert.That(dict["key2"], Is.InstanceOf<ConcreteOrder>());
            Assert.That(dict["key2"].Amount, Is.EqualTo(20));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    // ── Defect 4: Property Name Matching ───────────────────────────────

    [Test]
    public async Task CaseInsensitive_MissingDiscriminator_CorrectedOnRetry()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate<PolymorphicEnvelope>(
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""{"order":{"Amount":42}}""", 15, 25),
            MakeResponse("""{"order":{"$type":"concrete","Amount":42}}""", 20, 30));

        var options = new StructuredOutputOptions
        {
            MaxCorrectionAttempts = 1,
            SerializerOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
        };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Order, Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value.Order.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    // ── Defect 5: Declared Collection Interfaces ───────────────────────

    [Test]
    public async Task IEnumerableRoot_MissingDiscriminator_CorrectedOnRetry_Generic()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate<IEnumerable<PolymorphicTarget>>(
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""[{"Amount":42}]""", 15, 25),
            MakeResponse("""[{"$type":"concrete","Amount":42}]""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var items = result.Value!.ToList();
            Assert.That(items, Has.Count.EqualTo(1));
            Assert.That(items[0], Is.InstanceOf<ConcreteOrder>());
            Assert.That(items[0].Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    [Test]
    public async Task IEnumerableRoot_MissingDiscriminator_CorrectedOnRetry_RuntimeType()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate(
            typeof(IEnumerable<PolymorphicTarget>),
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""[{"Amount":42}]""", 15, 25),
            MakeResponse("""[{"$type":"concrete","Amount":42}]""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var items = ((IEnumerable<PolymorphicTarget>)result.Value!).ToList();
            Assert.That(items, Has.Count.EqualTo(1));
            Assert.That(items[0], Is.InstanceOf<ConcreteOrder>());
            Assert.That(items[0].Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    [Test]
    public async Task EnumerableEnvelope_MissingDiscriminator_CorrectedOnRetry_Generic()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate<EnumerableEnvelope>(
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""{"Items":[{"Amount":42}]}""", 15, 25),
            MakeResponse("""{"Items":[{"$type":"concrete","Amount":42}]}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var items = result.Value!.Items.ToList();
            Assert.That(items, Has.Count.EqualTo(1));
            Assert.That(items[0], Is.InstanceOf<ConcreteOrder>());
            Assert.That(items[0].Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    [Test]
    public async Task EnumerableEnvelope_MissingDiscriminator_CorrectedOnRetry_RuntimeType()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedOriginal = null;

        var (execute, _) = CreateRealExecutorDelegate(
            typeof(EnumerableEnvelope),
            onCall: (n, req) =>
            {
                callCount = n;
                if (n == 1) capturedOriginal = req;
            },
            MakeResponse("""{"Items":[{"Amount":42}]}""", 15, 25),
            MakeResponse("""{"Items":[{"$type":"concrete","Amount":42}]}""", 20, 30));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var envelope = (EnumerableEnvelope)result.Value!;
            var items = envelope.Items.ToList();
            Assert.That(items, Has.Count.EqualTo(1));
            Assert.That(items[0], Is.InstanceOf<ConcreteOrder>());
            Assert.That(items[0].Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(capturedOriginal!.Messages, Is.SameAs(DefaultRequest.Messages));
    }

    // ── End-to-End Helpers ──────────────────────────────────────────────

    private static readonly EnforcementPlan RealExecutorPlan = new()
    {
        RequestedMode = SchemaEnforcement.Strict,
        EffectiveMode = SchemaEnforcement.Strict,
        ProviderEnforcesSchema = true,
        LibraryValidatesSchema = true,
        LibraryDeserializes = true,
        IsSupported = true
    };

    private static ChatCompletionResponse MakeResponse(
        string content, int promptTokens = 10, int completionTokens = 20)
    {
        return new ChatCompletionResponse(
            Content: content,
            Model: "test-model",
            PromptTokens: promptTokens,
            CompletionTokens: completionTokens,
            IsSuccess: true);
    }

    private static (
        Func<ChatCompletionRequest, StructuredOutputOptions, CancellationToken, Task<StructuredOutputResult<T>>> execute,
        Queue<ChatCompletionResponse> remaining)
        CreateRealExecutorDelegate<T>(
            Action<int, ChatCompletionRequest>? onCall,
            params ChatCompletionResponse[] responses)
    {
        var queue = new Queue<ChatCompletionResponse>(responses);
        var callCount = 0;

        var client = Substitute.For<IChatCompletionClient>();
        var jsonOutput = Substitute.For<IJsonOutputFeature>();
        client.Features.Get<IJsonOutputFeature>().Returns(jsonOutput);

        var schema = JsonNode.Parse("""{"type":"object"}""")!;
        var generator = Substitute.For<ISchemaGenerator>();
        generator.GenerateSchema(Arg.Any<Type>(), Arg.Any<JsonSerializerOptions?>())
            .Returns(schema);

        var adapter = Substitute.For<ISchemaAdapter>();
        adapter.Adapt(Arg.Any<JsonNode>(), Arg.Any<EnforcementPlan>())
            .Returns(new SchemaAdaptationResult { AdaptedSchema = schema });

        var planResolver = Substitute.For<IEnforcementPlanResolver>();
        planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(RealExecutorPlan);

        var validator = Substitute.For<IOutputValidator>();
        validator.Validate(Arg.Any<JsonElement>(), Arg.Any<JsonNode>())
            .Returns(Array.Empty<ValidationDiagnostic>());

        jsonOutput.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                callCount++;
                onCall?.Invoke(callCount, ci.Arg<ChatCompletionRequest>());
                return queue.Dequeue();
            });

        var executor = new StructuredOutputAttemptExecutor(
            client, generator, adapter, validator, planResolver);

        return ((req, opts, ct) => executor.ExecuteAsync<T>(req, opts, ct), queue);
    }

    private static (
        Func<ChatCompletionRequest, StructuredOutputOptions, CancellationToken, Task<StructuredOutputResult<object>>> execute,
        Queue<ChatCompletionResponse> remaining)
        CreateRealExecutorDelegate(
            Type targetType,
            Action<int, ChatCompletionRequest>? onCall,
            params ChatCompletionResponse[] responses)
    {
        var queue = new Queue<ChatCompletionResponse>(responses);
        var callCount = 0;

        var client = Substitute.For<IChatCompletionClient>();
        var jsonOutput = Substitute.For<IJsonOutputFeature>();
        client.Features.Get<IJsonOutputFeature>().Returns(jsonOutput);

        var schema = JsonNode.Parse("""{"type":"object"}""")!;
        var generator = Substitute.For<ISchemaGenerator>();
        generator.GenerateSchema(Arg.Any<Type>(), Arg.Any<JsonSerializerOptions?>())
            .Returns(schema);

        var adapter = Substitute.For<ISchemaAdapter>();
        adapter.Adapt(Arg.Any<JsonNode>(), Arg.Any<EnforcementPlan>())
            .Returns(new SchemaAdaptationResult { AdaptedSchema = schema });

        var planResolver = Substitute.For<IEnforcementPlanResolver>();
        planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(RealExecutorPlan);

        var validator = Substitute.For<IOutputValidator>();
        validator.Validate(Arg.Any<JsonElement>(), Arg.Any<JsonNode>())
            .Returns(Array.Empty<ValidationDiagnostic>());

        jsonOutput.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                callCount++;
                onCall?.Invoke(callCount, ci.Arg<ChatCompletionRequest>());
                return queue.Dequeue();
            });

        var executor = new StructuredOutputAttemptExecutor(
            client, generator, adapter, validator, planResolver);

        return ((req, opts, ct) => executor.ExecuteAsync(req, targetType, opts, ct), queue);
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
    [JsonDerivedType(typeof(ConcreteOrder), "concrete")]
    public abstract class PolymorphicTarget
    {
        public int Amount { get; set; }
    }

    public sealed class ConcreteOrder : PolymorphicTarget
    {
        public string? Detail { get; set; }
    }

    public abstract class AbstractTarget
    {
        public string? Value { get; set; }
    }

    public sealed class PolymorphicEnvelope
    {
        public PolymorphicTarget Order { get; set; } = default!;
    }

    public sealed class PolymorphicListEnvelope
    {
        public List<PolymorphicTarget> Orders { get; set; } = default!;
    }

    public sealed class MixedEnvelope
    {
        public PolymorphicTarget Order { get; set; } = default!;
        public AbstractTarget Other { get; set; } = default!;
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
    [JsonDerivedType(typeof(DerivedWithAbstractMember), "derived")]
    public abstract class SelectableWithUnsupported
    {
        public int Id { get; set; }
    }

    public sealed class DerivedWithAbstractMember : SelectableWithUnsupported
    {
        public AbstractTarget Unsupported { get; set; } = default!;
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
    [JsonDerivedType(typeof(DerivedWithNestedPolymorphic), "derived")]
    public abstract class SelectableWithCorrectable
    {
        public int Id { get; set; }
    }

    public sealed class DerivedWithNestedPolymorphic : SelectableWithCorrectable
    {
        public PolymorphicTarget Nested { get; set; } = default!;
    }

    public sealed class RecursiveEnvelope
    {
        public PolymorphicTarget Order { get; set; } = default!;
        public RecursiveEnvelope? Nested { get; set; }
    }

    public sealed class DictionaryEnvelope
    {
        public Dictionary<string, PolymorphicTarget> Items { get; set; } = default!;
    }

    public sealed class EnumerableEnvelope
    {
        public IEnumerable<PolymorphicTarget> Items { get; set; } = default!;
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
    [JsonDerivedType(typeof(SelfRegisteredWithAbstract), "self")]
    public class SelfRegisteredWithAbstract
    {
        public int Id { get; set; }
        public AbstractTarget Unsupported { get; set; } = default!;
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
    [JsonDerivedType(typeof(SelfRegisteredWithPolymorphic), "self")]
    public class SelfRegisteredWithPolymorphic
    {
        public int Id { get; set; }
        public PolymorphicTarget Nested { get; set; } = default!;
    }
}
