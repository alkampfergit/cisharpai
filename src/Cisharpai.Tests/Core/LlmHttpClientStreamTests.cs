using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Cisharpai.Tests.Core;

public sealed class LlmHttpClientStreamTests
{
    private static HttpResponseMessage CreateSseResponse(string sseContent, HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        var bytes = Encoding.UTF8.GetBytes(sseContent);
        var stream = new MemoryStream(bytes);
        return new HttpResponseMessage(statusCode)
        {
            Content = new StreamContent(stream)
        };
    }

    [Test]
    public async Task Yields_Content_From_Data_Lines()
    {
        const string sseContent = """
            data: {"content":"Hello"}

            data: {"content":" world"}

            data: [DONE]
            """;

        var handler = new MockHttpMessageHandler((_, _) =>
            Task.FromResult(CreateSseResponse(sseContent)));

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://test.com") };
        var client = new LlmHttpClient(httpClient);

        var results = new List<string>();
        await foreach (var chunk in client.PostStreamAsync<object>("api/test", new { }))
        {
            results.Add(chunk);
        }

        Assert.Multiple(() =>
        {
            Assert.That(results, Has.Count.EqualTo(2));
            Assert.That(results[0], Is.EqualTo("{\"content\":\"Hello\"}"));
            Assert.That(results[1], Is.EqualTo("{\"content\":\" world\"}"));
        });
    }

    [Test]
    public async Task Stops_On_Done_Signal()
    {
        const string sseContent = """
            data: {"content":"first"}

            data: [DONE]

            data: {"content":"should not appear"}
            """;

        var handler = new MockHttpMessageHandler((_, _) =>
            Task.FromResult(CreateSseResponse(sseContent)));

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://test.com") };
        var client = new LlmHttpClient(httpClient);

        var results = new List<string>();
        await foreach (var chunk in client.PostStreamAsync<object>("api/test", new { }))
        {
            results.Add(chunk);
        }

        Assert.Multiple(() =>
        {
            Assert.That(results, Has.Count.EqualTo(1));
            Assert.That(results[0], Is.EqualTo("{\"content\":\"first\"}"));
        });
    }

