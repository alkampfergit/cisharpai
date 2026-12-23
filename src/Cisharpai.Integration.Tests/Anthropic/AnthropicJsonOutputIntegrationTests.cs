using System.Text.Json;
using Cisharpai.Features.Chat;
using Cisharpai.Models;
using Cisharpai.Anthropic;
using Microsoft.Extensions.DependencyInjection;

namespace Cisharpai.Integration.Tests.Anthropic;

public sealed class AnthropicJsonOutputIntegrationTests
{
    [OneTimeSetUp]
    public void LoadEnvironment()
    {
        DotEnv.Load();
    }

    private static IChatCompletionClient CreateClient()
    {
        var apiKey = Environment.GetEnvironmentVariable(DotEnv.AnthropicTestApiKey);
        Assert.That(apiKey, Is.Not.Null.And.Not.Empty,
            $"Environment variable {DotEnv.AnthropicTestApiKey} must be set.");

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAnthropicClient(options => { options.ApiKey = apiKey!; });

        var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IChatCompletionClient>();
    }

    // --- Feature Discovery ---

    [Test]
    [Category("JsonOutput")]
    public void FeatureDiscovery_JsonOutputFeature_Available()
    {
        var client = CreateClient();

        var feature = client.Features.Get<IJsonOutputFeature>();

        Assert.That(feature, Is.Not.Null);
    }

    // --- JSON Mode ---

