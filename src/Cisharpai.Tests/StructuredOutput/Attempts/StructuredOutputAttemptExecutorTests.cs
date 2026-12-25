using System.Text.Json;
using System.Text.Json.Nodes;
using Cisharpai.Models;
using Cisharpai.StructuredOutput.Attempts;
using Cisharpai.StructuredOutput.Contracts;
using NSubstitute;

namespace Cisharpai.Tests.StructuredOutput.Attempts;

[TestFixture]
public class StructuredOutputAttemptExecutorTests
{
    private IChatCompletionClient _client = null!;
    private ISchemaGenerator _generator = null!;
    private ISchemaAdapter _adapter = null!;
    private IOutputValidator _validator = null!;
    private IEnforcementPlanResolver _planResolver = null!;
    private StructuredOutputAttemptExecutor _executor = null!;

    private static readonly JsonNode TestSchema =
        JsonNode.Parse("""{"type":"object","properties":{"Name":{"type":"string"}}}""")!;

    private static readonly EnforcementPlan SupportedPlan = new()
    {
        RequestedMode = SchemaEnforcement.Strict,
        EffectiveMode = SchemaEnforcement.Strict,
        ProviderEnforcesSchema = true,
        LibraryValidatesSchema = true,
        LibraryDeserializes = true,
        IsSupported = true
    };

    private static readonly EnforcementPlan UnsupportedPlan = new()
    {
        RequestedMode = SchemaEnforcement.Strict,
        EffectiveMode = SchemaEnforcement.Strict,
        IsSupported = false,
        RejectionReason = "Unsupported schema keyword: $ref"
    };

    [SetUp]
    public void SetUp()
    {
        _client = Substitute.For<IChatCompletionClient>();
        _generator = Substitute.For<ISchemaGenerator>();
        _adapter = Substitute.For<ISchemaAdapter>();
        _validator = Substitute.For<IOutputValidator>();
        _planResolver = Substitute.For<IEnforcementPlanResolver>();
        _executor = new StructuredOutputAttemptExecutor(
            _client, _generator, _adapter, _validator, _planResolver);

        _generator.GenerateSchema(Arg.Any<Type>(), Arg.Any<JsonSerializerOptions?>())
            .Returns(TestSchema);
        _adapter.Adapt(Arg.Any<JsonNode>(), Arg.Any<EnforcementPlan>())
            .Returns(new SchemaAdaptationResult { AdaptedSchema = TestSchema });
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(SupportedPlan);
        _validator.Validate(Arg.Any<JsonElement>(), Arg.Any<JsonNode>())
            .Returns([]);
    }

    #region Generic path — success

