using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cisharpai.Anthropic;

public static class AnthropicServiceCollectionExtensions
{
    public static IHttpClientBuilder AddAnthropicClient(
        this IServiceCollection services,
        Action<AnthropicClientOptions> configure)
    {
        var options = new AnthropicClientOptions();
        configure(options);

        var builder = services.AddHttpClient<AnthropicChatCompletionClient>(client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
            })
            .AddHttpMessageHandler(() => new AnthropicAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddTransient(sp =>
        {
            var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(AnthropicChatCompletionClient).Name);
            var loggerFactory = sp.GetService<ILoggerFactory>();
            var userCounter = sp.GetService<ITokenCounter>();
            var tokenCounter = userCounter
                ?? CreateAnthropicTokenCounter(httpClient, options, loggerFactory);
            var isApproximate = userCounter is null && tokenCounter is not null;
            return new AnthropicChatCompletionClient(httpClient, options, loggerFactory, tokenCounter, isApproximate);
        });

        services.AddSingleton<IChatCompletionClient>(sp =>
            sp.GetRequiredService<AnthropicChatCompletionClient>());

        return builder;
    }

    public static IHttpClientBuilder AddAnthropicClient(
        this IServiceCollection services,
        string key,
        Action<AnthropicClientOptions> configure)
    {
        var options = new AnthropicClientOptions();
        configure(options);

        var clientName = $"{nameof(AnthropicChatCompletionClient)}_{key}";

        var builder = services.AddHttpClient(clientName, client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
            })
            .AddHttpMessageHandler(() => new AnthropicAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddKeyedTransient<AnthropicChatCompletionClient>(key, (sp, _) =>
        {
            var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient(clientName);
            var loggerFactory = sp.GetService<ILoggerFactory>();
            var userCounter = sp.GetKeyedService<ITokenCounter>(key);
            var tokenCounter = userCounter
                ?? CreateAnthropicTokenCounter(httpClient, options, loggerFactory);
            var isApproximate = userCounter is null && tokenCounter is not null;
            return new AnthropicChatCompletionClient(httpClient, options, loggerFactory, tokenCounter, isApproximate);
        });

        services.AddKeyedSingleton<IChatCompletionClient>(key, (sp, k) =>
            sp.GetRequiredKeyedService<AnthropicChatCompletionClient>(k));

        return builder;
    }

    private static AnthropicTokenCounter? CreateAnthropicTokenCounter(
        HttpClient httpClient, AnthropicClientOptions options, ILoggerFactory? loggerFactory)
    {
        if (options.DefaultModel is null) return null;
        return new AnthropicTokenCounter(httpClient, options, loggerFactory);
    }

    public static IHttpClientBuilder AddAnthropicTokenCounter(
        this IServiceCollection services,
        Action<AnthropicClientOptions> configure)
    {
        var options = new AnthropicClientOptions();
        configure(options);

        var builder = services.AddHttpClient<AnthropicTokenCounter>(client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new AnthropicAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddTransient(sp =>
            new AnthropicTokenCounter(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(AnthropicTokenCounter).Name),
                options,
                sp.GetService<ILoggerFactory>()));

        services.AddSingleton<ITokenCounter>(sp =>
            sp.GetRequiredService<AnthropicTokenCounter>());

        return builder;
    }

    public static IHttpClientBuilder AddAnthropicTokenCounter(
        this IServiceCollection services,
        string key,
        Action<AnthropicClientOptions> configure)
    {
        var options = new AnthropicClientOptions();
        configure(options);

        var clientName = $"{nameof(AnthropicTokenCounter)}_{key}";

        var builder = services.AddHttpClient(clientName, client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new AnthropicAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddKeyedTransient<AnthropicTokenCounter>(key, (sp, _) =>
            new AnthropicTokenCounter(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(clientName),
                options,
                sp.GetService<ILoggerFactory>()));

        services.AddKeyedSingleton<ITokenCounter>(key, (sp, k) =>
            sp.GetRequiredKeyedService<AnthropicTokenCounter>(k));

        return builder;
    }
}
