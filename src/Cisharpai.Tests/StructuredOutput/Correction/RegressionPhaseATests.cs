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

/// <summary>
/// Phase A regression tests for #152.
/// Exercises correction orchestrator + real attempt executor through both
/// generic and runtime Type binding with queued raw client responses.
/// Token sentinels: 10/20, 25/35, 5/7.
/// </summary>
[TestFixture]
public sealed class RegressionPhaseATests
{
    private static readonly ChatCompletionRequest DefaultRequest = new(
        Messages: new[]
        {
            new LlmMessage(LlmRole.System, "You are a helpful assistant."),
            new LlmMessage(LlmRole.User, "Extract the order.")
        });

    // JSON payloads per issue specification
    private const string A = """{"Amount":42,"Detail":"widget"}""";
    private const string B = """{"$type":"concrete","Amount":42,"Detail":"widget"}""";

    #region P1 — Abstract root

    [Test]
    public async Task P1_AbstractRoot_Generic_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<FixturePolymorphicTarget>(
            onCall: (n, _) => callCount = n,
            MakeResponse(A, 10, 20),
            MakeResponse(B, 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(result.Value!.Amount, Is.EqualTo(42));
            Assert.That(((FixtureConcreteOrder)result.Value).Detail, Is.EqualTo("widget"));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].SourceResponse, Is.Not.Null);
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    [Test]
    public async Task P1_AbstractRoot_RuntimeType_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor(
            typeof(FixturePolymorphicTarget),
            onCall: (n, _) => callCount = n,
            MakeResponse(A, 10, 20),
            MakeResponse(B, 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var value = (FixturePolymorphicTarget)result.Value!;
            Assert.That(value, Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(value.Amount, Is.EqualTo(42));
            Assert.That(((FixtureConcreteOrder)value).Detail, Is.EqualTo("widget"));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    #endregion

    #region P2 — Concrete envelope

    [Test]
    public async Task P2_ConcreteEnvelope_Generic_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<FixturePolymorphicEnvelope>(
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Order":{{{A}}}}""", 10, 20),
            MakeResponse($$$"""{"Order":{{{B}}}}""", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Order, Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(result.Value.Order.Amount, Is.EqualTo(42));
            Assert.That(((FixtureConcreteOrder)result.Value.Order).Detail, Is.EqualTo("widget"));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    [Test]
    public async Task P2_ConcreteEnvelope_RuntimeType_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor(
            typeof(FixturePolymorphicEnvelope),
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Order":{{{A}}}}""", 10, 20),
            MakeResponse($$$"""{"Order":{{{B}}}}""", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var envelope = (FixturePolymorphicEnvelope)result.Value!;
            Assert.That(envelope.Order, Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(envelope.Order.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    #endregion

    #region P3 — List of abstract items

    [Test]
    public async Task P3_ListOfAbstract_Generic_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<List<FixturePolymorphicTarget>>(
            onCall: (n, _) => callCount = n,
            MakeResponse($"[{A}]", 10, 20),
            MakeResponse($"[{B}]", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(1));
            Assert.That(result.Value![0], Is.InstanceOf<FixtureConcreteOrder>());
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
    public async Task P3_ListOfAbstract_RuntimeType_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor(
            typeof(List<FixturePolymorphicTarget>),
            onCall: (n, _) => callCount = n,
            MakeResponse($"[{A}]", 10, 20),
            MakeResponse($"[{B}]", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var list = (List<FixturePolymorphicTarget>)result.Value!;
            Assert.That(list, Has.Count.EqualTo(1));
            Assert.That(list[0], Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(list[0].Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    #endregion

    #region P4 — Nested list, second item fails

    [Test]
    public async Task P4_NestedList_SecondItemFails_Generic_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<FixturePolymorphicListEnvelope>(
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Orders":[{{{B}}},{{{A}}}]}""", 10, 20),
            MakeResponse($$$"""{"Orders":[{{{B}}},{{{B}}}]}""", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Orders, Has.Count.EqualTo(2));
            Assert.That(result.Value.Orders[0], Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(result.Value.Orders[0].Amount, Is.EqualTo(42));
            Assert.That(result.Value.Orders[1], Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(result.Value.Orders[1].Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    [Test]
    public async Task P4_NestedList_SecondItemFails_RuntimeType_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor(
            typeof(FixturePolymorphicListEnvelope),
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Orders":[{{{B}}},{{{A}}}]}""", 10, 20),
            MakeResponse($$$"""{"Orders":[{{{B}}},{{{B}}}]}""", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var envelope = (FixturePolymorphicListEnvelope)result.Value!;
            Assert.That(envelope.Orders, Has.Count.EqualTo(2));
            Assert.That(envelope.Orders[0], Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(envelope.Orders[1], Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    #endregion

    #region P5 — Wire name "purchase", discriminator "kind"

    private const string P5A = """{"Amount":42,"Detail":"widget"}""";
    private const string P5B = """{"kind":"concrete","Amount":42,"Detail":"widget"}""";

    [Test]
    public async Task P5_WireNameRemap_Generic_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<P5PurchaseEnvelope>(
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"purchase":{{{P5A}}}}""", 10, 20),
            MakeResponse($$$"""{"purchase":{{{P5B}}}}""", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Order, Is.InstanceOf<P5ConcreteOrder>());
            Assert.That(result.Value.Order.Amount, Is.EqualTo(42));
            Assert.That(((P5ConcreteOrder)result.Value.Order).Detail, Is.EqualTo("widget"));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    [Test]
    public async Task P5_WireNameRemap_RuntimeType_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor(
            typeof(P5PurchaseEnvelope),
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"purchase":{{{P5A}}}}""", 10, 20),
            MakeResponse($$$"""{"purchase":{{{P5B}}}}""", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var envelope = (P5PurchaseEnvelope)result.Value!;
            Assert.That(envelope.Order, Is.InstanceOf<P5ConcreteOrder>());
            Assert.That(envelope.Order.Amount, Is.EqualTo(42));
            Assert.That(((P5ConcreteOrder)envelope.Order).Detail, Is.EqualTo("widget"));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    #endregion

    #region P6 — Recursive envelope with optional Child

    [Test]
    public async Task P6_RecursiveChild_Generic_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<FixtureRecursiveChildEnvelope>(
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Child":{"Order":{{{A}}}}}""", 10, 20),
            MakeResponse($$$"""{"Child":{"Order":{{{B}}}}}""", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Order, Is.Null);
            Assert.That(result.Value.Child, Is.Not.Null);
            Assert.That(result.Value.Child!.Order, Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(result.Value.Child.Order!.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    [Test]
    public async Task P6_RecursiveChild_RuntimeType_BindingFailureCorrected()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor(
            typeof(FixtureRecursiveChildEnvelope),
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Child":{"Order":{{{A}}}}}""", 10, 20),
            MakeResponse($$$"""{"Child":{"Order":{{{B}}}}}""", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var envelope = (FixtureRecursiveChildEnvelope)result.Value!;
            Assert.That(envelope.Order, Is.Null);
            Assert.That(envelope.Child, Is.Not.Null);
            Assert.That(envelope.Child!.Order, Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task P6_AbsentChild_NullDoesNotTriggerRecursion()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<FixtureRecursiveChildEnvelope>(
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Order":{{{B}}},"Child":null}""", 10, 20));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Order, Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(result.Value.Child, Is.Null);
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
        });
    }

    #endregion

    #region P7 — Valid nested value on first call

    [Test]
    public async Task P7_ValidOnFirstCall_Generic_SingleCall()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<FixturePolymorphicEnvelope>(
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Order":{{{B}}}}""", 10, 20));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Order, Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(result.Value.Order.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(1));
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task P7_ValidOnFirstCall_RuntimeType_SingleCall()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor(
            typeof(FixturePolymorphicEnvelope),
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Order":{{{B}}}}""", 10, 20));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var envelope = (FixturePolymorphicEnvelope)result.Value!;
            Assert.That(envelope.Order, Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
        });
    }

    #endregion

    #region P8 — AbstractTarget without polymorphic metadata

    [Test]
    public async Task P8_UnsupportedAbstract_Generic_ConfigurationFailure()
    {
        var callCount = 0;

        var (execute, remaining) = CreateRealExecutor<FixtureAbstractTarget>(
            onCall: (n, _) => callCount = n,
            MakeResponse("""{}""", 10, 20),
            MakeResponse("""{}"""));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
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
    public async Task P8_UnsupportedAbstract_RuntimeType_ConfigurationFailure()
    {
        var callCount = 0;

        var (execute, remaining) = CreateRealExecutor(
            typeof(FixtureAbstractTarget),
            onCall: (n, _) => callCount = n,
            MakeResponse("""{}""", 10, 20),
            MakeResponse("""{}"""));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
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

    #endregion

    #region P9 — Mixed envelope: valid polymorphic + unsupported abstract

    [Test]
    public async Task P9_MixedEnvelope_Generic_ConfigurationFailure()
    {
        var callCount = 0;

        var (execute, remaining) = CreateRealExecutor<FixtureMixedEnvelope>(
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Order":{{{B}}},"Other":{}}""", 10, 20),
            MakeResponse($$$"""{"Order":{{{B}}},"Other":{}}"""));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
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
    public async Task P9_MixedEnvelope_RuntimeType_ConfigurationFailure()
    {
        var callCount = 0;

        var (execute, remaining) = CreateRealExecutor(
            typeof(FixtureMixedEnvelope),
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Order":{{{B}}},"Other":{}}""", 10, 20),
            MakeResponse($$$"""{"Order":{{{B}}},"Other":{}}"""));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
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

    #endregion

    // ══════════════════════════════════════════════════════════════════
    //  B-series: Budget, flow and edge-case scenarios
    // ══════════════════════════════════════════════════════════════════

    private sealed record TestOrder(int Amount);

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

    #region B1 — Default budget and explicit zero, missing discriminator

    [Test]
    public async Task B1_DefaultBudget_MissingDiscriminator_BindingFailure_OneCall()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<FixturePolymorphicEnvelope>(
            onCall: (n, _) => callCount = n,
            MakeResponse($$$"""{"Order":{{{A}}}}""", 10, 20));

        var options = new StructuredOutputOptions();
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
    public async Task B1_ExplicitZero_MissingDiscriminator_BindingFailure_OneCall_NoFeedback()
    {
        var callCount = 0;
        ChatCompletionRequest? capturedRequest = null;

        var (execute, _) = CreateRealExecutor<FixturePolymorphicEnvelope>(
            onCall: (n, req) =>
            {
                callCount = n;
                capturedRequest = req;
            },
            MakeResponse($$$"""{"Order":{{{A}}}}""", 10, 20));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 0 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
            Assert.That(capturedRequest!.Messages, Is.SameAs(DefaultRequest.Messages),
                "No feedback appended on zero-budget path");
        });
    }

    #endregion

    #region B2 — Budget 2, three invalid responses

    [Test]
    public async Task B2_Budget2_ThreeInvalid_ExhaustsWithSentinelTokens()
    {
        var callCount = 0;

        var validatorCallIndex = 0;
        var validator = Substitute.For<IOutputValidator>();
        validator.Validate(Arg.Any<JsonElement>(), Arg.Any<JsonNode>())
            .Returns(_ =>
            {
                validatorCallIndex++;
                return validatorCallIndex switch
                {
                    1 => new[] { new ValidationDiagnostic("/Amount", "expected integer, got string") },
                    2 => new[] { new ValidationDiagnostic("/Detail", "null not allowed") },
                    3 => new[] { new ValidationDiagnostic("/Amount", "expected integer, got boolean") },
                    _ => Array.Empty<ValidationDiagnostic>()
                };
            });

        var (execute, remaining) = CreateRealExecutor<TestOrder>(
            onCall: (n, _) => callCount = n,
            validator,
            MakeResponse("""{"Amount":"not_a_number"}""", 10, 20),
            MakeResponse("""{"Detail":null}""", 25, 35),
            MakeResponse("""{"Amount":true}""", 5, 7),
            MakeResponse("""{"Amount":42}""", 1, 1));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(callCount, Is.EqualTo(3), "Exactly three client calls");
            Assert.That(result.Attempts, Has.Count.EqualTo(3));

            // Ordered outcomes — all SchemaMismatch via real executor classification
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));
            Assert.That(result.Attempts[2].Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));

            // Ordered raw JSON
            Assert.That(result.Attempts[0].RawJson, Is.EqualTo("""{"Amount":"not_a_number"}"""));
            Assert.That(result.Attempts[1].RawJson, Is.EqualTo("""{"Detail":null}"""));
            Assert.That(result.Attempts[2].RawJson, Is.EqualTo("""{"Amount":true}"""));

            // Source responses preserved per attempt
            Assert.That(result.Attempts[0].SourceResponse, Is.Not.Null);
            Assert.That(result.Attempts[0].SourceResponse!.Content,
                Is.EqualTo("""{"Amount":"not_a_number"}"""));
            Assert.That(result.Attempts[1].SourceResponse, Is.Not.Null);
            Assert.That(result.Attempts[1].SourceResponse!.Content,
                Is.EqualTo("""{"Detail":null}"""));
            Assert.That(result.Attempts[2].SourceResponse, Is.Not.Null);
            Assert.That(result.Attempts[2].SourceResponse!.Content,
                Is.EqualTo("""{"Amount":true}"""));

            // Diagnostic path and keyword per attempt — from validator
            Assert.That(result.Attempts[0].Diagnostics[0].InstancePath, Is.EqualTo("/Amount"));
            Assert.That(result.Attempts[0].Diagnostics[0].Message, Does.Contain("string"));
            Assert.That(result.Attempts[1].Diagnostics[0].InstancePath, Is.EqualTo("/Detail"));
            Assert.That(result.Attempts[1].Diagnostics[0].Message, Does.Contain("null"));
            Assert.That(result.Attempts[2].Diagnostics[0].InstancePath, Is.EqualTo("/Amount"));
            Assert.That(result.Attempts[2].Diagnostics[0].Message, Does.Contain("boolean"));

            // Token sentinels per attempt
            Assert.That(result.Attempts[0].PromptTokens, Is.EqualTo(10));
            Assert.That(result.Attempts[0].CompletionTokens, Is.EqualTo(20));
            Assert.That(result.Attempts[1].PromptTokens, Is.EqualTo(25));
            Assert.That(result.Attempts[1].CompletionTokens, Is.EqualTo(35));
            Assert.That(result.Attempts[2].PromptTokens, Is.EqualTo(5));
            Assert.That(result.Attempts[2].CompletionTokens, Is.EqualTo(7));

            // Final diagnostics from last attempt
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Diagnostics[0].InstancePath, Is.EqualTo("/Amount"));
            Assert.That(result.Diagnostics[0].Message, Does.Contain("boolean"));

            // Totals 40/62
            Assert.That(result.PromptTokens, Is.EqualTo(40));
            Assert.That(result.CompletionTokens, Is.EqualTo(62));

            // Fourth sentinel unused
            Assert.That(remaining, Has.Count.EqualTo(1), "Fourth sentinel response unused");
        });
    }

    #endregion

    #region B3 — Budget 2, two invalid then valid

    [Test]
    public async Task B3_Budget2_TwoInvalidThenValid_SuccessOnThirdCall()
    {
        var callCount = 0;

        var validatorCallIndex = 0;
        var validator = Substitute.For<IOutputValidator>();
        validator.Validate(Arg.Any<JsonElement>(), Arg.Any<JsonNode>())
            .Returns(_ =>
            {
                validatorCallIndex++;
                return validatorCallIndex switch
                {
                    1 => new[] { new ValidationDiagnostic("/Amount", "wrong type") },
                    2 => new[] { new ValidationDiagnostic("/Amount", "null not allowed") },
                    _ => Array.Empty<ValidationDiagnostic>()
                };
            });

        var (execute, remaining) = CreateRealExecutor<TestOrder>(
            onCall: (n, _) => callCount = n,
            validator,
            MakeResponse("""{"Amount":"x"}""", 10, 20),
            MakeResponse("""{"Amount":"y"}""", 25, 35),
            MakeResponse("""{"Amount":42}""", 5, 7));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(3));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));
            Assert.That(result.Attempts[2].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(3));
            Assert.That(result.PromptTokens, Is.EqualTo(40));
            Assert.That(result.CompletionTokens, Is.EqualTo(62));
            Assert.That(remaining, Has.Count.EqualTo(0), "No fourth call");
        });
    }

    #endregion

    #region B4 — Negative budget

    [Test]
    public void B4_NegativeBudget_ThrowsBeforeDispatch()
    {
        var sub = new SingleAttemptSubstitute()
            .ReturnsSuccess("""{"Amount":1}""");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = -1 };

        Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
                DefaultRequest, options, WrapSubstitute<TestOrder>(sub)));

        Assert.That(sub.Remaining, Is.EqualTo(1), "Zero calls made");
    }