    [Test]
    [Category("JsonOutput")]
    public async Task JsonMode_ReturnsValidJson()
    {
        var client = CreateClient();
        var jsonFeature = client.Features.Get<IJsonOutputFeature>()!;

        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "List 3 colors with hex codes")],
            Model: "claude-haiku-4-5-20251001",
            Temperature: 0,
            MaxTokens: 500);

        var options = new JsonOutputOptions(Mode: JsonOutputMode.JsonMode);

        var response = await jsonFeature.GetChatCompletionWithJsonOutputAsync(request, options);

        Assert.That(response.IsSuccess, Is.True, $"Request failed: {response.ErrorMessage}");
        Assert.That(response.Content, Is.Not.Null.And.Not.Empty);

        // Verify content is valid JSON
        Assert.DoesNotThrow(() => JsonDocument.Parse(response.Content),
            $"Content is not valid JSON: {response.Content}");
        Assert.That(response.PromptTokens, Is.GreaterThan(0));
        Assert.That(response.CompletionTokens, Is.GreaterThan(0));
    }

    // --- Structured Outputs ---

    [Test]
    [Category("126")]
    [Category("StructuredOutput")]
    public async Task StructuredOutputs_SimpleSchema_MatchesSchema()
    {
        var client = CreateClient();
        var jsonFeature = client.Features.Get<IJsonOutputFeature>()!;

        const string schema = """
            {
                "type": "object",
                "properties": {
                    "name": { "type": "string" },
                    "age": { "type": "integer" }
                },
                "required": ["name", "age"],
                "additionalProperties": false
            }
            """;

        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Generate a fictional person with a name and age")],
            Model: "claude-haiku-4-5-20251001",
            Temperature: 0,
            MaxTokens: 500);

        var options = new JsonOutputOptions(
            Mode: JsonOutputMode.JsonSchema,
            SchemaName: "person",
            SchemaDescription: "A person with name and age",
            JsonSchema: schema);

        var response = await jsonFeature.GetChatCompletionWithJsonOutputAsync(request, options);

        Assert.That(response.IsSuccess, Is.True, $"Request failed: {response.ErrorMessage}");
        Assert.That(response.Refusal, Is.Null);
        Assert.That(response.Content, Is.Not.Null.And.Not.Empty);

        // Parse and verify schema compliance
        var doc = JsonDocument.Parse(response.Content);
        Assert.That(doc.RootElement.TryGetProperty("name", out var name), Is.True);
        Assert.That(name.GetString(), Is.Not.Null.And.Not.Empty);
        Assert.That(doc.RootElement.TryGetProperty("age", out var age), Is.True);
        Assert.That(age.ValueKind, Is.EqualTo(JsonValueKind.Number));
    }

    [Test]
    [Category("126")]
    [Category("StructuredOutput")]
    public async Task StructuredOutputs_ComplexSchema_ReturnsValidOutput()
    {
        var client = CreateClient();
        var jsonFeature = client.Features.Get<IJsonOutputFeature>()!;

        const string schema = """
            {
                "type": "object",
                "properties": {
                    "colors": {
                        "type": "array",
                        "items": {
                            "type": "object",
                            "properties": {
                                "name": { "type": "string" },
                                "hex": { "type": "string" }
                            },
                            "required": ["name", "hex"],
                            "additionalProperties": false
                        }
                    }
                },
                "required": ["colors"],
                "additionalProperties": false
            }
            """;

        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "List 3 colors with their hex codes")],
            Model: "claude-haiku-4-5-20251001",
            Temperature: 0,
            MaxTokens: 500);

        var options = new JsonOutputOptions(
            Mode: JsonOutputMode.JsonSchema,
            SchemaName: "color_list",
            SchemaDescription: "A list of colors with hex codes",
            JsonSchema: schema);

        var response = await jsonFeature.GetChatCompletionWithJsonOutputAsync(request, options);

        Assert.That(response.IsSuccess, Is.True, $"Request failed: {response.ErrorMessage}");
        Assert.That(response.Content, Is.Not.Null.And.Not.Empty);

        var doc = JsonDocument.Parse(response.Content);
        Assert.That(doc.RootElement.TryGetProperty("colors", out var colors), Is.True);
        Assert.That(colors.ValueKind, Is.EqualTo(JsonValueKind.Array));
        Assert.That(colors.GetArrayLength(), Is.EqualTo(3));

        foreach (var color in colors.EnumerateArray())
        {
            Assert.That(color.TryGetProperty("name", out _), Is.True);
            Assert.That(color.TryGetProperty("hex", out _), Is.True);
        }
    }

    [Test]
    [Category("126")]
    [Category("StructuredOutput")]
    public async Task StructuredOutputs_NestedSchemaWithEnum_MatchesSchema()
    {
        var client = CreateClient();
        var jsonFeature = client.Features.Get<IJsonOutputFeature>()!;

        const string schema = """
            {
                "type": "object",
                "properties": {
                    "city": { "type": "string" },
                    "country": { "type": "string" },
                    "climate": {
                        "type": "string",
                        "enum": ["tropical", "arid", "temperate", "continental", "polar"]
                    },
                    "landmarks": {
                        "type": "array",
                        "items": {
                            "type": "object",
                            "properties": {
                                "name": { "type": "string" },
                                "type": {
                                    "type": "string",
                                    "enum": ["natural", "cultural", "historical"]
                                }
                            },
                            "required": ["name", "type"],
                            "additionalProperties": false
                        }
                    }
                },
                "required": ["city", "country", "climate", "landmarks"],
                "additionalProperties": false
            }
            """;

        var request = new ChatCompletionRequest(
            Messages: [new LlmMessage(LlmRole.User, "Describe Paris with 2 landmarks")],
            Model: "claude-haiku-4-5-20251001",
            Temperature: 0,
            MaxTokens: 500);

        var options = new JsonOutputOptions(
            Mode: JsonOutputMode.JsonSchema,
            SchemaName: "city_info",
            SchemaDescription: "City information with climate and landmarks",
            JsonSchema: schema);

        var response = await jsonFeature.GetChatCompletionWithJsonOutputAsync(request, options);

        Assert.That(response.IsSuccess, Is.True, $"Request failed: {response.ErrorMessage}");
        Assert.That(response.Content, Is.Not.Null.And.Not.Empty);

        var doc = JsonDocument.Parse(response.Content);
        Assert.That(doc.RootElement.TryGetProperty("city", out var city), Is.True);
        Assert.That(city.GetString(), Is.Not.Null.And.Not.Empty);
        Assert.That(doc.RootElement.TryGetProperty("country", out _), Is.True);

        Assert.That(doc.RootElement.TryGetProperty("climate", out var climate), Is.True);
        var validClimates = new[] { "tropical", "arid", "temperate", "continental", "polar" };
        Assert.That(validClimates, Does.Contain(climate.GetString()));

        Assert.That(doc.RootElement.TryGetProperty("landmarks", out var landmarks), Is.True);
        Assert.That(landmarks.ValueKind, Is.EqualTo(JsonValueKind.Array));
        Assert.That(landmarks.GetArrayLength(), Is.GreaterThanOrEqualTo(1));

        var validTypes = new[] { "natural", "cultural", "historical" };
        foreach (var landmark in landmarks.EnumerateArray())
        {
            Assert.That(landmark.TryGetProperty("name", out _), Is.True);
            Assert.That(landmark.TryGetProperty("type", out var landmarkType), Is.True);
            Assert.That(validTypes, Does.Contain(landmarkType.GetString()));
        }
    }
}
