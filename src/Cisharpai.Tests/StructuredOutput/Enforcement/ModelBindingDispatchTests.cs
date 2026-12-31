using System.Text.Json;
using System.Text.Json.Nodes;
using Cisharpai.Features.Chat;
using Cisharpai.Models;
using Cisharpai.StructuredOutput.Adaptation;
using Cisharpai.StructuredOutput.Attempts;
using Cisharpai.StructuredOutput.Contracts;
using Cisharpai.StructuredOutput.Enforcement;
using NSubstitute;

namespace Cisharpai.Tests.StructuredOutput.Enforcement;

[TestFixture]
public class ModelBindingDispatchTests
{
    private static readonly JsonNode TestSchema =
        JsonNode.Parse("""{"type":"object","properties":{"Name":{"type":"string"}}}""")!;

    private IChatCompletionClient _client = null!;
    private IJsonOutputFeature _jsonOutputFeature = null!;
    private ISchemaGenerator _generator = null!;
    private ISchemaAdapter _adapter = null!;
    private IOutputValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _client = Substitute.For<IChatCompletionClient>();
        _jsonOutputFeature = Substitute.For<IJsonOutputFeature>();
        _client.Features.Get<IJsonOutputFeature>().Returns(_jsonOutputFeature);

        _generator = Substitute.For<ISchemaGenerator>();
        _adapter = Substitute.For<ISchemaAdapter>();
        _validator = Substitute.For<IOutputValidator>();

        _generator.GenerateSchema(Arg.Any<Type>(), Arg.Any<JsonSerializerOptions?>())
            .Returns(TestSchema);
        _adapter.Adapt(Arg.Any<JsonNode>(), Arg.Any<EnforcementPlan>())
            .Returns(new SchemaAdaptationResult
            {
                AdaptedSchema = TestSchema,
                IsCompatible = true
            });
        _validator.Validate(Arg.Any<JsonElement>(), Arg.Any<JsonNode>())
            .Returns([]);