    #endregion

    #region B5 — Budget int.MaxValue, first response valid

    [Test]
    public async Task B5_MaxValueBudget_FirstValid_ExactlyOneCall_NoOverflow()
    {
        var callCount = 0;
        var sub = new SingleAttemptSubstitute()
            .ReturnsSuccess("""{"Amount":99}""", promptTokens: 10, completionTokens: 20);

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = int.MaxValue };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, _) => callCount = n));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Amount, Is.EqualTo(99));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    #endregion

    #region B6 — Cancellation

    [Test]
    public void B6_CancellationBeforeEntry_ZeroCalls()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var sub = new SingleAttemptSubstitute()
            .ReturnsSuccess("""{"Amount":1}""");

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
                DefaultRequest, options, WrapSubstitute<TestOrder>(sub), cts.Token));

        Assert.That(sub.Remaining, Is.EqualTo(1), "Exactly 0 calls");
    }

    [Test]
    public void B6_CancellationBetweenAttempts_ExactlyOneCall()
    {
        using var cts = new CancellationTokenSource();

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.SchemaMismatch, rawJson: """{}""",
                promptTokens: 10, completionTokens: 20)
            .ReturnsSuccess("""{"Amount":42}""");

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
            await CorrectionOrchestrator.ExecuteAsync(
                DefaultRequest, options, executor, cts.Token));

        Assert.That(callCount, Is.EqualTo(1), "Exactly 1 call before cancellation");
    }

    #endregion

    #region B7 — Unsupported plan, zero calls

    [Test]
    public async Task B7_UnsupportedPlan_ZeroCalls_EmptyAttempts_DiagnosticsPreserved()
    {
        var client = Substitute.For<IChatCompletionClient>();
        var jsonOutput = Substitute.For<IJsonOutputFeature>();
        client.Features.Get<IJsonOutputFeature>().Returns(jsonOutput);

        var schema = JsonNode.Parse("""{"type":"object"}""")!;
        var generator = Substitute.For<ISchemaGenerator>();
        generator.GenerateSchema(Arg.Any<Type>(), Arg.Any<JsonSerializerOptions?>())
            .Returns(schema);

        var adaptationIssue = new ValidationDiagnostic(
            "/properties/Amount/type",
            "oneOf with discriminator unsupported in strict mode",
            SchemaPath: "#/properties/Amount/type",
            Keyword: "oneOf");

        var adapter = Substitute.For<ISchemaAdapter>();
        adapter.Adapt(Arg.Any<JsonNode>(), Arg.Any<EnforcementPlan>())
            .Returns(new SchemaAdaptationResult
            {
                AdaptedSchema = schema,
                Issues = [adaptationIssue]
            });

        var unsupportedPlan = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Strict,
            EffectiveMode = SchemaEnforcement.Strict,
            IsSupported = false,
            RejectionReason = "Unsupported schema keyword: oneOf"
        };

        var planResolver = Substitute.For<IEnforcementPlanResolver>();
        planResolver.Resolve(
                Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>(),
                Arg.Any<string?>())
            .Returns(unsupportedPlan);

        var validator = Substitute.For<IOutputValidator>();

        var executor = new StructuredOutputAttemptExecutor(
            client, generator, adapter, validator, planResolver);

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            (req, opts, ct) => executor.ExecuteAsync<TestOrder>(req, opts, ct));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ProviderFailure));
            Assert.That(result.Attempts, Is.Empty);

            Assert.That(result.Diagnostics, Has.Count.EqualTo(2));

            Assert.That(result.Diagnostics[0].InstancePath, Is.EqualTo("/properties/Amount/type"));
            Assert.That(result.Diagnostics[0].Message,
                Is.EqualTo("oneOf with discriminator unsupported in strict mode"));
            Assert.That(result.Diagnostics[0].SchemaPath, Is.EqualTo("#/properties/Amount/type"));
            Assert.That(result.Diagnostics[0].Keyword, Is.EqualTo("oneOf"));

            Assert.That(result.Diagnostics[1].InstancePath, Is.EqualTo("$"));
            Assert.That(result.Diagnostics[1].Message, Does.Contain("oneOf"));

            Assert.That(result.ErrorMessage, Does.Contain("oneOf"));
        });

        await jsonOutput.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region B8 — Provider error, refusal, truncated response

    [Test]
    public async Task B8_ProviderError_ProviderFailure_OneCall()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<TestOrder>(
            onCall: (n, _) => callCount = n,
            new ChatCompletionResponse(
                Content: string.Empty,
                Model: "test-model",
                PromptTokens: 10,
                CompletionTokens: 20,
                IsSuccess: false,
                ErrorMessage: "Service unavailable"));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ProviderFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task B8_Refusal_OneCall()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<TestOrder>(
            onCall: (n, _) => callCount = n,
            new ChatCompletionResponse(
                Content: string.Empty,
                Model: "test-model",
                PromptTokens: 10,
                CompletionTokens: 5,
                Refusal: "I cannot generate this content."));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Refusal));
            Assert.That(result.Refusal, Is.EqualTo("I cannot generate this content."));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task B8_IncompleteResponse_IsSuccessFalse_WithIncompleteReason_OneCall()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<TestOrder>(
            onCall: (n, _) => callCount = n,
            new ChatCompletionResponse(
                Content: """{"Amount":4""",
                Model: "test-model",
                PromptTokens: 10,
                CompletionTokens: 20,
                IsSuccess: false,
                IncompleteReason: "length"));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.IncompleteResponse));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(callCount, Is.EqualTo(1));
        });
    }

    #endregion

    #region B9 — Empty string, whitespace, malformed JSON, then valid

    [Test]
    public async Task B9_EmptyString_ThenValid_JsonSyntaxErrorCorrected()
    {
        ChatCompletionRequest? correctionRequest = null;

        var (execute, _) = CreateRealExecutor<TestOrder>(
            onCall: (n, req) =>
            {
                if (n == 2) correctionRequest = req;
            },
            MakeResponse("", 10, 20),
            MakeResponse("""{"Amount":42}""", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.JsonSyntaxError));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(correctionRequest, Is.Not.Null);
        Assert.That(correctionRequest!.Messages.Any(m => m.Role == LlmRole.Assistant), Is.False,
            "No blank assistant message");
    }

    [Test]
    public async Task B9_Whitespace_ThenValid_JsonSyntaxErrorCorrected()
    {
        ChatCompletionRequest? correctionRequest = null;

        var (execute, _) = CreateRealExecutor<TestOrder>(
            onCall: (n, req) =>
            {
                if (n == 2) correctionRequest = req;
            },
            MakeResponse("   ", 10, 20),
            MakeResponse("""{"Amount":42}""", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.JsonSyntaxError));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(correctionRequest, Is.Not.Null);
        Assert.That(correctionRequest!.Messages.Any(m => m.Role == LlmRole.Assistant), Is.False,
            "No blank assistant message for whitespace");
    }

    [Test]
    public async Task B9_MalformedJson_ThenValid_JsonSyntaxErrorCorrected()
    {
        ChatCompletionRequest? correctionRequest = null;

        var (execute, _) = CreateRealExecutor<TestOrder>(
            onCall: (n, req) =>
            {
                if (n == 2) correctionRequest = req;
            },
            MakeResponse("""{"broken""", 10, 20),
            MakeResponse("""{"Amount":42}""", 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.JsonSyntaxError));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(correctionRequest, Is.Not.Null);
        var feedbackMsg = correctionRequest!.Messages[^1];
        Assert.That(feedbackMsg.Role, Is.EqualTo(LlmRole.User));
        Assert.That(feedbackMsg.Content, Does.Contain("valid JSON"));
    }

    #endregion

    #region B10 — Validator rejects first quantity, accepts second

    [Test]
    public async Task B10_ValidatorRejectsQuantity_ThenAccepts_FeedbackIncludesPath()
    {
        var quantityDiagnostic = new ValidationDiagnostic(
            "/Lines/0/Quantity", "Quantity must be a positive integer");

        var sub = new SingleAttemptSubstitute()
            .ReturnsFailure(AttemptOutcome.SchemaMismatch,
                rawJson: """{"Amount":42}""",
                diagnostics: [quantityDiagnostic],
                promptTokens: 10, completionTokens: 20)
            .ReturnsSuccess("""{"Amount":42}""",
                promptTokens: 25, completionTokens: 35);

        ChatCompletionRequest? correctionRequest = null;
        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };

        var result = await CorrectionOrchestrator.ExecuteAsync<TestOrder>(
            DefaultRequest, options,
            WrapSubstitute<TestOrder>(sub, onCall: (n, req) =>
            {
                if (n == 2) correctionRequest = req;
            }));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });

        Assert.That(correctionRequest, Is.Not.Null);
        var feedbackMsg = correctionRequest!.Messages[^1];
        Assert.That(feedbackMsg.Content, Does.Contain("/Lines/0/Quantity"));
        Assert.That(feedbackMsg.Content, Does.Contain("Quantity"));
    }

    #endregion

    #region B11 — String instead of int Amount, permissive validation

    [Test]
    public async Task B11_StringForInt_PermissiveValidation_BindingFailureThenSuccess()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor<FixturePolymorphicTarget>(
            onCall: (n, _) => callCount = n,
            MakeResponse("""{"$type":"concrete","Amount":"forty-two","Detail":"widget"}""", 10, 20),
            MakeResponse(B, 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(result.Value!.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure),
                "String-to-int is a binding failure, not configuration failure");
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
            Assert.That(result.PromptTokens, Is.EqualTo(35));
            Assert.That(result.CompletionTokens, Is.EqualTo(55));
        });
    }

    [Test]
    public async Task B11_StringForInt_RuntimeType_BindingFailureThenSuccess()
    {
        var callCount = 0;

        var (execute, _) = CreateRealExecutor(
            typeof(FixturePolymorphicTarget),
            onCall: (n, _) => callCount = n,
            MakeResponse("""{"$type":"concrete","Amount":"forty-two","Detail":"widget"}""", 10, 20),
            MakeResponse(B, 25, 35));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 1 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var value = (FixturePolymorphicTarget)result.Value!;
            Assert.That(value, Is.InstanceOf<FixtureConcreteOrder>());
            Assert.That(value.Amount, Is.EqualTo(42));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(callCount, Is.EqualTo(2));
        });
    }

    #endregion

    #region B12 — Correctable failure then refusal, budget 2

    [Test]
    public async Task B12_CorrectableThenRefusal_Budget2_StopsAfterCall2_BothAttemptsRetained()
    {
        var callCount = 0;

        var (execute, remaining) = CreateRealExecutor<TestOrder>(
            onCall: (n, _) => callCount = n,
            MakeResponse("""{"Amount":"not_a_number"}""", 10, 20),
            new ChatCompletionResponse(
                Content: string.Empty,
                Model: "test-model",
                PromptTokens: 10,
                CompletionTokens: 5,
                Refusal: "I cannot generate this content."),
            MakeResponse("""{"Amount":99}""", 5, 7));

        var options = new StructuredOutputOptions { MaxCorrectionAttempts = 2 };
        var result = await CorrectionOrchestrator.ExecuteAsync(DefaultRequest, options, execute);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Refusal));
            Assert.That(result.Refusal, Is.EqualTo("I cannot generate this content."));
            Assert.That(result.Attempts, Has.Count.EqualTo(2));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[1].Outcome, Is.EqualTo(AttemptOutcome.Refusal));
            Assert.That(callCount, Is.EqualTo(2), "Stopped after call 2");
            Assert.That(remaining, Has.Count.EqualTo(1), "Third response unused");
        });
    }

    #endregion

    // ══════════════════════════════════════════════════════════════════
    //  Helpers — real executor wiring with queued client responses
    // ══════════════════════════════════════════════════════════════════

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
        CreateRealExecutor<T>(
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
        Func<ChatCompletionRequest, StructuredOutputOptions, CancellationToken, Task<StructuredOutputResult<T>>> execute,
        Queue<ChatCompletionResponse> remaining)
        CreateRealExecutor<T>(
            Action<int, ChatCompletionRequest>? onCall,
            IOutputValidator customValidator,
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
            client, generator, adapter, customValidator, planResolver);

        return ((req, opts, ct) => executor.ExecuteAsync<T>(req, opts, ct), queue);
    }

    private static (
        Func<ChatCompletionRequest, StructuredOutputOptions, CancellationToken, Task<StructuredOutputResult<object>>> execute,
        Queue<ChatCompletionResponse> remaining)
        CreateRealExecutor(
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
}
