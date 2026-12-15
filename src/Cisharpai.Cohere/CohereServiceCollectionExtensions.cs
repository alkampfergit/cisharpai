using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cisharpai.Cohere;

public static class CohereServiceCollectionExtensions
{
    public static IHttpClientBuilder AddCohereEmbeddingClient(
        this IServiceCollection services,
        Action<CohereClientOptions> configure)
    {
        var options = new CohereClientOptions();
        configure(options);

        var builder = services.AddHttpClient<CohereEmbeddingClient>(client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new CohereAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddTransient(sp =>
            new CohereEmbeddingClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(CohereEmbeddingClient).Name),
                options,
                sp.GetService<ILoggerFactory>()));

        services.AddSingleton<IEmbeddingClient>(sp =>
            sp.GetRequiredService<CohereEmbeddingClient>());

        return builder;
    }

    public static IHttpClientBuilder AddCohereEmbeddingClient(
        this IServiceCollection services,
        string key,
        Action<CohereClientOptions> configure)
    {
        var options = new CohereClientOptions();
        configure(options);

        var clientName = $"{nameof(CohereEmbeddingClient)}_{key}";

        var builder = services.AddHttpClient(clientName, client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new CohereAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddKeyedTransient<CohereEmbeddingClient>(key, (sp, _) =>
            new CohereEmbeddingClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(clientName),
                options,
                sp.GetService<ILoggerFactory>()));

        services.AddKeyedSingleton<IEmbeddingClient>(key, (sp, k) =>
            sp.GetRequiredKeyedService<CohereEmbeddingClient>(k));

        return builder;
    }

    public static IHttpClientBuilder AddCohereChatClient(
        this IServiceCollection services,
        Action<CohereClientOptions> configure)
    {
        var options = new CohereClientOptions();
        configure(options);

        var builder = services.AddHttpClient<CohereChatCompletionClient>(client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new CohereAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddTransient(sp =>
        {
            var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(CohereChatCompletionClient).Name);
            var loggerFactory = sp.GetService<ILoggerFactory>();
            var tokenCounter = sp.GetService<ITokenCounter>()
                ?? CreateCohereTokenCounter(httpClient, options, loggerFactory);
            return new CohereChatCompletionClient(httpClient, options, loggerFactory, tokenCounter);
        });

        services.AddSingleton<IChatCompletionClient>(sp =>
            sp.GetRequiredService<CohereChatCompletionClient>());

        return builder;
    }

    public static IHttpClientBuilder AddCohereChatClient(
        this IServiceCollection services,
        string key,
        Action<CohereClientOptions> configure)
    {
        var options = new CohereClientOptions();
        configure(options);

        var clientName = $"{nameof(CohereChatCompletionClient)}_{key}";

        var builder = services.AddHttpClient(clientName, client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new CohereAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddKeyedTransient<CohereChatCompletionClient>(key, (sp, _) =>
        {
            var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient(clientName);
            var loggerFactory = sp.GetService<ILoggerFactory>();
            var tokenCounter = sp.GetKeyedService<ITokenCounter>(key)
                ?? CreateCohereTokenCounter(httpClient, options, loggerFactory);
            return new CohereChatCompletionClient(httpClient, options, loggerFactory, tokenCounter);
        });

        services.AddKeyedSingleton<IChatCompletionClient>(key, (sp, k) =>
            sp.GetRequiredKeyedService<CohereChatCompletionClient>(k));

        return builder;
    }

    private static CohereTokenCounter? CreateCohereTokenCounter(
        HttpClient httpClient, CohereClientOptions options, ILoggerFactory? loggerFactory)
    {
        if (options.DefaultModel is null) return null;
        return new CohereTokenCounter(httpClient, options, options.DefaultModel, loggerFactory);
    }

    public static IHttpClientBuilder AddCohereRerankerClient(
        this IServiceCollection services,
        Action<CohereClientOptions> configure)
    {
        var options = new CohereClientOptions();
        configure(options);

        var builder = services.AddHttpClient<CohereRerankerClient>(client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new CohereAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddTransient(sp =>
            new CohereRerankerClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(CohereRerankerClient).Name),
                options,
                sp.GetService<ILoggerFactory>()));

        services.AddSingleton<IRerankerClient>(sp =>
            sp.GetRequiredService<CohereRerankerClient>());

        return builder;
    }

    public static IHttpClientBuilder AddCohereRerankerClient(
        this IServiceCollection services,
        string key,
        Action<CohereClientOptions> configure)
    {
        var options = new CohereClientOptions();
        configure(options);

        var clientName = $"{nameof(CohereRerankerClient)}_{key}";

        var builder = services.AddHttpClient(clientName, client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new CohereAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddKeyedTransient<CohereRerankerClient>(key, (sp, _) =>
            new CohereRerankerClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(clientName),
                options,
                sp.GetService<ILoggerFactory>()));

        services.AddKeyedSingleton<IRerankerClient>(key, (sp, k) =>
            sp.GetRequiredKeyedService<CohereRerankerClient>(k));

        return builder;
    }

    public static IHttpClientBuilder AddCohereTokenCounter(
        this IServiceCollection services,
        string model,
        Action<CohereClientOptions> configure)
    {
        var options = new CohereClientOptions();
        configure(options);

        var builder = services.AddHttpClient<CohereTokenCounter>(client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new CohereAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddTransient(sp =>
            new CohereTokenCounter(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(CohereTokenCounter).Name),
                options,
                model,
                sp.GetService<ILoggerFactory>()));

        services.AddSingleton<ITokenCounter>(sp =>
            sp.GetRequiredService<CohereTokenCounter>());

        return builder;
    }

    public static IHttpClientBuilder AddCohereTokenCounter(
        this IServiceCollection services,
        string key,
        string model,
        Action<CohereClientOptions> configure)
    {
        var options = new CohereClientOptions();
        configure(options);

        var clientName = $"{nameof(CohereTokenCounter)}_{key}";

        var builder = services.AddHttpClient(clientName, client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .AddHttpMessageHandler(() => new CohereAuthenticationHandler(options));

        builder.AddCisharpaiResilienceHandler();

        services.AddKeyedTransient<CohereTokenCounter>(key, (sp, _) =>
            new CohereTokenCounter(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(clientName),
                options,
                model,
                sp.GetService<ILoggerFactory>()));

        services.AddKeyedSingleton<ITokenCounter>(key, (sp, k) =>
            sp.GetRequiredKeyedService<CohereTokenCounter>(k));

        return builder;
    }
}
