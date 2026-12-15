using System.Net;
using System.Text.Json;
using Cisharpai.Anthropic;

namespace Cisharpai.Tests.Anthropic;

[TestFixture]
public sealed class AnthropicTokenCounterTests
{
    private const string TokenCountResponseJson = """
        {
            "input_tokens": 42
        }
        """;

    [Test]
    public async Task CountAsync_CallsCorrectEndpoint()
    {
        string? capturedUri = null;
        var handler = new MockHttpMessageHandler(async (request, _) =>
        {
            capturedUri = request.RequestUri?.ToString();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(TokenCountResponseJson, System.Text.Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.com/v1/") };
        var options = new AnthropicClientOptions { DefaultModel = "claude-sonnet-4-20250514" };
        var counter = new AnthropicTokenCounter(httpClient, options);

        await counter.CountAsync("Hello world");

        Assert.That(capturedUri, Does.EndWith("messages/count_tokens"));
    }

    [Test]
    public async Task CountAsync_SendsModelAndMessagesInRequestBody()
    {
        string? capturedBody = null;
        var handler = new MockHttpMessageHandler(async (request, _) =>
        {
            capturedBody = await request.Content!.ReadAsStringAsync(CancellationToken.None);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(TokenCountResponseJson, System.Text.Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.com/v1/") };
        var options = new AnthropicClientOptions { DefaultModel = "claude-sonnet-4-20250514" };
        var counter = new AnthropicTokenCounter(httpClient, options);

        await counter.CountAsync("Hello world");

        var doc = JsonDocument.Parse(capturedBody!);
        Assert.Multiple(() =>
        {
            Assert.That(doc.RootElement.GetProperty("model").GetString(), Is.EqualTo("claude-sonnet-4-20250514"));
            var messages = doc.RootElement.GetProperty("messages");
            Assert.That(messages.GetArrayLength(), Is.EqualTo(1));
            Assert.That(messages[0].GetProperty("role").GetString(), Is.EqualTo("user"));
            Assert.That(messages[0].GetProperty("content").GetString(), Is.EqualTo("Hello world"));
        });
    }

    [Test]
    public async Task CountAsync_ReturnsInputTokensFromResponse()
    {
        var handler = new MockHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(TokenCountResponseJson, System.Text.Encoding.UTF8, "application/json")
            }));

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.com/v1/") };
        var options = new AnthropicClientOptions { DefaultModel = "claude-sonnet-4-20250514" };
        var counter = new AnthropicTokenCounter(httpClient, options);

        var result = await counter.CountAsync("Hello world");

        Assert.That(result, Is.EqualTo(42));
    }

    [Test]
    public async Task CountAsync_EmptyText_ReturnsZeroWithoutApiCall()
    {
        var callCount = 0;
        var handler = new MockHttpMessageHandler((_, _) =>
        {
            callCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(TokenCountResponseJson, System.Text.Encoding.UTF8, "application/json")
            });
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.anthropic.com/v1/") };
        var options = new AnthropicClientOptions { DefaultModel = "claude-sonnet-4-20250514" };
        var counter = new AnthropicTokenCounter(httpClient, options);

        var result = await counter.CountAsync(string.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(0));
            Assert.That(callCount, Is.EqualTo(0));
        });
    }

    [Test]
    public void Constructor_ThrowsWhenDefaultModelNotSet()
    {
        using var httpClient = new HttpClient() { BaseAddress = new Uri("https://api.anthropic.com/v1/") };
        var options = new AnthropicClientOptions();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            new AnthropicTokenCounter(httpClient, options));

        Assert.That(ex!.Message, Does.Contain("DefaultModel"));
    }
}
