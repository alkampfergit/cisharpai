using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cisharpai.OpenAi;

public static class OpenAiServiceCollectionExtensions
{
    public static IHttpClientBuilder AddOpenAiClient(
        this IServiceCollection services,
        Action<OpenAiClientOptions> configure)
    {
        var options = new OpenAiClientOptions();
        configure(options);

        var builder = services.AddHttpClient<OpenAiChatCompletionClient>(client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new OpenAiAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddTransient(sp =>
            new OpenAiChatCompletionClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(OpenAiChatCompletionClient).Name),
                options,
                sp.GetService<ILoggerFactory>(),
                sp.GetService<ITokenCounter>() ?? OpenAiTiktokenCounter.TryCreate(options.DefaultModel)));

        services.AddSingleton<IChatCompletionClient>(sp =>
            sp.GetRequiredService<OpenAiChatCompletionClient>());

        return builder;
    }

    public static IHttpClientBuilder AddOpenAiClient(
        this IServiceCollection services,
        string key,
        Action<OpenAiClientOptions> configure)
    {
        var options = new OpenAiClientOptions();
        configure(options);

        var clientName = $"{nameof(OpenAiChatCompletionClient)}_{key}";

        var builder = services.AddHttpClient(clientName, client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new OpenAiAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddKeyedTransient<OpenAiChatCompletionClient>(key, (sp, _) =>
            new OpenAiChatCompletionClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(clientName),
                options,
                sp.GetService<ILoggerFactory>(),
                sp.GetKeyedService<ITokenCounter>(key) ?? OpenAiTiktokenCounter.TryCreate(options.DefaultModel)));

        services.AddKeyedSingleton<IChatCompletionClient>(key, (sp, k) =>
            sp.GetRequiredKeyedService<OpenAiChatCompletionClient>(k));

        return builder;
    }

    public static IHttpClientBuilder AddOpenAiEmbeddingClient(
        this IServiceCollection services,
        Action<OpenAiClientOptions> configure)
    {
        var options = new OpenAiClientOptions();
        configure(options);

        var builder = services.AddHttpClient<OpenAiEmbeddingClient>(client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new OpenAiAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddTransient(sp =>
            new OpenAiEmbeddingClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(OpenAiEmbeddingClient).Name),
                options,
                sp.GetService<ILoggerFactory>()));

        services.AddSingleton<IEmbeddingClient>(sp =>
            sp.GetRequiredService<OpenAiEmbeddingClient>());

        return builder;
    }

    public static IHttpClientBuilder AddOpenAiEmbeddingClient(
        this IServiceCollection services,
        string key,
        Action<OpenAiClientOptions> configure)
    {
        var options = new OpenAiClientOptions();
        configure(options);

        var clientName = $"{nameof(OpenAiEmbeddingClient)}_{key}";

        var builder = services.AddHttpClient(clientName, client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new OpenAiAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddKeyedTransient<OpenAiEmbeddingClient>(key, (sp, _) =>
            new OpenAiEmbeddingClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(clientName),
                options,
                sp.GetService<ILoggerFactory>()));

        services.AddKeyedSingleton<IEmbeddingClient>(key, (sp, k) =>
            sp.GetRequiredKeyedService<OpenAiEmbeddingClient>(k));

        return builder;
    }

    public static IHttpClientBuilder AddOpenAiVectorStoreClient(
        this IServiceCollection services,
        Action<OpenAiClientOptions> configure)
    {
        var options = new OpenAiClientOptions();
        configure(options);

        var builder = services.AddHttpClient<OpenAiVectorStoreClient>(client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(5);
            })
            .AddHttpMessageHandler(() => new OpenAiAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddTransient(sp =>
            new OpenAiVectorStoreClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(OpenAiVectorStoreClient).Name),
                sp.GetService<ILoggerFactory>()));

        return builder;
    }
}