    [Test]
    public async Task Ignores_Empty_Lines()
    {
        const string sseContent = """
            data: {"a":1}



            data: {"b":2}


            """;

        var handler = new MockHttpMessageHandler((_, _) =>
            Task.FromResult(CreateSseResponse(sseContent)));

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://test.com") };
        var client = new LlmHttpClient(httpClient);

        var results = new List<string>();
        await foreach (var chunk in client.PostStreamAsync<object>("api/test", new { }))
        {
            results.Add(chunk);
        }

        Assert.That(results, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Ignores_Event_Lines_Anthropic_Style()
    {
        const string sseContent = """
            event: content_block_delta
            data: {"type":"content_block_delta","delta":{"text":"Hi"}}

            event: message_stop
            data: {"type":"message_stop"}
            """;

        var handler = new MockHttpMessageHandler((_, _) =>
            Task.FromResult(CreateSseResponse(sseContent)));

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://test.com") };
        var client = new LlmHttpClient(httpClient);

        var results = new List<string>();
        await foreach (var chunk in client.PostStreamAsync<object>("api/test", new { }))
        {
            results.Add(chunk);
        }

        Assert.Multiple(() =>
        {
            Assert.That(results, Has.Count.EqualTo(2));
            Assert.That(results[0], Does.Contain("content_block_delta"));
            Assert.That(results[1], Does.Contain("message_stop"));
        });
    }

    [Test]
    public async Task Handles_Stream_End_Without_Done()
    {
        // Anthropic/Cohere pattern: stream ends naturally, no [DONE]
        const string sseContent = """
            data: {"type":"message_start"}

            data: {"type":"content_block_delta","delta":{"text":"Hello"}}

            data: {"type":"message_stop"}
            """;

        var handler = new MockHttpMessageHandler((_, _) =>
            Task.FromResult(CreateSseResponse(sseContent)));

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://test.com") };
        var client = new LlmHttpClient(httpClient);

        var results = new List<string>();
        await foreach (var chunk in client.PostStreamAsync<object>("api/test", new { }))
        {
            results.Add(chunk);
        }

        Assert.That(results, Has.Count.EqualTo(3));
        // No exception should be thrown — enumeration completes normally
    }

    [Test]
    public void Throws_On_Non_Success_Status()
    {
        var handler = new MockHttpMessageHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("{\"error\":\"invalid request\"}", Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://test.com") };
        var client = new LlmHttpClient(httpClient);

        Assert.ThrowsAsync<LlmHttpRequestException>(async () =>
        {
            await foreach (var _ in client.PostStreamAsync<object>("api/test", new { }))
            {
                // Should throw before yielding anything
            }
        });
    }

    [Test]
    public async Task Extra_Parameters_Merged_Into_Request()
    {
        string? capturedBody = null;
        var handler = new MockHttpMessageHandler(async (request, ct) =>
        {
            capturedBody = await request.Content!.ReadAsStringAsync(ct);
            const string sseContent = "data: {\"result\":true}\n\ndata: [DONE]\n";
            return CreateSseResponse(sseContent);
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://test.com") };
        var client = new LlmHttpClient(httpClient);

        var extra = JsonDocument.Parse("{\"stream\":true,\"customParam\":\"value\"}").RootElement;

        var results = new List<string>();
        await foreach (var chunk in client.PostStreamAsync<object>("api/test", new { Name = "test" }, extraParameters: extra))
        {
            results.Add(chunk);
        }

        Assert.Multiple(() =>
        {
            Assert.That(capturedBody, Does.Contain("\"name\""));
            Assert.That(capturedBody, Does.Contain("\"stream\":true"));
            Assert.That(capturedBody, Does.Contain("\"customParam\":\"value\""));
            Assert.That(results, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Cancellation_Token_Stops_Enumeration()
    {
        // Create a slow streaming response with many chunks
        var sseLines = string.Join("\n", Enumerable.Range(1, 100).Select(i => $"data: {{\"n\":{i}}}\n"));
        var bytes = Encoding.UTF8.GetBytes(sseLines);

        var handler = new MockHttpMessageHandler((_, _) =>
        {
            var stream = new MemoryStream(bytes);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(stream)
            });
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://test.com") };
        var client = new LlmHttpClient(httpClient);

        using var cts = new CancellationTokenSource();
        var results = new List<string>();

        var ex = Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await foreach (var chunk in client.PostStreamAsync<object>("api/test", new { }, cancellationToken: cts.Token))
            {
                results.Add(chunk);
                if (results.Count == 1)
                {
                    await cts.CancelAsync(); // Cancel after first chunk
                }
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(results, Has.Count.GreaterThanOrEqualTo(1));
            Assert.That(ex, Is.Not.Null);
        });
    }

    [Test]
    public async Task PostStreamAsync_LogsEachChunk_WithStructuredProperties()
    {
        var logger = new TestLogger<LlmHttpClient>();
        const string sseContent = """
            data: {"content":"Hello"}

            data: {"content":" world"}

            data: [DONE]
            """;

        var handler = new MockHttpMessageHandler((_, _) =>
            Task.FromResult(CreateSseResponse(sseContent)));

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://test.com/") };
        var client = new LlmHttpClient(httpClient, logger: logger);

        var results = new List<string>();
        await foreach (var chunk in client.PostStreamAsync<object>("api/test", new { Name = "test" }))
        {
            results.Add(chunk);
        }

        Assert.That(results, Has.Count.EqualTo(2));
        Assert.That(logger.Entries, Has.Count.EqualTo(6));

        var startLog = logger.Entries[0];
        var bodyLog = logger.Entries[1];
        var firstChunkLog = logger.Entries[3];
        var completionLog = logger.Entries[5];

        Assert.Multiple(() =>
        {
            Assert.That(startLog.LogLevel, Is.EqualTo(LogLevel.Information));
            Assert.That(startLog.Properties["RequestUri"], Is.EqualTo("https://test.com/api/test"));
            Assert.That(startLog.Properties.ContainsKey("RequestBody"), Is.False);
            Assert.That(bodyLog.LogLevel, Is.EqualTo(LogLevel.Debug));
            Assert.That(bodyLog.Properties.ContainsKey("RequestBody"), Is.True);
            Assert.That(firstChunkLog.Properties["ChunkIndex"], Is.EqualTo(1));
            Assert.That(firstChunkLog.Properties["ResponseChunk"], Is.EqualTo("{\"content\":\"Hello\"}"));
            Assert.That(completionLog.Properties["ChunkCount"], Is.EqualTo(2));
            Assert.That(completionLog.Properties["CompletionKind"], Is.EqualTo("done"));
        });
    }
}