    [Test]
    public async Task Generic_ValidJson_PassesValidation_Deserializes_ReturnsSuccess()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(result.Value, Is.Not.Null);
            Assert.That(result.Value!.Name, Is.EqualTo("Alice"));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
        });
        await _client.Received(1).GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Preflight rejection

    [Test]
    public async Task Generic_UnsupportedPreflight_ReturnsFailure_ZeroAttempts_ZeroCalls()
    {
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(UnsupportedPlan);

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ProviderFailure));
            Assert.That(result.Attempts, Is.Empty);
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.ErrorMessage, Is.EqualTo("Unsupported schema keyword: $ref"));
        });
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Provider failure

    [Test]
    public async Task Generic_ProviderReturnsError_ReturnsProviderFailure()
    {
        _client.GetChatCompletionAsync(Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .Returns(ChatCompletionResponse.Error("Rate limit exceeded"));

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ProviderFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.ErrorMessage, Is.EqualTo("Rate limit exceeded"));
        });
        await _client.Received(1).GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Refusal

    [Test]
    public async Task Generic_ProviderReturnsRefusal_ReturnsRefusal()
    {
        ConfigureClientResponse("", refusal: "I cannot generate harmful content.");

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Refusal));
            Assert.That(result.Refusal, Is.EqualTo("I cannot generate harmful content."));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
        });
    }

    #endregion

    #region Incomplete response

    [Test]
    public async Task Generic_IncompleteResponse_ReturnsIncompleteResponse()
    {
        ConfigureClientResponse("""{"Name":"Al""", incompleteReason: "length");

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.IncompleteResponse));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
        });
    }

    #endregion

    #region JSON syntax error

    [Test]
    public async Task Generic_InvalidJson_ReturnsJsonSyntaxError()
    {
        ConfigureClientResponse("not valid json at all {{{");

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.JsonSyntaxError));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.RawResponseJson, Is.EqualTo("not valid json at all {{{"));
        });
    }

    #endregion

    #region Schema mismatch

    [Test]
    public async Task Generic_ValidJson_FailsSchemaValidation_ReturnsSchemaMismatch()
    {
        const string json = """{"Name":42}""";
        ConfigureClientResponse(json);
        _validator.Validate(Arg.Any<JsonElement>(), Arg.Any<JsonNode>())
            .Returns([new ValidationDiagnostic("$.Name", "Expected string, got number")]);

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.SchemaMismatch));
            Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
            Assert.That(result.Diagnostics[0].InstancePath, Is.EqualTo("$.Name"));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
        });
    }

    #endregion

    #region Binding failure

    [Test]
    public async Task Generic_ValidJson_PassesSchema_FailsDeserialize_ReturnsBindingFailure()
    {
        const string json = """{"Name":42}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<StrictDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
        });
    }

    #endregion

    #region Cancellation

    [Test]
    public void Generic_CancellationBeforeDispatch_ThrowsAndZeroCalls()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await _executor.ExecuteAsync<TestDto>(
                CreateRequest(), new StructuredOutputOptions(), cts.Token));

        _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Generic_CancellationAfterReturn_ThrowsWithOneCall()
    {
        using var cts = new CancellationTokenSource();

        _client.GetChatCompletionAsync(Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                cts.Cancel();
                return new ChatCompletionResponse(
                    Content: """{"Name":"Alice"}""",
                    Model: "test-model",
                    PromptTokens: 10,
                    CompletionTokens: 20,
                    IsSuccess: true);
            });

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await _executor.ExecuteAsync<TestDto>(
                CreateRequest(), new StructuredOutputOptions(), cts.Token));

        _client.Received(1).GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Explicit schema path

    [Test]
    public async Task ExplicitSchema_ValidJson_ReturnsJsonElement()
    {
        const string json = """{"Name":"Bob"}""";
        ConfigureClientResponse(json);

        var explicitSchema = JsonNode.Parse(
            """{"type":"object","properties":{"Name":{"type":"string"}}}""")!;

        var result = await _executor.ExecuteAsync(
            CreateRequest(), explicitSchema, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(result.Value.GetProperty("Name").GetString(), Is.EqualTo("Bob"));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task ExplicitSchema_UnsupportedPreflight_ReturnsFailure_ZeroCalls()
    {
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(UnsupportedPlan);

        var explicitSchema = JsonNode.Parse("""{"type":"object"}""")!;

        var result = await _executor.ExecuteAsync(
            CreateRequest(), explicitSchema, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ProviderFailure));
            Assert.That(result.Attempts, Is.Empty);
        });
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Runtime Type path

    [Test]
    public async Task RuntimeType_ValidJson_ReturnsBoxedResult()
    {
        const string json = """{"Name":"Charlie"}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(TestDto), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(result.Value, Is.InstanceOf<TestDto>());
            Assert.That(((TestDto)result.Value!).Name, Is.EqualTo("Charlie"));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task RuntimeType_UnsupportedPreflight_ReturnsFailure_ZeroCalls()
    {
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(UnsupportedPlan);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(TestDto), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Attempts, Is.Empty);
        });
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region SourceResponse and diagnostics preserved

    [Test]
    public async Task SourceResponse_IsPreservedOnSuccessAttempt()
    {
        const string json = """{"Name":"Diana"}""";
        ConfigureClientResponse(json, promptTokens: 50, completionTokens: 100);

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.Attempts[0].SourceResponse, Is.Not.Null);
            Assert.That(result.Attempts[0].SourceResponse!.Content, Is.EqualTo(json));
            Assert.That(result.Attempts[0].SourceResponse!.IsSuccess, Is.True);
            Assert.That(result.PromptTokens, Is.EqualTo(50));
            Assert.That(result.CompletionTokens, Is.EqualTo(100));
        });
    }

    [Test]
    public async Task SourceResponse_IsPreservedOnFailureAttempt()
    {
        _client.GetChatCompletionAsync(Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .Returns(ChatCompletionResponse.Error("Server error", """{"error":"internal"}"""));

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.Attempts[0].SourceResponse, Is.Not.Null);
            Assert.That(result.Attempts[0].SourceResponse!.IsSuccess, Is.False);
            Assert.That(result.Attempts[0].SourceResponse!.RawResponseJson,
                Is.EqualTo("""{"error":"internal"}"""));
        });
    }

    [Test]
    public async Task Diagnostics_ArePreservedOnSchemaMismatch()
    {
        const string json = """{"Name":42}""";
        ConfigureClientResponse(json);
        var expectedDiagnostics = new List<ValidationDiagnostic>
        {
            new("$.Name", "Expected string, got number", "$.properties.Name.type", "type")
        };
        _validator.Validate(Arg.Any<JsonElement>(), Arg.Any<JsonNode>())
            .Returns(expectedDiagnostics);

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.Diagnostics, Has.Count.EqualTo(1));
            Assert.That(result.Diagnostics[0].InstancePath, Is.EqualTo("$.Name"));
            Assert.That(result.Diagnostics[0].Keyword, Is.EqualTo("type"));
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.EqualTo(1));
        });
    }

    #endregion

    #region Original request unchanged

    [Test]
    public async Task OriginalRequest_RemainsUnchangedAfterCall()
    {
        const string json = """{"Name":"Eve"}""";
        ConfigureClientResponse(json);

        var messages = new List<LlmMessage>
        {
            new(LlmRole.User, "Extract the name")
        }.AsReadOnly();
        var extraParams = JsonDocument.Parse("""{"custom":"value"}""").RootElement;
        var originalRequest = new ChatCompletionRequest(
            Messages: messages,
            Model: "test-model",
            Temperature: 0.5,
            ExtraParameters: extraParams);

        var requestCopy = originalRequest with { };

        await _executor.ExecuteAsync<TestDto>(originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(originalRequest.Messages, Is.SameAs(messages));
            Assert.That(originalRequest.Messages, Has.Count.EqualTo(1));
            Assert.That(originalRequest.Messages[0].Content, Is.EqualTo("Extract the name"));
            Assert.That(originalRequest.Model, Is.EqualTo("test-model"));
            Assert.That(originalRequest.Temperature, Is.EqualTo(0.5));
            Assert.That(originalRequest.ExtraParameters.HasValue, Is.True);
            Assert.That(originalRequest.ExtraParameters!.Value.GetProperty("custom").GetString(),
                Is.EqualTo("value"));
            Assert.That(originalRequest, Is.EqualTo(requestCopy));
        });
        await _client.Received(1).GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Constructor validation

    [Test]
    public void Constructor_NullClient_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new StructuredOutputAttemptExecutor(null!, _generator, _adapter, _validator, _planResolver));
    }

    [Test]
    public void Constructor_NullGenerator_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new StructuredOutputAttemptExecutor(_client, null!, _adapter, _validator, _planResolver));
    }

    [Test]
    public void Constructor_NullAdapter_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new StructuredOutputAttemptExecutor(_client, _generator, null!, _validator, _planResolver));
    }

    [Test]
    public void Constructor_NullValidator_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new StructuredOutputAttemptExecutor(_client, _generator, _adapter, null!, _planResolver));
    }

    [Test]
    public void Constructor_NullPlanResolver_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new StructuredOutputAttemptExecutor(_client, _generator, _adapter, _validator, null!));
    }

    #endregion

    #region Helpers

    private static ChatCompletionRequest CreateRequest() =>
        new(Messages: [new LlmMessage(LlmRole.User, "Test prompt")]);

    private void ConfigureClientResponse(
        string content,
        bool isSuccess = true,
        string? refusal = null,
        string? incompleteReason = null,
        int promptTokens = 10,
        int completionTokens = 20)
    {
        _client.GetChatCompletionAsync(Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: content,
                Model: "test-model",
                PromptTokens: promptTokens,
                CompletionTokens: completionTokens,
                IsSuccess: isSuccess,
                Refusal: refusal,
                IncompleteReason: incompleteReason));
    }

    public sealed class TestDto
    {
        public string? Name { get; set; }
    }

    public sealed class StrictDto
    {
        public required string Name { get; init; }
    }

    #endregion
}
