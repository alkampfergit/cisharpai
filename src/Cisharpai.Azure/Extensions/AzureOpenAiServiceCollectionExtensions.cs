using Azure.Core;
using Cisharpai.Azure.AzureOpenAi;
using Cisharpai.Azure.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cisharpai.Azure;

public static class AzureOpenAiServiceCollectionExtensions
{
    /// <summary>
    /// Adds Azure OpenAI chat completion client to the service collection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Action to configure client options.</param>
    /// <param name="credential">Optional Azure AD token credential for authentication.</param>
    /// <returns>The HTTP client builder for further configuration.</returns>
    public static IHttpClientBuilder AddAzureOpenAiClient(
        this IServiceCollection services,
        Action<AzureOpenAiClientOptions> configure,
        TokenCredential? credential = null)
    {
        var options = new AzureOpenAiClientOptions();
        configure(options);
        options.Validate();
        options.ValidateAuthentication(credential is not null);

        var builder = services.AddHttpClient<AzureOpenAiChatCompletionClient>(client =>
            {
                client.BaseAddress = new Uri(options.Endpoint);
            })
            .AddHttpMessageHandler(() => new AzureAuthenticationHandler(options, credential));

        builder.AddCisharpaiResilienceHandler();

        services.AddTransient(sp =>
            new AzureOpenAiChatCompletionClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(AzureOpenAiChatCompletionClient).Name),
                options,
                sp.GetService<ILoggerFactory>(),
                sp.GetService<ITokenCounter>() ?? Common.AzureTiktokenCounter.TryCreate(options.ModelName ?? options.DefaultModel ?? options.DeploymentName)));

        services.AddSingleton<IChatCompletionClient>(sp =>
            sp.GetRequiredService<AzureOpenAiChatCompletionClient>());

        return builder;
    }

    public static IHttpClientBuilder AddAzureOpenAiClient(
        this IServiceCollection services,
        string key,
        Action<AzureOpenAiClientOptions> configure,
        TokenCredential? credential = null)
    {
        var options = new AzureOpenAiClientOptions();
        configure(options);
        options.Validate();
        options.ValidateAuthentication(credential is not null);

        var clientName = $"{nameof(AzureOpenAiChatCompletionClient)}_{key}";

        var builder = services.AddHttpClient(clientName, client =>
            {
                client.BaseAddress = new Uri(options.Endpoint);
            })
            .AddHttpMessageHandler(() => new AzureAuthenticationHandler(options, credential));

        builder.AddCisharpaiResilienceHandler();

        services.AddKeyedTransient<AzureOpenAiChatCompletionClient>(key, (sp, _) =>
            new AzureOpenAiChatCompletionClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(clientName),
                options,
                sp.GetService<ILoggerFactory>(),
                sp.GetKeyedService<ITokenCounter>(key) ?? Common.AzureTiktokenCounter.TryCreate(options.ModelName ?? options.DefaultModel ?? options.DeploymentName)));

        services.AddKeyedSingleton<IChatCompletionClient>(key, (sp, k) =>
            sp.GetRequiredKeyedService<AzureOpenAiChatCompletionClient>(k));

        return builder;
    }

    /// <summary>
    /// Adds Azure OpenAI embedding client to the service collection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Action to configure client options.</param>
    /// <param name="credential">Optional Azure AD token credential for authentication.</param>
    /// <returns>The HTTP client builder for further configuration.</returns>
    public static IHttpClientBuilder AddAzureOpenAiEmbeddingClient(
        this IServiceCollection services,
        Action<AzureOpenAiClientOptions> configure,
        TokenCredential? credential = null)
    {
        var options = new AzureOpenAiClientOptions();
        configure(options);
        options.Validate();
        options.ValidateAuthentication(credential is not null);

        var builder = services.AddHttpClient<AzureOpenAiEmbeddingClient>(client =>
            {
                client.BaseAddress = new Uri(options.Endpoint);
            })
            .AddHttpMessageHandler(() => new AzureAuthenticationHandler(options, credential));

        builder.AddCisharpaiResilienceHandler();

        services.AddTransient(sp =>
            new AzureOpenAiEmbeddingClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(AzureOpenAiEmbeddingClient).Name),
                options,
                sp.GetService<ILoggerFactory>()));

        services.AddSingleton<IEmbeddingClient>(sp =>
            sp.GetRequiredService<AzureOpenAiEmbeddingClient>());

        return builder;
    }

    public static IHttpClientBuilder AddAzureOpenAiEmbeddingClient(
        this IServiceCollection services,
        string key,
        Action<AzureOpenAiClientOptions> configure,
        TokenCredential? credential = null)
    {
        var options = new AzureOpenAiClientOptions();
        configure(options);
        options.Validate();
        options.ValidateAuthentication(credential is not null);

        var clientName = $"{nameof(AzureOpenAiEmbeddingClient)}_{key}";

        var builder = services.AddHttpClient(clientName, client =>
            {
                client.BaseAddress = new Uri(options.Endpoint);
            })
            .AddHttpMessageHandler(() => new AzureAuthenticationHandler(options, credential));

        builder.AddCisharpaiResilienceHandler();

        services.AddKeyedTransient<AzureOpenAiEmbeddingClient>(key, (sp, _) =>
            new AzureOpenAiEmbeddingClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(clientName),
                options,
                sp.GetService<ILoggerFactory>()));

        services.AddKeyedSingleton<IEmbeddingClient>(key, (sp, k) =>
            sp.GetRequiredKeyedService<AzureOpenAiEmbeddingClient>(k));

        return builder;
    }
}
