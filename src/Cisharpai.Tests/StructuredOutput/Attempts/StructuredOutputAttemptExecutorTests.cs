using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Cisharpai.Features.Chat;
using Cisharpai.Models;
using Cisharpai.StructuredOutput.Attempts;
using Cisharpai.StructuredOutput.Contracts;
using NSubstitute;

namespace Cisharpai.Tests.StructuredOutput.Attempts;

[TestFixture]
public class StructuredOutputAttemptExecutorTests
{
    private IChatCompletionClient _client = null!;
    private IJsonOutputFeature _jsonOutputFeature = null!;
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
        _jsonOutputFeature = Substitute.For<IJsonOutputFeature>();
        _client.Features.Get<IJsonOutputFeature>().Returns(_jsonOutputFeature);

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
        await _jsonOutputFeature.Received(1).GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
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
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Provider failure

    [Test]
    public async Task Generic_ProviderReturnsError_ReturnsProviderFailure()
    {
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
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
        await _jsonOutputFeature.Received(1).GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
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

        _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Generic_CancellationAfterReturn_ThrowsWithOneCall()
    {
        using var cts = new CancellationTokenSource();

        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(_ =>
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

        _jsonOutputFeature.Received(1).GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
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
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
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
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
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
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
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
        await _jsonOutputFeature.Received(1).GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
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

    #region Dispatch per plan mode

    [Test]
    public async Task Strict_DispatchesViaJsonFeature_WithJsonSchemaOptions()
    {
        const string json = """{"Name":"Strict"}""";
        JsonOutputOptions? capturedOptions = null;
        ChatCompletionRequest? capturedRequest = null;
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Do<ChatCompletionRequest>(r => capturedRequest = r),
                Arg.Do<JsonOutputOptions>(o => capturedOptions = o),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        var originalRequest = CreateRequest();
        var result = await _executor.ExecuteAsync<TestDto>(
            originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(capturedOptions, Is.Not.Null);
            Assert.That(capturedOptions!.Mode, Is.EqualTo(JsonOutputMode.JsonSchema));
            Assert.That(capturedOptions.SchemaName, Is.EqualTo(nameof(TestDto)));
            Assert.That(capturedOptions.JsonSchema, Is.Not.Null);
            Assert.That(capturedOptions.Strict, Is.True);
            Assert.That(capturedRequest, Is.Not.SameAs(originalRequest));
        });
        await _jsonOutputFeature.Received(1).GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task JsonMode_DispatchesViaJsonFeature_WithJsonModeOptions()
    {
        const string json = """{"Name":"JM"}""";
        var jsonModePlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(jsonModePlan);

        JsonOutputOptions? capturedOptions = null;
        ChatCompletionRequest? capturedRequest = null;
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Do<ChatCompletionRequest>(r => capturedRequest = r),
                Arg.Do<JsonOutputOptions>(o => capturedOptions = o),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        var originalRequest = CreateRequest();
        var result = await _executor.ExecuteAsync<TestDto>(
            originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(capturedOptions, Is.Not.Null);
            Assert.That(capturedOptions!.Mode, Is.EqualTo(JsonOutputMode.JsonMode));
            Assert.That(capturedRequest, Is.Not.Null);
            Assert.That(capturedRequest!.Messages[0].Role, Is.EqualTo(LlmRole.System));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.Contain("Respond with valid JSON"));
        });
        await _jsonOutputFeature.Received(1).GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Prompt_AppendsSchemaInstruction_OriginalPreserved_OneCall()
    {
        const string json = """{"Name":"Prompt"}""";
        var promptPlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(promptPlan);

        ChatCompletionRequest? capturedRequest = null;
        _client.GetChatCompletionAsync(
                Arg.Do<ChatCompletionRequest>(r => capturedRequest = r),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        var originalRequest = CreateRequest();
        var originalMessageCount = originalRequest.Messages.Count;

        var result = await _executor.ExecuteAsync<TestDto>(
            originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(capturedRequest, Is.Not.Null);
            Assert.That(capturedRequest!.Messages, Has.Count.EqualTo(originalMessageCount + 1));
            Assert.That(capturedRequest.Messages[0].Role, Is.EqualTo(LlmRole.System));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.Contain("Respond with valid JSON"));
            Assert.That(originalRequest.Messages, Has.Count.EqualTo(originalMessageCount));
            Assert.That(capturedRequest, Is.Not.SameAs(originalRequest));
        });
        await _client.Received(1).GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task JsonMode_WithExistingSystemMessage_InjectsSchemaIntoFirstSystemMessage()
    {
        const string json = """{"Name":"JM2"}""";
        var jsonModePlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(jsonModePlan);

        var distinctSchema = JsonNode.Parse("""{"type":"object","properties":{"Age":{"type":"integer"}}}""")!;
        _adapter.Adapt(Arg.Any<JsonNode>(), Arg.Any<EnforcementPlan>())
            .Returns(new SchemaAdaptationResult { AdaptedSchema = distinctSchema });

        ChatCompletionRequest? capturedRequest = null;
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Do<ChatCompletionRequest>(r => capturedRequest = r),
                Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        var originalRequest = new ChatCompletionRequest(
            Messages: new List<LlmMessage>
            {
                new(LlmRole.System, "You are a helpful assistant."),
                new(LlmRole.User, "Extract info")
            }.AsReadOnly());

        var result = await _executor.ExecuteAsync<TestDto>(
            originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(capturedRequest, Is.Not.Null);
            Assert.That(capturedRequest!.Messages, Has.Count.EqualTo(2));
            Assert.That(capturedRequest.Messages[0].Role, Is.EqualTo(LlmRole.System));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.StartWith("You are a helpful assistant."));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.Contain("Respond with valid JSON"));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.Contain("integer"));
            Assert.That(capturedRequest.Messages[1].Content, Is.EqualTo("Extract info"));
            Assert.That(originalRequest.Messages, Has.Count.EqualTo(2));
            Assert.That(originalRequest.Messages[0].Content,
                Is.EqualTo("You are a helpful assistant."));
        });
    }

    [Test]
    public async Task JsonMode_WithoutSystemMessage_AddsSystemMessageWithSchema()
    {
        const string json = """{"Name":"JM3"}""";
        var jsonModePlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(jsonModePlan);

        var distinctSchema = JsonNode.Parse("""{"type":"object","properties":{"Score":{"type":"number"}}}""")!;
        _adapter.Adapt(Arg.Any<JsonNode>(), Arg.Any<EnforcementPlan>())
            .Returns(new SchemaAdaptationResult { AdaptedSchema = distinctSchema });

        ChatCompletionRequest? capturedRequest = null;
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Do<ChatCompletionRequest>(r => capturedRequest = r),
                Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        var originalRequest = new ChatCompletionRequest(
            Messages: new List<LlmMessage>
            {
                new(LlmRole.User, "Score this")
            }.AsReadOnly());

        var result = await _executor.ExecuteAsync<TestDto>(
            originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(capturedRequest, Is.Not.Null);
            Assert.That(capturedRequest!.Messages, Has.Count.EqualTo(2));
            Assert.That(capturedRequest.Messages[0].Role, Is.EqualTo(LlmRole.System));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.Contain("Respond with valid JSON"));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.Contain("number"));
            Assert.That(capturedRequest.Messages[1].Content, Is.EqualTo("Score this"));
            Assert.That(originalRequest.Messages, Has.Count.EqualTo(1));
            Assert.That(originalRequest.Messages[0].Role, Is.EqualTo(LlmRole.User));
        });
    }

    [Test]
    public async Task Prompt_WithExistingSystemMessage_InjectsSchemaIntoFirstSystemMessage()
    {
        const string json = """{"Name":"Prompt2"}""";
        var promptPlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(promptPlan);

        var distinctSchema = JsonNode.Parse("""{"type":"object","properties":{"City":{"type":"string"}}}""")!;
        _adapter.Adapt(Arg.Any<JsonNode>(), Arg.Any<EnforcementPlan>())
            .Returns(new SchemaAdaptationResult { AdaptedSchema = distinctSchema });

        ChatCompletionRequest? capturedRequest = null;
        _client.GetChatCompletionAsync(
                Arg.Do<ChatCompletionRequest>(r => capturedRequest = r),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        var originalRequest = new ChatCompletionRequest(
            Messages: new List<LlmMessage>
            {
                new(LlmRole.System, "You extract locations."),
                new(LlmRole.User, "Find the city")
            }.AsReadOnly());

        var result = await _executor.ExecuteAsync<TestDto>(
            originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(capturedRequest, Is.Not.Null);
            Assert.That(capturedRequest!.Messages, Has.Count.EqualTo(2));
            Assert.That(capturedRequest.Messages[0].Role, Is.EqualTo(LlmRole.System));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.StartWith("You extract locations."));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.Contain("Respond with valid JSON"));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.Contain("City"));
            Assert.That(capturedRequest.Messages[1].Content, Is.EqualTo("Find the city"));
            Assert.That(originalRequest.Messages, Has.Count.EqualTo(2));
            Assert.That(originalRequest.Messages[0].Content,
                Is.EqualTo("You extract locations."));
        });
        await _client.Received(1).GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Prompt_WithoutSystemMessage_AddsSystemMessageWithSchema()
    {
        const string json = """{"Name":"Prompt3"}""";
        var promptPlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(promptPlan);

        var distinctSchema = JsonNode.Parse("""{"type":"object","properties":{"Color":{"type":"string"}}}""")!;
        _adapter.Adapt(Arg.Any<JsonNode>(), Arg.Any<EnforcementPlan>())
            .Returns(new SchemaAdaptationResult { AdaptedSchema = distinctSchema });

        ChatCompletionRequest? capturedRequest = null;
        _client.GetChatCompletionAsync(
                Arg.Do<ChatCompletionRequest>(r => capturedRequest = r),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        var originalRequest = new ChatCompletionRequest(
            Messages: new List<LlmMessage>
            {
                new(LlmRole.User, "What color is the sky?")
            }.AsReadOnly());

        var result = await _executor.ExecuteAsync<TestDto>(
            originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(capturedRequest, Is.Not.Null);
            Assert.That(capturedRequest!.Messages, Has.Count.EqualTo(2));
            Assert.That(capturedRequest.Messages[0].Role, Is.EqualTo(LlmRole.System));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.Contain("Respond with valid JSON"));
            Assert.That(capturedRequest.Messages[0].Content,
                Does.Contain("Color"));
            Assert.That(capturedRequest.Messages[1].Content, Is.EqualTo("What color is the sky?"));
            Assert.That(originalRequest.Messages, Has.Count.EqualTo(1));
            Assert.That(originalRequest.Messages[0].Role, Is.EqualTo(LlmRole.User));
        });
        await _client.Received(1).GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task JsonMode_SystemMessageMetadata_PreservedAfterInjection()
    {
        const string json = """{"Name":"Meta"}""";
        var jsonModePlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(jsonModePlan);

        ChatCompletionRequest? capturedRequest = null;
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Do<ChatCompletionRequest>(r => capturedRequest = r),
                Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        var contentParts = new MessageContentPart[]
        {
            new TextContentPart("system instructions")
        };
        var originalRequest = new ChatCompletionRequest(
            Messages: new List<LlmMessage>
            {
                new(LlmRole.System, "Original system", ContentParts: contentParts),
                new(LlmRole.User, "Query")
            }.AsReadOnly());

        var result = await _executor.ExecuteAsync<TestDto>(
            originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var injectedParts = capturedRequest!.Messages[0].ContentParts!;
            Assert.That(injectedParts, Is.Not.Null);
            Assert.That(injectedParts, Has.Count.EqualTo(2));
            Assert.That(injectedParts[0], Is.SameAs(contentParts[0]));
            Assert.That(injectedParts[1], Is.InstanceOf<TextContentPart>());
            Assert.That(((TextContentPart)injectedParts[1]).Text,
                Does.Contain("Respond with valid JSON"));
            Assert.That(injectedParts, Is.Not.SameAs(contentParts));
            Assert.That(capturedRequest.Messages[0].ToolCallId, Is.Null);
            Assert.That(capturedRequest.Messages[0].ToolCalls, Is.Null);
        });
    }

    [Test]
    public async Task UnsupportedDispatch_ClientLacksJsonFeature_RejectsBeforeCall()
    {
        _client.Features.Get<IJsonOutputFeature>().Returns((IJsonOutputFeature?)null);

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ProviderFailure));
            Assert.That(result.Attempts, Is.Empty);
            Assert.That(result.ErrorMessage,
                Does.Contain("does not support IJsonOutputFeature"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Cancellation on entry

    [Test]
    public void Generic_CancellationOnEntry_ThrowsBeforeSchemaGeneration()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await _executor.ExecuteAsync<TestDto>(
                CreateRequest(), new StructuredOutputOptions(), cts.Token));

        _generator.DidNotReceive().GenerateSchema(Arg.Any<Type>(), Arg.Any<JsonSerializerOptions?>());
    }

    [Test]
    public void RuntimeType_CancellationOnEntry_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await _executor.ExecuteAsync(
                CreateRequest(), typeof(TestDto), new StructuredOutputOptions(), cts.Token));

        _generator.DidNotReceive().GenerateSchema(Arg.Any<Type>(), Arg.Any<JsonSerializerOptions?>());
        _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void ExplicitSchema_CancellationOnEntry_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var schema = JsonNode.Parse("""{"type":"object"}""")!;
        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await _executor.ExecuteAsync(
                CreateRequest(), schema, new StructuredOutputOptions(), cts.Token));

        _adapter.DidNotReceive().Adapt(Arg.Any<JsonNode>(), Arg.Any<EnforcementPlan>());
        _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void CancellationOnEntry_EvenWithRejectedPreflight_ThrowsOCE()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(UnsupportedPlan);

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await _executor.ExecuteAsync<TestDto>(
                CreateRequest(), new StructuredOutputOptions(), cts.Token));
    }

    #endregion

    #region Serializer options snapshot

    [Test]
    public async Task SerializerOptions_NullSnapshots_ToDefaultForGeneration()
    {
        JsonSerializerOptions? capturedOptions = null;
        _generator.GenerateSchema(
                Arg.Any<Type>(),
                Arg.Do<JsonSerializerOptions?>(o => capturedOptions = o))
            .Returns(TestSchema);

        ConfigureClientResponse("""{"Name":"Alice"}""");

        await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions { SerializerOptions = null });

        Assert.That(capturedOptions, Is.SameAs(JsonSerializerOptions.Default));
    }

    [Test]
    public async Task Generic_CallerMutatesSerializerOptionsDuringAwait_BindUsesOriginalSettings()
    {
        var callerOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        _generator.GenerateSchema(Arg.Any<Type>(), Arg.Any<JsonSerializerOptions?>())
            .Returns(TestSchema);

        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                callerOptions.PropertyNameCaseInsensitive = false;
                callerOptions.WriteIndented = true;
                return new ChatCompletionResponse(
                    Content: """{"name":"Alice"}""", Model: "test",
                    PromptTokens: 10, CompletionTokens: 20, IsSuccess: true);
            });

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions { SerializerOptions = callerOptions });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Name, Is.EqualTo("Alice"));
            Assert.That(callerOptions.PropertyNameCaseInsensitive, Is.False);
            Assert.That(callerOptions.WriteIndented, Is.True);
        });
    }

    [Test]
    public async Task RuntimeType_CallerMutatesSerializerOptionsDuringAwait_BindUsesOriginalSettings()
    {
        var callerOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        _generator.GenerateSchema(Arg.Any<Type>(), Arg.Any<JsonSerializerOptions?>())
            .Returns(TestSchema);

        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                callerOptions.PropertyNameCaseInsensitive = false;
                callerOptions.WriteIndented = true;
                return new ChatCompletionResponse(
                    Content: """{"name":"Charlie"}""", Model: "test",
                    PromptTokens: 10, CompletionTokens: 20, IsSuccess: true);
            });

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(TestDto),
            new StructuredOutputOptions { SerializerOptions = callerOptions });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.InstanceOf<TestDto>());
            Assert.That(((TestDto)result.Value!).Name, Is.EqualTo("Charlie"));
            Assert.That(callerOptions.PropertyNameCaseInsensitive, Is.False);
            Assert.That(callerOptions.WriteIndented, Is.True);
        });
    }

    [Test]
    public async Task Generic_CallerOptionsRemainWritableAfterCompletion()
    {
        var callerOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        ConfigureClientResponse("""{"Name":"Alice"}""");

        await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions { SerializerOptions = callerOptions });

        Assert.DoesNotThrow(() =>
        {
            callerOptions.WriteIndented = true;
            callerOptions.PropertyNameCaseInsensitive = false;
        });
    }

    [Test]
    public async Task RuntimeType_CallerOptionsRemainWritableAfterCompletion()
    {
        var callerOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        ConfigureClientResponse("""{"Name":"Alice"}""");

        await _executor.ExecuteAsync(
            CreateRequest(), typeof(TestDto),
            new StructuredOutputOptions { SerializerOptions = callerOptions });

        Assert.DoesNotThrow(() =>
        {
            callerOptions.WriteIndented = true;
            callerOptions.PropertyNameCaseInsensitive = false;
        });
    }

    #endregion

    #region Deep-clone explicit schema

    [Test]
    public async Task ExplicitSchema_CallerMutatesDuringAwait_ExecutorUsesSnapshot()
    {
        var explicitSchema = JsonNode.Parse(
            """{"type":"object","properties":{"Name":{"type":"string"}}}""")!;

        JsonNode? capturedValidationSchema = null;
        _validator.Validate(
                Arg.Any<JsonElement>(),
                Arg.Do<JsonNode>(s => capturedValidationSchema = s))
            .Returns([]);

        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                explicitSchema["type"] = "MUTATED";
                return new ChatCompletionResponse(
                    Content: """{"Name":"Bob"}""", Model: "test",
                    PromptTokens: 10, CompletionTokens: 20, IsSuccess: true);
            });

        var result = await _executor.ExecuteAsync(
            CreateRequest(), explicitSchema, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(capturedValidationSchema, Is.Not.Null);
            Assert.That(capturedValidationSchema!["type"]?.GetValue<string>(),
                Is.EqualTo("object"));
            Assert.That(explicitSchema["type"]?.GetValue<string>(),
                Is.EqualTo("MUTATED"));
        });
    }

    #endregion

    #region Adaptation issues on rejection

    [Test]
    public async Task PreflightRejection_PreservesAdaptationIssues_WithPathsAndKeywords()
    {
        var adaptationIssues = new List<ValidationDiagnostic>
        {
            new("/properties/data/patternProperties", "unsupported keyword",
                "$.properties.data", "patternProperties"),
            new("/properties/items/if", "conditional not supported",
                "$.properties.items", "if")
        };

        _adapter.Adapt(Arg.Any<JsonNode>(), Arg.Any<EnforcementPlan>())
            .Returns(new SchemaAdaptationResult
            {
                AdaptedSchema = TestSchema,
                IsCompatible = false,
                Issues = adaptationIssues
            });

        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(new EnforcementPlan
            {
                RequestedMode = SchemaEnforcement.Strict,
                EffectiveMode = SchemaEnforcement.Strict,
                IsSupported = false,
                RejectionReason = "Unsupported schema keyword: patternProperties"
            });

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Attempts, Is.Empty);
            Assert.That(result.Diagnostics, Has.Count.EqualTo(3));
            Assert.That(result.Diagnostics[0].InstancePath,
                Is.EqualTo("/properties/data/patternProperties"));
            Assert.That(result.Diagnostics[0].Keyword, Is.EqualTo("patternProperties"));
            Assert.That(result.Diagnostics[1].InstancePath,
                Is.EqualTo("/properties/items/if"));
            Assert.That(result.Diagnostics[1].Keyword, Is.EqualTo("if"));
            Assert.That(result.Diagnostics[2].InstancePath, Is.EqualTo("$"));
            Assert.That(result.Diagnostics[2].Message,
                Is.EqualTo("Unsupported schema keyword: patternProperties"));
        });
    }

    #endregion

    #region JsonException diagnostics

    [Test]
    public async Task InvalidJson_DiagnosticsContainExceptionMessage_OnAttemptAndResult()
    {
        ConfigureClientResponse("not valid json at all {{{");

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.JsonSyntaxError));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Diagnostics[0].InstancePath, Is.EqualTo("$"));
            Assert.That(result.Diagnostics[0].Message, Is.Not.Null.And.Not.Empty);
            Assert.That(result.Attempts[0].Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Attempts[0].Diagnostics[0].Message,
                Is.EqualTo(result.Diagnostics[0].Message));
        });
    }

    #endregion

    #region Schema name normalization

    [Test]
    public async Task Generic_DerivedSchemaName_NormalizesGenericBacktick()
    {
        const string json = """{"Name":"Alice"}""";
        JsonOutputOptions? capturedOptions = null;
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(),
                Arg.Do<JsonOutputOptions>(o => capturedOptions = o),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        await _executor.ExecuteAsync<List<TestDto>>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(capturedOptions, Is.Not.Null);
            Assert.That(capturedOptions!.SchemaName, Does.Not.Contain("`"));
            Assert.That(capturedOptions.SchemaName,
                Does.Match(@"^[A-Za-z0-9_\-]{1,64}$"));
        });
    }

    [Test]
    public async Task RuntimeType_DerivedSchemaName_TruncatesLongName()
    {
        const string json = """{"Name":"Bob"}""";
        JsonOutputOptions? capturedOptions = null;
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(),
                Arg.Do<JsonOutputOptions>(o => capturedOptions = o),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        await _executor.ExecuteAsync(
            CreateRequest(), typeof(TestDto),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(capturedOptions, Is.Not.Null);
            Assert.That(capturedOptions!.SchemaName, Has.Length.LessThanOrEqualTo(64));
            Assert.That(capturedOptions.SchemaName,
                Does.Match(@"^[A-Za-z0-9_\-]{1,64}$"));
        });
    }

    [Test]
    public async Task Generic_ExplicitSchemaName_PreservedWithoutNormalization()
    {
        const string json = """{"Name":"Eve"}""";
        JsonOutputOptions? capturedOptions = null;
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(),
                Arg.Do<JsonOutputOptions>(o => capturedOptions = o),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        await _executor.ExecuteAsync<TestDto>(
            CreateRequest(),
            new StructuredOutputOptions { SchemaName = "My Custom Name!" });

        Assert.That(capturedOptions!.SchemaName, Is.EqualTo("My Custom Name!"));
    }

    [Test]
    public void NormalizeSchemaName_RemovesInvalidChars_And_Truncates()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                StructuredOutputAttemptExecutor.NormalizeSchemaName("List`1"),
                Is.EqualTo("List_1"));
            Assert.That(
                StructuredOutputAttemptExecutor.NormalizeSchemaName(
                    new string('A', 100)),
                Has.Length.EqualTo(64));
            Assert.That(
                StructuredOutputAttemptExecutor.NormalizeSchemaName("My<Type>"),
                Is.EqualTo("My_Type_"));
            Assert.That(
                StructuredOutputAttemptExecutor.NormalizeSchemaName("valid_name-1"),
                Is.EqualTo("valid_name-1"));
        });
    }

    #endregion

    #region ContentParts injection

    [Test]
    public async Task JsonMode_WithContentParts_InjectsIntoContentAndParts()
    {
        const string json = """{"Name":"Parts"}""";
        var jsonModePlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(jsonModePlan);

        ChatCompletionRequest? capturedRequest = null;
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Do<ChatCompletionRequest>(r => capturedRequest = r),
                Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        var originalParts = new MessageContentPart[]
        {
            new TextContentPart("system instructions")
        };
        var originalRequest = new ChatCompletionRequest(
            Messages: new List<LlmMessage>
            {
                new(LlmRole.System, "Original system", ContentParts: originalParts),
                new(LlmRole.User, "Query")
            }.AsReadOnly());

        var result = await _executor.ExecuteAsync<TestDto>(
            originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var sysMsg = capturedRequest!.Messages[0];
            Assert.That(sysMsg.Content, Does.Contain("Respond with valid JSON"));
            Assert.That(sysMsg.ContentParts, Is.Not.Null);
            Assert.That(sysMsg.ContentParts, Has.Count.EqualTo(2));
            Assert.That(sysMsg.ContentParts![0], Is.InstanceOf<TextContentPart>());
            Assert.That(((TextContentPart)sysMsg.ContentParts[0]).Text,
                Is.EqualTo("system instructions"));
            Assert.That(sysMsg.ContentParts[1], Is.InstanceOf<TextContentPart>());
            Assert.That(((TextContentPart)sysMsg.ContentParts[1]).Text,
                Does.Contain("Respond with valid JSON"));
            Assert.That(sysMsg.ContentParts, Is.Not.SameAs(originalParts));
            Assert.That(originalRequest.Messages[0].ContentParts, Is.SameAs(originalParts));
            Assert.That(originalRequest.Messages[0].ContentParts, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Prompt_WithContentParts_InjectsIntoContentAndParts()
    {
        const string json = """{"Name":"PromptParts"}""";
        var promptPlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(promptPlan);

        ChatCompletionRequest? capturedRequest = null;
        _client.GetChatCompletionAsync(
                Arg.Do<ChatCompletionRequest>(r => capturedRequest = r),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        var originalParts = new MessageContentPart[]
        {
            new TextContentPart("be concise")
        };
        var originalRequest = new ChatCompletionRequest(
            Messages: new List<LlmMessage>
            {
                new(LlmRole.System, "Be concise", ContentParts: originalParts),
                new(LlmRole.User, "Extract info")
            }.AsReadOnly());

        var result = await _executor.ExecuteAsync<TestDto>(
            originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var sysMsg = capturedRequest!.Messages[0];
            Assert.That(sysMsg.Content, Does.Contain("Respond with valid JSON"));
            Assert.That(sysMsg.ContentParts, Is.Not.Null);
            Assert.That(sysMsg.ContentParts, Has.Count.EqualTo(2));
            Assert.That(((TextContentPart)sysMsg.ContentParts![1]).Text,
                Does.Contain("Respond with valid JSON"));
            Assert.That(originalRequest.Messages[0].ContentParts, Is.SameAs(originalParts));
            Assert.That(originalRequest.Messages[0].ContentParts, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task JsonMode_WithoutContentParts_DoesNotAddContentParts()
    {
        const string json = """{"Name":"NoParts"}""";
        var jsonModePlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(jsonModePlan);

        ChatCompletionRequest? capturedRequest = null;
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Do<ChatCompletionRequest>(r => capturedRequest = r),
                Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(new ChatCompletionResponse(
                Content: json, Model: "test", PromptTokens: 10,
                CompletionTokens: 20, IsSuccess: true));

        var originalRequest = new ChatCompletionRequest(
            Messages: new List<LlmMessage>
            {
                new(LlmRole.System, "You are helpful."),
                new(LlmRole.User, "Query")
            }.AsReadOnly());

        var result = await _executor.ExecuteAsync<TestDto>(
            originalRequest, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var sysMsg = capturedRequest!.Messages[0];
            Assert.That(sysMsg.Content, Does.Contain("Respond with valid JSON"));
            Assert.That(sysMsg.ContentParts, Is.Null);
        });
    }

    #endregion

    #region Refusal and incomplete before provider failure

    [Test]
    public async Task IncompleteWithIsSuccessFalse_ReturnsIncompleteResponse_NotProviderFailure()
    {
        var response = new ChatCompletionResponse(
            Content: """{"Name":"Al""",
            Model: "test-model",
            PromptTokens: 50,
            CompletionTokens: 100,
            IsSuccess: false,
            IncompleteReason: "length",
            ErrorMessage: "Azure OpenAI response was incomplete because finish_reason was 'length'.");

        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(response);

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.IncompleteResponse));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].RawJson, Is.EqualTo("""{"Name":"Al"""));
            Assert.That(result.Attempts[0].SourceResponse, Is.Not.Null);
            Assert.That(result.Attempts[0].SourceResponse!.IncompleteReason,
                Is.EqualTo("length"));
            Assert.That(result.PromptTokens, Is.EqualTo(50));
            Assert.That(result.CompletionTokens, Is.EqualTo(100));
        });
    }

    [Test]
    public async Task RefusalWithIsSuccessFalse_ReturnsRefusal_NotProviderFailure()
    {
        var response = new ChatCompletionResponse(
            Content: "",
            Model: "test-model",
            PromptTokens: 30,
            CompletionTokens: 5,
            IsSuccess: false,
            Refusal: "I cannot comply with this request.",
            ErrorMessage: "Model refused to generate output.");

        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(response);

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Refusal));
            Assert.That(result.Refusal, Is.EqualTo("I cannot comply with this request."));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].SourceResponse, Is.Not.Null);
            Assert.That(result.PromptTokens, Is.EqualTo(30));
            Assert.That(result.CompletionTokens, Is.EqualTo(5));
        });
    }

    [Test]
    public async Task LengthTruncation_PreservesPartialJsonAndUsage()
    {
        var partialJson = """{"items":[{"id":1},{"id":2""";
        var response = new ChatCompletionResponse(
            Content: partialJson,
            Model: "gpt-4",
            PromptTokens: 200,
            CompletionTokens: 4096,
            IsSuccess: false,
            IncompleteReason: "length");

        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(response);

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.IncompleteResponse));
            Assert.That(result.RawResponseJson, Is.EqualTo(partialJson));
            Assert.That(result.Attempts[0].RawJson, Is.EqualTo(partialJson));
            Assert.That(result.PromptTokens, Is.EqualTo(200));
            Assert.That(result.CompletionTokens, Is.EqualTo(4096));
        });
    }

    #endregion

    #region NotSupportedException binding failure

    [Test]
    public async Task Generic_NotSupportedException_ReturnsConfigurationFailure_WithDiagnostics()
    {
        const string json = """{"Value":"test"}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<AbstractTarget>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome,
                Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts[0].SourceResponse, Is.Not.Null);
            Assert.That(result.Attempts[0].SourceResponse!.IsSuccess, Is.True);
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Diagnostics[0].InstancePath, Is.EqualTo("$"));
            Assert.That(result.ErrorMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task RuntimeType_NotSupportedException_ReturnsConfigurationFailure_WithDiagnostics()
    {
        const string json = """{"Value":"test"}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(AbstractTarget),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome,
                Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts[0].SourceResponse, Is.Not.Null);
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.ErrorMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task ExplicitSchema_WithAbstractTarget_UsesExplicitSchemaPath_ReturnsJsonElement()
    {
        const string json = """{"Value":"test"}""";
        ConfigureClientResponse(json);

        var explicitSchema = JsonNode.Parse(
            """{"type":"object","properties":{"Value":{"type":"string"}}}""")!;

        var result = await _executor.ExecuteAsync(
            CreateRequest(), explicitSchema,
            new StructuredOutputOptions { SchemaName = "AbstractSchema" });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(result.Value.GetProperty("Value").GetString(),
                Is.EqualTo("test"));
        });
    }

    #endregion

    #region Polymorphic binding — missing discriminator

    [Test]
    public async Task Generic_PolymorphicAbstract_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """{"Amount":42}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<PolymorphicTarget>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome,
                Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].SourceResponse, Is.Not.Null);
            Assert.That(result.Attempts[0].SourceResponse!.IsSuccess, Is.True);
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.Diagnostics[0].InstancePath, Is.EqualTo("$"));
            Assert.That(result.ErrorMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task RuntimeType_PolymorphicAbstract_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """{"Amount":42}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(PolymorphicTarget),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome,
                Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts[0].SourceResponse, Is.Not.Null);
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.ErrorMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task Generic_PolymorphicAbstract_WithDiscriminator_ReturnsSuccess()
    {
        const string json = """{"$type":"concrete","Amount":42,"Detail":"widget"}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<PolymorphicTarget>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(result.Value, Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value!.Amount, Is.EqualTo(42));
            Assert.That(((ConcreteOrder)result.Value).Detail, Is.EqualTo("widget"));
        });
    }

    [Test]
    public async Task RuntimeType_PolymorphicAbstract_WithDiscriminator_ReturnsSuccess()
    {
        const string json = """{"$type":"concrete","Amount":42,"Detail":"widget"}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(PolymorphicTarget),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Success));
            Assert.That(result.Value, Is.InstanceOf<ConcreteOrder>());
            Assert.That(((ConcreteOrder)result.Value!).Amount, Is.EqualTo(42));
            Assert.That(((ConcreteOrder)result.Value).Detail, Is.EqualTo("widget"));
        });
    }

    #endregion

    #region Polymorphic binding — nested and collection targets

    [Test]
    public async Task Generic_Envelope_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """{"Order":{"Amount":42}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<PolymorphicEnvelope>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task RuntimeType_Envelope_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """{"Order":{"Amount":42}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(PolymorphicEnvelope),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task Generic_Envelope_WithDiscriminator_ReturnsSuccess()
    {
        const string json = """{"Order":{"$type":"concrete","Amount":42}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<PolymorphicEnvelope>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Order, Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value.Order.Amount, Is.EqualTo(42));
        });
    }

    [Test]
    public async Task RuntimeType_Envelope_WithDiscriminator_ReturnsSuccess()
    {
        const string json = """{"Order":{"$type":"concrete","Amount":42}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(PolymorphicEnvelope),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var envelope = (PolymorphicEnvelope)result.Value!;
            Assert.That(envelope.Order, Is.InstanceOf<ConcreteOrder>());
            Assert.That(envelope.Order.Amount, Is.EqualTo(42));
        });
    }

    [Test]
    public async Task Generic_ListOfPolymorphic_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """[{"Amount":42}]""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<List<PolymorphicTarget>>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task RuntimeType_ListOfPolymorphic_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """[{"Amount":42}]""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(List<PolymorphicTarget>),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task Generic_ListOfPolymorphic_WithDiscriminator_ReturnsSuccess()
    {
        const string json = """[{"$type":"concrete","Amount":42}]""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<List<PolymorphicTarget>>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(1));
            Assert.That(result.Value![0], Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value[0].Amount, Is.EqualTo(42));
        });
    }

    [Test]
    public async Task Generic_CollectionEnvelope_ValidFirstMissingSecond_ReturnsBindingFailure()
    {
        const string json = """{"Orders":[{"$type":"concrete","Amount":10},{"Amount":20}]}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<PolymorphicListEnvelope>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task RuntimeType_CollectionEnvelope_ValidFirstMissingSecond_ReturnsBindingFailure()
    {
        const string json = """{"Orders":[{"$type":"concrete","Amount":10},{"Amount":20}]}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(PolymorphicListEnvelope),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task Generic_CollectionEnvelope_AllWithDiscriminator_ReturnsSuccess()
    {
        const string json = """{"Orders":[{"$type":"concrete","Amount":10},{"$type":"concrete","Amount":20}]}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<PolymorphicListEnvelope>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Orders, Has.Count.EqualTo(2));
            Assert.That(result.Value.Orders[0], Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value.Orders[0].Amount, Is.EqualTo(10));
            Assert.That(result.Value.Orders[1], Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value.Orders[1].Amount, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task Generic_MixedEnvelope_ValidPolymorphicSibling_UnsupportedAbstract_ReturnsConfigurationFailure()
    {
        const string json = """{"Order":{"$type":"concrete","Amount":42},"Other":{"Value":"test"}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<MixedEnvelope>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task RuntimeType_MixedEnvelope_ValidPolymorphicSibling_UnsupportedAbstract_ReturnsConfigurationFailure()
    {
        const string json = """{"Order":{"$type":"concrete","Amount":42},"Other":{"Value":"test"}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(MixedEnvelope),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    #endregion

    #region Classification defect regressions

    [Test]
    public async Task Generic_SelectedDerived_UnsupportedAbstract_ReturnsConfigurationFailure()
    {
        const string json = """{"$type":"derived","Id":1,"Unsupported":{"Value":"test"}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<SelectableWithUnsupported>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task RuntimeType_SelectedDerived_UnsupportedAbstract_ReturnsConfigurationFailure()
    {
        const string json = """{"$type":"derived","Id":1,"Unsupported":{"Value":"test"}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(SelectableWithUnsupported),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task Generic_SelectedDerived_NestedPolymorphicMissing_ReturnsBindingFailure()
    {
        const string json = """{"$type":"derived","Id":1,"Nested":{"Amount":42}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<SelectableWithCorrectable>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task RuntimeType_SelectedDerived_NestedPolymorphicMissing_ReturnsBindingFailure()
    {
        const string json = """{"$type":"derived","Id":1,"Nested":{"Amount":42}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(SelectableWithCorrectable),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task Generic_SelectedDerived_NestedPolymorphicPresent_ReturnsSuccess()
    {
        const string json = """{"$type":"derived","Id":1,"Nested":{"$type":"concrete","Amount":42}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<SelectableWithCorrectable>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.Success));
            var derived = (DerivedWithNestedPolymorphic)result.Value!;
            Assert.That(derived.Id, Is.EqualTo(1));
            Assert.That(derived.Nested, Is.InstanceOf<ConcreteOrder>());
            Assert.That(derived.Nested.Amount, Is.EqualTo(42));
        });
    }

    [Test]
    public async Task Generic_SelfRegistered_UnsupportedAbstract_ReturnsConfigurationFailure()
    {
        const string json = """{"$type":"self","Id":1,"Unsupported":{"Value":"test"}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<SelfRegisteredWithAbstract>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task RuntimeType_SelfRegistered_UnsupportedAbstract_ReturnsConfigurationFailure()
    {
        const string json = """{"$type":"self","Id":1,"Unsupported":{"Value":"test"}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(SelfRegisteredWithAbstract),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.ConfigurationFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task Generic_SelfRegistered_NestedPolymorphicMissing_ReturnsBindingFailure()
    {
        const string json = """{"$type":"self","Id":1,"Nested":{"Amount":42}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<SelfRegisteredWithPolymorphic>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
            Assert.That(result.PromptTokens, Is.EqualTo(10));
            Assert.That(result.CompletionTokens, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task RuntimeType_SelfRegistered_NestedPolymorphicMissing_ReturnsBindingFailure()
    {
        const string json = """{"$type":"self","Id":1,"Nested":{"Amount":42}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(SelfRegisteredWithPolymorphic),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task Generic_ListOfEnvelopes_ValidFirstMissingSecond_ReturnsBindingFailure()
    {
        const string json = """[{"Order":{"$type":"concrete","Amount":10}},{"Order":{"Amount":20}}]""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<List<PolymorphicEnvelope>>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task RuntimeType_ListOfEnvelopes_ValidFirstMissingSecond_ReturnsBindingFailure()
    {
        const string json = """[{"Order":{"$type":"concrete","Amount":10}},{"Order":{"Amount":20}}]""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(List<PolymorphicEnvelope>),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task Generic_RecursiveEnvelope_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """{"Order":{"Amount":42},"Nested":null}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<RecursiveEnvelope>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task Generic_RecursiveEnvelope_NestedMissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """{"Order":{"$type":"concrete","Amount":10},"Nested":{"Order":{"Amount":20},"Nested":null}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<RecursiveEnvelope>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
        });
    }

    [Test]
    public async Task Generic_Dictionary_ValidFirstMissingSecond_ReturnsBindingFailure()
    {
        const string json = """{"key1":{"$type":"concrete","Amount":10},"key2":{"Amount":20}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<Dictionary<string, PolymorphicTarget>>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task RuntimeType_Dictionary_ValidFirstMissingSecond_ReturnsBindingFailure()
    {
        const string json = """{"key1":{"$type":"concrete","Amount":10},"key2":{"Amount":20}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(Dictionary<string, PolymorphicTarget>),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task Generic_Dictionary_AllValid_ReturnsSuccess()
    {
        const string json = """{"key1":{"$type":"concrete","Amount":10},"key2":{"$type":"concrete","Amount":20}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<Dictionary<string, PolymorphicTarget>>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(2));
            Assert.That(result.Value!["key1"], Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value["key1"].Amount, Is.EqualTo(10));
            Assert.That(result.Value["key2"], Is.InstanceOf<ConcreteOrder>());
            Assert.That(result.Value["key2"].Amount, Is.EqualTo(20));
        });
    }

    [Test]
    public async Task Generic_CaseInsensitive_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """{"order":{"Amount":42}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<PolymorphicEnvelope>(
            CreateRequest(),
            new StructuredOutputOptions
            {
                SerializerOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
            });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task Generic_CaseSensitive_LowercaseProperty_ReturnsSuccess()
    {
        const string json = """{"order":{"Amount":42}}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<PolymorphicEnvelope>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.Order, Is.Null);
        });
    }

    [Test]
    public async Task Generic_IEnumerableRoot_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """[{"Amount":42}]""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<IEnumerable<PolymorphicTarget>>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task RuntimeType_IEnumerableRoot_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """[{"Amount":42}]""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(IEnumerable<PolymorphicTarget>),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task Generic_EnumerableEnvelope_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """{"Items":[{"Amount":42}]}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<EnumerableEnvelope>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    }

    [Test]
    public async Task RuntimeType_EnumerableEnvelope_MissingDiscriminator_ReturnsBindingFailure()
    {
        const string json = """{"Items":[{"Amount":42}]}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync(
            CreateRequest(), typeof(EnumerableEnvelope),
            new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Attempts, Has.Count.EqualTo(1));
            Assert.That(result.Attempts[0].Outcome, Is.EqualTo(AttemptOutcome.BindingFailure));
            Assert.That(result.Diagnostics, Has.Count.GreaterThan(0));
        });
    #region ExtraParameters conflict detection

    [Test]
    public async Task Generic_ExtraParameters_WithResponseFormat_RejectsBeforeDispatch()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var extras = JsonDocument.Parse("""{"response_format":{"type":"json_object"},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("response_format"));
            Assert.That(result.ErrorMessage, Does.Contain("conflicts"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Generic_ExtraParameters_WithUnrelatedKeys_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var extras = JsonDocument.Parse("""{"temperature":0.5,"top_p":0.9}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Generic_ExtraParameters_Null_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);

        var result = await _executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task RuntimeType_ExtraParameters_WithResponseFormat_RejectsBeforeDispatch()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var extras = JsonDocument.Parse("""{"response_format":{"type":"text"}}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync(
            request, typeof(TestDto), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("response_format"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExplicitSchema_ExtraParameters_WithResponseFormat_RejectsBeforeDispatch()
    {
        ConfigureClientResponse("""{"value":42}""");
        var extras = JsonDocument.Parse("""{"response_format":{"type":"json_object"}}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);
        var explicitSchema = JsonNode.Parse("""{"type":"object"}""")!;

        var result = await _executor.ExecuteAsync(
            request, explicitSchema, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("response_format"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Generic_ExtraParameters_WithTextFormat_RejectsBeforeDispatch()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var extras = JsonDocument.Parse("""{"text":{"format":"json"},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("text.format"));
            Assert.That(result.ErrorMessage, Does.Contain("conflicts"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Generic_ExtraParameters_WithOutputConfigFormat_RejectsBeforeDispatch()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var extras = JsonDocument.Parse("""{"output_config":{"format":"json"},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("output_config.format"));
            Assert.That(result.ErrorMessage, Does.Contain("conflicts"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Generic_ExtraParameters_WithTextNoFormat_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var extras = JsonDocument.Parse("""{"text":{"type":"plain"},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "text without format key is unrelated and should not conflict");
    }

    [Test]
    public async Task Generic_ExtraParameters_WithOutputConfigNoFormat_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var extras = JsonDocument.Parse("""{"output_config":{"mode":"chat"},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "output_config without format key is unrelated and should not conflict");
    }

    [Test]
    public async Task RuntimeType_ExtraParameters_WithTextFormat_RejectsBeforeDispatch()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var extras = JsonDocument.Parse("""{"text":{"format":"json"}}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync(
            request, typeof(TestDto), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("text.format"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExplicitSchema_ExtraParameters_WithOutputConfigFormat_RejectsBeforeDispatch()
    {
        ConfigureClientResponse("""{"value":42}""");
        var extras = JsonDocument.Parse("""{"output_config":{"format":"json"}}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);
        var explicitSchema = JsonNode.Parse("""{"type":"object"}""")!;

        var result = await _executor.ExecuteAsync(
            request, explicitSchema, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("output_config.format"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    [TestCase("null")]
    [TestCase("[]")]
    [TestCase("\"plain\"")]
    [TestCase("42")]
    [TestCase("true")]
    public async Task Generic_ExtraParameters_WithTextNonObject_RejectsBeforeDispatch(string replacement)
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var extras = JsonDocument.Parse($$$"""{"text":{{{replacement}}},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("'text'"));
            Assert.That(result.ErrorMessage, Does.Contain("non-object"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [TestCase("null")]
    [TestCase("[]")]
    [TestCase("\"plain\"")]
    [TestCase("42")]
    [TestCase("true")]
    public async Task Generic_ExtraParameters_WithOutputConfigNonObject_RejectsBeforeDispatch(string replacement)
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var extras = JsonDocument.Parse($$$"""{"output_config":{{{replacement}}},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("'output_config'"));
            Assert.That(result.ErrorMessage, Does.Contain("non-object"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Generic_ExtraParameters_WithResponseFormat_PromptMode_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var promptPlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(promptPlan);
        var extras = JsonDocument.Parse("""{"response_format":{"type":"json_object"},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "Prompt mode should preserve caller extras including response_format");
    }

    [Test]
    public async Task Generic_ExtraParameters_WithTextFormat_PromptMode_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var promptPlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(promptPlan);
        var extras = JsonDocument.Parse("""{"text":{"format":"json"},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "Prompt mode should preserve caller extras including text.format");
    }

    [Test]
    public async Task Generic_ExtraParameters_WithOutputConfigFormat_PromptMode_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var promptPlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(promptPlan);
        var extras = JsonDocument.Parse("""{"output_config":{"format":"json"},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "Prompt mode should preserve caller extras including output_config.format");
    }

    [TestCase("null")]
    [TestCase("[]")]
    [TestCase("\"plain\"")]
    [TestCase("42")]
    [TestCase("true")]
    public async Task Generic_ExtraParameters_WithTextNonObject_PromptMode_Succeeds(string replacement)
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var promptPlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(promptPlan);
        var extras = JsonDocument.Parse($$$"""{"text":{{{replacement}}},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "Prompt mode should preserve caller extras even with non-object text");
    }

    [Test]
    public async Task Generic_ExtraParameters_WithResponseFormat_AutoSelectingPrompt_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var autoPromptPlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.Auto,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(autoPromptPlan);
        var extras = JsonDocument.Parse("""{"response_format":{"type":"text"},"temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "Auto selecting Prompt should preserve caller extras including response_format");
    }

    [Test]
    public async Task Generic_ExtraParameters_WithResponseFormat_StrictMode_StillRejects()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var extras = JsonDocument.Parse("""{"response_format":{"type":"json_object"}}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("response_format"));
        });
    }

    [Test]
    public async Task Generic_ExtraParameters_WithResponseFormat_JsonMode_StillRejects()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var jsonModePlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(jsonModePlan);
        var extras = JsonDocument.Parse("""{"response_format":{"type":"json_object"}}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("response_format"));
        });
    }

    #endregion

    #region Model binding validation

    [Test]
    public async Task Generic_ModelBinding_RequestModelMatchesDeclared_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-4o");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Generic_ModelBinding_RequestModelMismatch_Strict_RejectsWithZeroCalls()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-3.5-turbo");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("gpt-3.5-turbo"));
            Assert.That(result.ErrorMessage, Does.Contain("gpt-4o"));
            Assert.That(result.ErrorMessage, Does.Contain("does not match"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Generic_ModelBinding_ExtraParametersModelOverride_Mismatch_Strict_RejectsWithZeroCalls()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var extras = JsonDocument.Parse("""{"model":"gpt-3.5-turbo","temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("gpt-3.5-turbo"));
            Assert.That(result.ErrorMessage, Does.Contain("gpt-4o"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Generic_ModelBinding_ExtraParametersModelOverride_Matches_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var extras = JsonDocument.Parse("""{"model":"gpt-4o","temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Generic_ModelBinding_NullRequestModel_NullExtrasModel_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");

        var result = await executor.ExecuteAsync<TestDto>(
            CreateRequest(), new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "Null model means client default — assumed to match declared profile");
    }

    [Test]
    public async Task Generic_ModelBinding_NullDeclaredModel_NoBindingCheck_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "any-model-at-all");

        var result = await _executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "No declared model — backward compatible, no binding check");
    }

    [Test]
    public async Task Generic_ModelBinding_CaseInsensitive_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "GPT-4O");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "Model comparison should be case-insensitive");
    }

    [Test]
    public async Task Generic_ModelBinding_AutoSelectingStrict_ModelMismatch_FallsToJsonMode()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var autoPlanSelectingStrict = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Auto,
            EffectiveMode = SchemaEnforcement.Strict,
            ProviderEnforcesSchema = true,
            IsSupported = true
        };
        var jsonModePlan = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false,
            LibraryValidatesSchema = true,
            IsSupported = true
        };
        _planResolver.Resolve(SchemaEnforcement.Auto, Arg.Any<SchemaAdaptationResult>())
            .Returns(autoPlanSelectingStrict);
        _planResolver.Resolve(SchemaEnforcement.JsonMode, Arg.Any<SchemaAdaptationResult>())
            .Returns(jsonModePlan);
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-3.5-turbo");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.JsonMode));
        });
    }

    [Test]
    public async Task Generic_ModelBinding_AutoSelectingStrict_ModelMismatch_JsonModeUnavailable_FallsToPrompt()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var autoPlanSelectingStrict = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Auto,
            EffectiveMode = SchemaEnforcement.Strict,
            ProviderEnforcesSchema = true,
            IsSupported = true
        };
        var jsonModeRejected = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            IsSupported = false,
            RejectionReason = "No JSON feature"
        };
        var promptPlan = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false,
            LibraryValidatesSchema = true,
            IsSupported = true
        };
        _planResolver.Resolve(SchemaEnforcement.Auto, Arg.Any<SchemaAdaptationResult>())
            .Returns(autoPlanSelectingStrict);
        _planResolver.Resolve(SchemaEnforcement.JsonMode, Arg.Any<SchemaAdaptationResult>())
            .Returns(jsonModeRejected);
        _planResolver.Resolve(SchemaEnforcement.Prompt, Arg.Any<SchemaAdaptationResult>())
            .Returns(promptPlan);
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-3.5-turbo");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt));
        });
    }

    [Test]
    public async Task Generic_ModelBinding_AutoSelectingStrict_ModelMismatch_AllFallbacksFail_RejectsWithZeroCalls()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var autoPlanSelectingStrict = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Auto,
            EffectiveMode = SchemaEnforcement.Strict,
            ProviderEnforcesSchema = true,
            IsSupported = true
        };
        var jsonModeRejected = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            IsSupported = false,
            RejectionReason = "Pipeline keyword"
        };
        var promptRejected = new EnforcementPlan
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            IsSupported = false,
            RejectionReason = "Pipeline keyword"
        };
        _planResolver.Resolve(SchemaEnforcement.Auto, Arg.Any<SchemaAdaptationResult>())
            .Returns(autoPlanSelectingStrict);
        _planResolver.Resolve(SchemaEnforcement.JsonMode, Arg.Any<SchemaAdaptationResult>())
            .Returns(jsonModeRejected);
        _planResolver.Resolve(SchemaEnforcement.Prompt, Arg.Any<SchemaAdaptationResult>())
            .Returns(promptRejected);
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-3.5-turbo");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("no non-native fallback"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Generic_ModelBinding_PromptMode_ModelMismatch_NoBindingCheck_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var promptPlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.Prompt,
            EffectiveMode = SchemaEnforcement.Prompt,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(promptPlan);
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-3.5-turbo");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "Prompt mode does not claim native enforcement — model binding is irrelevant");
    }

    [Test]
    public async Task Generic_ModelBinding_JsonMode_ModelMismatch_NoBindingCheck_Succeeds()
    {
        const string json = """{"Name":"Alice"}""";
        ConfigureClientResponse(json);
        var jsonModePlan = SupportedPlan with
        {
            RequestedMode = SchemaEnforcement.JsonMode,
            EffectiveMode = SchemaEnforcement.JsonMode,
            ProviderEnforcesSchema = false
        };
        _planResolver.Resolve(Arg.Any<SchemaEnforcement>(), Arg.Any<SchemaAdaptationResult>())
            .Returns(jsonModePlan);
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-3.5-turbo");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.That(result.IsSuccess, Is.True,
            "JsonMode does not claim native enforcement — model binding is irrelevant");
    }

    [Test]
    public async Task RuntimeType_ModelBinding_Mismatch_Strict_RejectsWithZeroCalls()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-3.5-turbo");

        var result = await executor.ExecuteAsync(
            request, typeof(TestDto), new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("gpt-3.5-turbo"));
            Assert.That(result.ErrorMessage, Does.Contain("does not match"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExplicitSchema_ModelBinding_Mismatch_Strict_RejectsWithZeroCalls()
    {
        ConfigureClientResponse("""{"value":42}""");
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-3.5-turbo");
        var explicitSchema = JsonNode.Parse("""{"type":"object"}""")!;

        var result = await executor.ExecuteAsync(
            request, explicitSchema, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("gpt-3.5-turbo"));
            Assert.That(result.ErrorMessage, Does.Contain("does not match"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Generic_ModelBinding_ExtraParametersModelOverride_TakesPrecedenceOverRequestModel()
    {
        ConfigureClientResponse("""{"Name":"Alice"}""");
        var executor = CreateExecutorWithDeclaredModel("gpt-4o");
        var extras = JsonDocument.Parse("""{"model":"gpt-3.5-turbo"}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-4o",
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False,
                "ExtraParameters.model override takes precedence over request.Model");
            Assert.That(result.ErrorMessage, Does.Contain("gpt-3.5-turbo"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Helpers

    private static ChatCompletionRequest CreateRequest() =>
        new(Messages: [new LlmMessage(LlmRole.User, "Test prompt")]);

    private StructuredOutputAttemptExecutor CreateExecutorWithDeclaredModel(string declaredModel) =>
        new(_client, _generator, _adapter, _validator, _planResolver, declaredModel);

    private void ConfigureClientResponse(
        string content,
        bool isSuccess = true,
        string? refusal = null,
        string? incompleteReason = null,
        int promptTokens = 10,
        int completionTokens = 20)
    {
        var response = new ChatCompletionResponse(
            Content: content,
            Model: "test-model",
            PromptTokens: promptTokens,
            CompletionTokens: completionTokens,
            IsSuccess: isSuccess,
            Refusal: refusal,
            IncompleteReason: incompleteReason);

        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(response);

        _client.GetChatCompletionAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .Returns(response);
    }

    public sealed class TestDto
    {
        public string? Name { get; set; }
    }

    public sealed class StrictDto
    {
        public required string Name { get; init; }
    }

    public abstract class AbstractTarget
    {
        public string? Value { get; set; }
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

    #endregion
}
