using System.Text;
using Cisharpai.OpenAi;
using Cisharpai.OpenAi.Models;
using Cisharpai.Rag;
using Cisharpai.Rag.OpenAi;
using Microsoft.Extensions.DependencyInjection;

namespace Cisharpai.Integration.Tests.Rag;

/// <summary>
/// Vector store lifecycle plus <c>file_search</c> retrieval through <see cref="IHostedRetrievalFeature"/>.
/// Creates a short-lived store and deletes it (and the uploaded file) in teardown.
/// </summary>
public sealed class OpenAiHostedRetrievalIntegrationTests
{
    private const string FileText =
        "The Zorblax-7 widget is manufactured exclusively in Reykjavik, Iceland. " +
        "Each Zorblax-7 weighs exactly 412 grams and ships in a blue box.";

    private ServiceProvider _provider = null!;
    private OpenAiVectorStoreClient _storeClient = null!;
    private string? _storeId;
    private string? _fileId;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var apiKey = RagIntegrationClients.GetOpenAiApiKey();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOpenAiClient(options =>
        {
            options.ApiKey = apiKey;
            options.DefaultModel = RagIntegrationClients.ChatModel;
        });
        services.AddOpenAiVectorStoreClient(options => { options.ApiKey = apiKey; });
        services.AddOpenAiHostedRetrieval(options =>
        {
            options.ApiKey = apiKey;
            options.DefaultModel = RagIntegrationClients.ChatModel;
        });
        _provider = services.BuildServiceProvider();
        _storeClient = _provider.GetRequiredService<OpenAiVectorStoreClient>();

        var store = await _storeClient.CreateStoreAsync(new OpenAiVectorStoreCreateRequest
        {
            Name = $"cisharpai-it-{Guid.NewGuid():N}",
            ExpiresAfter = new OpenAiExpiresAfter { Days = 1 },
        });
        Assert.That(store.IsSuccess, Is.True, store.ErrorMessage);
        _storeId = store.Value!.Id;

        await using var content = new MemoryStream(Encoding.UTF8.GetBytes(FileText));
        var upload = await _storeClient.UploadFileAsync(content, "zorblax.txt");
        Assert.That(upload.IsSuccess, Is.True, upload.ErrorMessage);
        _fileId = upload.Value!.Id;

        var added = await _storeClient.AddFileToStoreAsync(_storeId, _fileId);
        Assert.That(added.IsSuccess, Is.True, added.ErrorMessage);

        var processed = await _storeClient.PollFileUntilProcessedAsync(_storeId, _fileId, TimeSpan.FromMinutes(2));
        Assert.That(processed.IsSuccess, Is.True, processed.ErrorMessage);
        Assert.That(processed.Value!.Status, Is.EqualTo("completed"));
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        if (_storeId is not null)
            await _storeClient.DeleteStoreAsync(_storeId);
        if (_fileId is not null)
            await _storeClient.DeleteFileAsync(_fileId);
        await _provider.DisposeAsync();
    }

    [Test]
    public void Feature_IsDiscoverableOnTheChatClient()
    {
        var chatClient = _provider.GetRequiredService<OpenAiChatCompletionClient>();

        Assert.That(chatClient.Features.Get<IHostedRetrievalFeature>(), Is.Not.Null);
    }

    [Test]
    public async Task ForStore_RetrieveAsync_ReturnsPassageFromUploadedFile()
    {
        var retriever = _provider.GetRequiredService<IHostedRetrievalFeature>().ForStore(_storeId!);

        var results = await retriever.RetrieveAsync(
            "Where is the Zorblax-7 manufactured?", new RetrievalOptions { TopK = 3 });

        Assert.That(results, Is.Not.Empty);
        Assert.That(results[0].Chunk.Text, Does.Contain("Reykjavik"));
        Assert.That(results.Select(r => r.Score), Is.Ordered.Descending);
    }

    [Test]
    public async Task ListFilesInStore_ContainsUploadedFile()
    {
        var files = await _storeClient.ListFilesInStoreAsync(_storeId!);

        Assert.That(files.IsSuccess, Is.True, files.ErrorMessage);
        Assert.That(files.Value!.Data.Select(f => f.Id), Does.Contain(_fileId));
    }
}
