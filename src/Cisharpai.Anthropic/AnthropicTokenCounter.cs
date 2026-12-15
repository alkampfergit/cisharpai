using Cisharpai.Anthropic.Models;
using Microsoft.Extensions.Logging;

namespace Cisharpai.Anthropic;

/// <summary>
/// Token counter backed by Anthropic's <c>POST /v1/messages/count_tokens</c> endpoint.
/// Constructed for a single model; the model name is baked in at creation.
/// </summary>
public sealed class AnthropicTokenCounter : ITokenCounter
{
    private const string CountTokensEndpoint = "messages/count_tokens";

    private readonly LlmHttpClient _client;
    private readonly string _model;

    public AnthropicTokenCounter(HttpClient httpClient, AnthropicClientOptions options, ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);

        _client = new LlmHttpClient(httpClient, logger: loggerFactory?.CreateLogger<LlmHttpClient>());
        _model = options.DefaultModel ?? throw new InvalidOperationException(
            "AnthropicClientOptions.DefaultModel is required for token counting. " +
            "Set it to the model name you want to count tokens for (e.g. \"claude-sonnet-4-20250514\").");
    }

    public static AnthropicTokenCounter Create(
        IHttpMessageHandlerFactory handlerFactory,
        AnthropicClientOptions options,
        string handlerName = "cisharpai",
        ILoggerFactory? loggerFactory = null)
    {
        var http = new HttpClient(new AnthropicAuthenticationHandler(options) { InnerHandler = handlerFactory.CreateHandler(handlerName) })
        {
            BaseAddress = new Uri(options.BaseUrl),
            Timeout = TimeSpan.FromMinutes(2)
        };
        return new AnthropicTokenCounter(http, options, loggerFactory);
    }

    /// <inheritdoc />
    public ValueTask<int> CountAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (text.Length == 0)
            return new ValueTask<int>(0);

        return CountCoreAsync(text, cancellationToken);
    }

    private async ValueTask<int> CountCoreAsync(string text, CancellationToken cancellationToken)
    {
        var request = new AnthropicTokenCountRequest
        {
            Model = _model,
            Messages = [new AnthropicMessage { Role = "user", Content = text }]
        };

        var response = await _client.PostAsync<AnthropicTokenCountRequest, AnthropicTokenCountResponse>(
            CountTokensEndpoint, request, cancellationToken: cancellationToken).ConfigureAwait(false);

        return response.InputTokens;
    }
}
