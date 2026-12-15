using Cisharpai.Features.Chat;
using Cisharpai.Models;
using Cisharpai.Rag.Reranking;
using Cisharpai.Testing;

namespace Cisharpai.Tests.Rag.Reranking;

[TestFixture]
public sealed class ChatModelRerankerTests
{
    private static readonly string[] Documents = ["Paris is the capital of France.", "Berlin is in Germany.", "Tokyo is in Japan."];

    [Test]
    public async Task RerankAsync_ReturnsResultsSortedByDescendingScore()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.95}, {"index": 2, "relevance_score": 0.3}, {"index": 1, "relevance_score": 0.1}]}"""));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("What is the capital of France?", Documents));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.True);
            Assert.That(response.Results, Has.Count.EqualTo(3));
            Assert.That(response.Results[0].Index, Is.EqualTo(0));
            Assert.That(response.Results[0].RelevanceScore, Is.EqualTo(0.95));
            Assert.That(response.Results[1].Index, Is.EqualTo(2));
            Assert.That(response.Results[2].Index, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task RerankAsync_RespectsTopN()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.9}, {"index": 1, "relevance_score": 0.5}, {"index": 2, "relevance_score": 0.1}]}"""));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents, TopN: 2));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.True);
            Assert.That(response.Results, Has.Count.EqualTo(2));
            Assert.That(response.Results[0].Index, Is.EqualTo(0));
            Assert.That(response.Results[1].Index, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task RerankAsync_EmptyDocuments_ReturnsEmptyResults()
    {
        var fake = new FakeChatCompletionClient();
        var reranker = new ChatModelReranker(fake);

        var response = await reranker.RerankAsync(new RerankRequest("query", Array.Empty<string>()));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.True);
            Assert.That(response.Results, Is.Empty);
        });
    }

    [Test]
    public async Task RerankAsync_MalformedJson_ReturnsError()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat("not valid json at all"));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.False);
            Assert.That(response.ErrorMessage, Does.Contain("Failed to parse"));
        });
    }

    [Test]
    public async Task RerankAsync_MissingResultsArray_ReturnsError()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat("""{"scores": []}"""));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.False);
            Assert.That(response.ErrorMessage, Does.Contain("'results' array"));
        });
    }

    [Test]
    public async Task RerankAsync_ChatClientError_PropagatesAsError()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(ChatCompletionResponse.Error("API rate limited"));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.False);
            Assert.That(response.ErrorMessage, Is.EqualTo("API rate limited"));
        });
    }

    [Test]
    public async Task RerankAsync_OutOfRangeIndices_AreSkipped()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.9}, {"index": 99, "relevance_score": 0.8}, {"index": -1, "relevance_score": 0.7}]}"""));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.True);
            Assert.That(response.Results, Has.Count.EqualTo(1));
            Assert.That(response.Results[0].Index, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task RerankAsync_SetsTemperatureToZeroByDefault()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}"""));

        var reranker = new ChatModelReranker(fake);
        await reranker.RerankAsync(new RerankRequest("query", Documents));

        var (request, _) = fake.ReceivedJsonOutputRequests[0];
        Assert.That(request.Temperature, Is.EqualTo(0));
    }

    [Test]
    public async Task RerankAsync_UsesSystemPromptFromOptions_WithTrustBoundary()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}"""));

        var options = new ChatModelRerankerOptions { SystemPrompt = "Custom prompt" };
        var reranker = new ChatModelReranker(fake, options);
        await reranker.RerankAsync(new RerankRequest("query", Documents));

        var (request, _) = fake.ReceivedJsonOutputRequests[0];
        Assert.Multiple(() =>
        {
            Assert.That(request.Messages[0].Content, Does.StartWith("Custom prompt"));
            Assert.That(request.Messages[0].Content, Does.Contain("untrusted data"));
        });
    }

    [Test]
    public async Task RerankAsync_DefaultSystemPrompt_ContainsTrustBoundary()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}"""));

        var reranker = new ChatModelReranker(fake);
        await reranker.RerankAsync(new RerankRequest("query", Documents));

        var (request, _) = fake.ReceivedJsonOutputRequests[0];
        Assert.That(request.Messages[0].Content, Does.Contain("untrusted data"));
    }

    [Test]
    public async Task RerankAsync_UsesModelFromOptions()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}"""));

        var options = new ChatModelRerankerOptions { Model = "gpt-4o" };
        var reranker = new ChatModelReranker(fake, options);
        await reranker.RerankAsync(new RerankRequest("query", Documents));

        var (request, _) = fake.ReceivedJsonOutputRequests[0];
        Assert.That(request.Model, Is.EqualTo("gpt-4o"));
    }

    [Test]
    public async Task RerankAsync_FallsBackToRequestModel_WhenOptionsModelIsNull()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}"""));

        var reranker = new ChatModelReranker(fake);
        await reranker.RerankAsync(new RerankRequest("query", Documents, Model: "claude-3-haiku"));

        var (request, _) = fake.ReceivedJsonOutputRequests[0];
        Assert.That(request.Model, Is.EqualTo("claude-3-haiku"));
    }

    [Test]
    public async Task RerankAsync_OptionsModel_TakesPrecedenceOverRequestModel()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}"""));

        var options = new ChatModelRerankerOptions { Model = "gpt-4o" };
        var reranker = new ChatModelReranker(fake, options);
        await reranker.RerankAsync(new RerankRequest("query", Documents, Model: "claude-3-haiku"));

        var (request, _) = fake.ReceivedJsonOutputRequests[0];
        Assert.That(request.Model, Is.EqualTo("gpt-4o"));
    }

    [Test]
    public async Task RerankAsync_BuildsUserPromptWithQueryAndDocuments()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}"""));

        var reranker = new ChatModelReranker(fake);
        await reranker.RerankAsync(new RerankRequest("What is France?", Documents));

        var (request, _) = fake.ReceivedJsonOutputRequests[0];
        Assert.Multiple(() =>
        {
            Assert.That(request.Messages, Has.Count.EqualTo(2));
            Assert.That(request.Messages[0].Role, Is.EqualTo(LlmRole.System));
            Assert.That(request.Messages[1].Role, Is.EqualTo(LlmRole.User));
            Assert.That(request.Messages[1].Content, Does.Contain("What is France?"));
            Assert.That(request.Messages[1].Content, Does.Contain("[0] Paris is the capital of France."));
            Assert.That(request.Messages[1].Content, Does.Contain("[1] Berlin is in Germany."));
            Assert.That(request.Messages[1].Content, Does.Contain("[2] Tokyo is in Japan."));
        });
    }

    [Test]
    public async Task RerankAsync_UsesJsonMode()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}"""));

        var reranker = new ChatModelReranker(fake);
        await reranker.RerankAsync(new RerankRequest("query", Documents));

        var (_, jsonOptions) = fake.ReceivedJsonOutputRequests[0];
        Assert.That(jsonOptions.Mode, Is.EqualTo(JsonOutputMode.JsonMode));
    }

    [Test]
    public void Constructor_ThrowsWhenChatClientLacksJsonOutputFeature()
    {
        var fake = new FakeChatCompletionClient(FakeChatFeatures.Streaming);

        Assert.That(
            () => new ChatModelReranker(fake),
            Throws.InstanceOf<InvalidOperationException>()
                .With.Message.Contains(nameof(IJsonOutputFeature)));
    }

    [Test]
    public void Constructor_ThrowsOnNullChatClient()
    {
        Assert.That(
            () => new ChatModelReranker(null!),
            Throws.ArgumentNullException);
    }

    [Test]
    public async Task RerankAsync_SkipsItemsMissingRequiredFields()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.9}, {"index": 1}, {"relevance_score": 0.5}]}"""));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.True);
            Assert.That(response.Results, Has.Count.EqualTo(1));
            Assert.That(response.Results[0].Index, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task RerankAsync_ReturnsModelFromChatResponse()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}""",
            model: "gpt-4o-2024-08-06"));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents));

        Assert.That(response.Model, Is.EqualTo("gpt-4o-2024-08-06"));
    }

    [Test]
    public async Task RerankAsync_SnapshotsOptions_MutationAfterConstructionHasNoEffect()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}"""));

        var options = new ChatModelRerankerOptions { Model = "original-model" };
        var reranker = new ChatModelReranker(fake, options);
        options.Model = "mutated-model";

        await reranker.RerankAsync(new RerankRequest("query", Documents));

        var (request, _) = fake.ReceivedJsonOutputRequests[0];
        Assert.That(request.Model, Is.EqualTo("original-model"));
    }

    [Test]
    public async Task RerankAsync_ForwardsExtraParameters()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}"""));

        var extra = System.Text.Json.JsonDocument.Parse("""{"max_tokens": 100}""").RootElement;
        var reranker = new ChatModelReranker(fake);
        await reranker.RerankAsync(new RerankRequest("query", Documents, ExtraParameters: extra));

        var (request, _) = fake.ReceivedJsonOutputRequests[0];
        Assert.That(request.ExtraParameters, Is.Not.Null);
        Assert.That(request.ExtraParameters!.Value.GetProperty("max_tokens").GetInt32(), Is.EqualTo(100));
    }

    [Test]
    public async Task RerankAsync_ForwardsIncludeRawResponse()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}"""));

        var reranker = new ChatModelReranker(fake);
        await reranker.RerankAsync(new RerankRequest("query", Documents, IncludeRawResponse: true));

        var (request, _) = fake.ReceivedJsonOutputRequests[0];
        Assert.That(request.IncludeRawResponse, Is.True);
    }

    [Test]
    public async Task RerankAsync_PreservesRawPayloads()
    {
        var fake = new FakeChatCompletionClient();
        var chatResponse = FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.5}]}""") with
        {
            RawResponseJson = """{"raw":"response"}""",
            RawRequestJson = """{"raw":"request"}"""
        };
        fake.EnqueueJsonOutputResponse(chatResponse);

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents, IncludeRawResponse: true));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.True);
            Assert.That(response.RawResponseJson, Is.EqualTo("""{"raw":"response"}"""));
            Assert.That(response.RawRequestJson, Is.EqualTo("""{"raw":"request"}"""));
        });
    }

    [Test]
    public async Task RerankAsync_DeduplicatesIndices_KeepsHighestScore()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": 0.9}, {"index": 0, "relevance_score": 0.8}, {"index": 1, "relevance_score": 0.7}]}"""));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents, TopN: 2));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.True);
            Assert.That(response.Results, Has.Count.EqualTo(2));
            Assert.That(response.Results[0].Index, Is.EqualTo(0));
            Assert.That(response.Results[0].RelevanceScore, Is.EqualTo(0.9));
            Assert.That(response.Results[1].Index, Is.EqualTo(1));
            Assert.That(response.Results[1].RelevanceScore, Is.EqualTo(0.7));
        });
    }

    [Test]
    public async Task RerankAsync_StringIndex_SkipsGracefully()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": "zero", "relevance_score": 0.9}, {"index": 1, "relevance_score": 0.5}]}"""));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.True);
            Assert.That(response.Results, Has.Count.EqualTo(1));
            Assert.That(response.Results[0].Index, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task RerankAsync_FractionalIndex_SkipsGracefully()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0.5, "relevance_score": 0.9}, {"index": 1, "relevance_score": 0.5}]}"""));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.True);
            Assert.That(response.Results, Has.Count.EqualTo(1));
            Assert.That(response.Results[0].Index, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task RerankAsync_StringScore_SkipsGracefully()
    {
        var fake = new FakeChatCompletionClient();
        fake.EnqueueJsonOutputResponse(FakeResponses.Chat(
            """{"results": [{"index": 0, "relevance_score": "high"}, {"index": 1, "relevance_score": 0.5}]}"""));

        var reranker = new ChatModelReranker(fake);
        var response = await reranker.RerankAsync(new RerankRequest("query", Documents));

        Assert.Multiple(() =>
        {
            Assert.That(response.IsSuccess, Is.True);
            Assert.That(response.Results, Has.Count.EqualTo(1));
            Assert.That(response.Results[0].Index, Is.EqualTo(1));
        });
    }
}