        var response = new ChatCompletionResponse(
            Content: """{"Name":"Alice"}""",
            Model: "test-model",
            PromptTokens: 10,
            CompletionTokens: 20,
            IsSuccess: true);
        _jsonOutputFeature.GetChatCompletionWithJsonOutputAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
                Arg.Any<CancellationToken>())
            .Returns(response);
        _client.GetChatCompletionAsync(
                Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>())
            .Returns(response);
    }

    private StructuredOutputAttemptExecutor CreateExecutor(IEnforcementPlanResolver resolver)
    {
        return new StructuredOutputAttemptExecutor(
            _client, _generator, _adapter, _validator, resolver);
    }

    #region Strict-only Auto + mismatch → zero calls

    [Test]
    public async Task Auto_StrictOnlyPermitted_ModelMismatch_ZeroCalls()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var permitted = new HashSet<SchemaEnforcement> { SchemaEnforcement.Strict };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature, permitted);
        var executor = CreateExecutor(resolver);
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-3.5-turbo");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Auto));
            Assert.That(result.ErrorMessage, Does.Contain("No permitted enforcement path"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Strict + Prompt allowed + mismatch → Prompt even with JSON available

    [Test]
    public async Task Auto_StrictAndPromptPermitted_ModelMismatch_DispatchesPrompt()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var permitted = new HashSet<SchemaEnforcement>
        {
            SchemaEnforcement.Strict,
            SchemaEnforcement.Prompt
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature, permitted);
        var executor = CreateExecutor(resolver);
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-3.5-turbo");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt),
                "Strict excluded by model mismatch, JsonMode not permitted → Prompt even though JSON feature is available");
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.Received(1).GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Matching target → Strict

    [Test]
    public async Task Auto_MatchingTarget_DispatchesStrict()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-4o");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
        });
        await _jsonOutputFeature.Received(1).GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    #endregion

    #region Late model override (ExtraParameters.model) → same permission rules

    [Test]
    public async Task Auto_LateModelOverride_Mismatch_StrictOnlyPermitted_ZeroCalls()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var permitted = new HashSet<SchemaEnforcement> { SchemaEnforcement.Strict };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature, permitted);
        var executor = CreateExecutor(resolver);
        var extras = JsonDocument.Parse("""{"model":"gpt-3.5-turbo","temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-4o",
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False,
                "ExtraParameters.model override takes precedence — mismatch with Strict-only → reject");
            Assert.That(result.ErrorMessage, Does.Contain("No permitted enforcement path"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Auto_LateModelOverride_Match_DispatchesStrict()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var extras = JsonDocument.Parse("""{"model":"gpt-4o","temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
        });
        await _jsonOutputFeature.Received(1).GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Strict_LateModelOverride_Mismatch_RejectsWithZeroCalls()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var extras = JsonDocument.Parse("""{"model":"gpt-3.5-turbo"}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-4o",
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Strict });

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
    public async Task Auto_StrictAndPromptPermitted_LateModelOverride_Mismatch_DispatchesPrompt()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var permitted = new HashSet<SchemaEnforcement>
        {
            SchemaEnforcement.Strict,
            SchemaEnforcement.Prompt
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature, permitted);
        var executor = CreateExecutor(resolver);
        var extras = JsonDocument.Parse("""{"model":"gpt-3.5-turbo"}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt),
                "Late override causes mismatch; Strict excluded, JsonMode not permitted → Prompt");
        });
        await _client.Received(1).GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region Default target handling

    [Test]
    public async Task Auto_NullEffectiveTarget_DeclaredModel_DispatchesStrict()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")]);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict),
                "Null effective target = client default, assumed to match the declared profile model");
        });
    }

    [Test]
    public async Task Strict_NullDeclaredModel_ExplicitRequestModel_ZeroCalls()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = null
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "any-model-at-all");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Strict });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("no declared model identifier"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Auto_NullDeclaredModel_ExplicitRequestModel_StrictOnly_ZeroCalls()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = null
        };
        var permitted = new HashSet<SchemaEnforcement> { SchemaEnforcement.Strict };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature, permitted);
        var executor = CreateExecutor(resolver);
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "any-model-at-all");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("No permitted enforcement path"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Auto_NullDeclaredModel_StrictAndPromptPermitted_ExplicitTarget_DispatchesPrompt()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = null
        };
        var permitted = new HashSet<SchemaEnforcement>
        {
            SchemaEnforcement.Strict,
            SchemaEnforcement.Prompt
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature, permitted);
        var executor = CreateExecutor(resolver);
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "any-model-at-all");

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Prompt),
                "Strict excluded — no declared model for explicit override; Prompt fallback with local validation");
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.Received(1).GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Strict_NullDeclaredModel_ExtraParametersModel_ZeroCalls()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = null
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var extras = JsonDocument.Parse("""{"model":"overridden-model","temperature":0.5}""")
            .RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Strict });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False,
                "ExtraParameters.model override with no declared model — cannot verify strict support");
            Assert.That(result.ErrorMessage, Does.Contain("no declared model identifier"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Auto_NullDeclaredModel_NullTarget_DispatchesStrict()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = null
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")]);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict),
                "No model override — configured default assumed to match, Strict is selected");
        });
        await _jsonOutputFeature.Received(1).GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    #endregion

    #region Invalid model override — non-string ExtraParameters.model

    [TestCase("""{"model":null}""", "Null")]
    [TestCase("""{"model":42}""", "Number")]
    [TestCase("""{"model":{"id":"gpt-4o"}}""", "Object")]
    [TestCase("""{"model":["gpt-4o"]}""", "Array")]
    [TestCase("""{"model":true}""", "Boolean")]
    public async Task Strict_NonStringModelOverride_ZeroCalls(string json, string _)
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var extras = JsonDocument.Parse(json).RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-4o",
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Strict });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("ExtraParameters.model"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Auto_NonStringModelOverride_StrictOnly_ZeroCalls()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var permitted = new HashSet<SchemaEnforcement> { SchemaEnforcement.Strict };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature, permitted);
        var executor = CreateExecutor(resolver);
        var extras = JsonDocument.Parse("""{"model":null}""").RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-4o",
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("ExtraParameters.model"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Strict_BlankStringModelOverride_ZeroCalls()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var extras = JsonDocument.Parse("""{"model":""}""").RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-4o",
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Strict });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorMessage, Does.Contain("blank string"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Strict_NonStringModelOverride_RejectsEvenWhenRequestModelMatchesProfile()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var extras = JsonDocument.Parse("""{"model":42,"temperature":0.5}""").RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            Model: "gpt-4o",
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Strict });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False,
                "request.Model matches profile but ExtraParameters.model is a number — JsonDeepMerge would replace the wire model");
            Assert.That(result.ErrorMessage, Does.Contain("ExtraParameters.model"));
        });
        await _jsonOutputFeature.DidNotReceive().GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
        await _client.DidNotReceive().GetChatCompletionAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Strict_ValidStringModelOverride_MatchingProfile_DispatchesStrict()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var extras = JsonDocument.Parse("""{"model":"gpt-4o","temperature":0.5}""").RootElement;
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")],
            ExtraParameters: extras);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Strict });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict));
        });
        await _jsonOutputFeature.Received(1).GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Auto_NullTarget_NoModelOverride_DispatchesStrict()
    {
        var profile = new SchemaCapabilityProfile
        {
            SupportsNativeStrict = true,
            DeclaredModelIdentifier = "gpt-4o"
        };
        var resolver = new EnforcementPlanResolver(profile, _jsonOutputFeature);
        var executor = CreateExecutor(resolver);
        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Test")]);

        var result = await executor.ExecuteAsync<TestDto>(
            request, new StructuredOutputOptions { Enforcement = SchemaEnforcement.Auto });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.EffectiveMode, Is.EqualTo(SchemaEnforcement.Strict),
                "No model override and no request.Model — configured default assumed to match");
        });
        await _jsonOutputFeature.Received(1).GetChatCompletionWithJsonOutputAsync(
            Arg.Any<ChatCompletionRequest>(), Arg.Any<JsonOutputOptions>(),
            Arg.Any<CancellationToken>());
    }

    #endregion

    public sealed class TestDto
    {
        public string? Name { get; set; }
    }
}
