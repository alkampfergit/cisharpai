using Cisharpai.Rag.Chunking;
using Cisharpai.Rag.Embeddings;
using Cisharpai.Rag.Enrichment;
using Cisharpai.Rag.Reranking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Cisharpai.Rag;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers RAG ingestion using the application's unkeyed embedding client.</summary>
    public static IServiceCollection AddCisharpaiRag(
        this IServiceCollection services, Action<RagOptions>? configure = null) =>
        services.AddCisharpaiRag(sp => sp.GetRequiredService<IEmbeddingClient>(), configure);

    /// <summary>Registers RAG ingestion with a provider factory, including keyed/scoped clients.</summary>
    /// <exception cref="InvalidOperationException">Thrown when RAG services have already been registered.</exception>
    public static IServiceCollection AddCisharpaiRag(
        this IServiceCollection services,
        Func<IServiceProvider, IEmbeddingClient> embeddingClientFactory,
        Action<RagOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(embeddingClientFactory);
        if (services.Any(d => d.ServiceType == typeof(IRagIngestionPipeline)))
            throw new InvalidOperationException("AddCisharpaiRag has already been called. Only a single RAG registration is supported.");

        services.AddOptions<RagOptions>();
        if (configure is not null)
            services.Configure(configure);

        services.TryAddSingleton<ITextChunker>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<RagOptions>>().Value;
            ArgumentNullException.ThrowIfNull(options.Chunking);
            return new FixedSizeChunker(options.Chunking);
        });
        services.TryAddScoped<IBulkEmbeddingProcessor>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<RagOptions>>().Value;
            ArgumentNullException.ThrowIfNull(options.Embedding);
            return new BulkEmbeddingProcessor(embeddingClientFactory(sp), options.Embedding);
        });
        services.TryAddScoped<IRagIngestionPipeline>(sp => new RagIngestionPipeline(
            sp.GetRequiredService<ITextChunker>(),
            sp.GetRequiredService<IBulkEmbeddingProcessor>(),
            sp.GetService<IChunkEnricher>()));
        return services;
    }

    /// <summary>
    /// Registers a <see cref="ChatModelReranker"/> as the <see cref="IRerankerClient"/>
    /// using the application's unkeyed <see cref="IChatCompletionClient"/>.
    /// </summary>
    public static IServiceCollection AddChatModelReranker(
        this IServiceCollection services,
        Action<ChatModelRerankerOptions>? configure = null) =>
        services.AddChatModelReranker(sp => sp.GetRequiredService<IChatCompletionClient>(), configure);

    /// <summary>
    /// Registers a <see cref="ChatModelReranker"/> as the <see cref="IRerankerClient"/>
    /// with a custom chat client factory.
    /// </summary>
    public static IServiceCollection AddChatModelReranker(
        this IServiceCollection services,
        Func<IServiceProvider, IChatCompletionClient> chatClientFactory,
        Action<ChatModelRerankerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(chatClientFactory);

        var options = new ChatModelRerankerOptions();
        configure?.Invoke(options);

        services.TryAddSingleton<IRerankerClient>(sp =>
            new ChatModelReranker(chatClientFactory(sp), options));

        return services;
    }

    /// <summary>
    /// Registers a <see cref="ContextualChunkEnricher"/> as the <see cref="IChunkEnricher"/> using the
    /// application's unkeyed <see cref="IChatCompletionClient"/>. The ingestion pipeline registered by
    /// <c>AddCisharpaiRag</c> picks it up automatically.
    /// </summary>
    public static IServiceCollection AddContextualEnrichment(
        this IServiceCollection services,
        Action<ContextualEnrichmentOptions>? configure = null) =>
        services.AddContextualEnrichment(sp => sp.GetRequiredService<IChatCompletionClient>(), configure);

    /// <summary>
    /// Registers a <see cref="ContextualChunkEnricher"/> as the <see cref="IChunkEnricher"/> with a custom
    /// chat client factory (e.g. a keyed client dedicated to enrichment). Options are validated immediately.
    /// </summary>
    public static IServiceCollection AddContextualEnrichment(
        this IServiceCollection services,
        Func<IServiceProvider, IChatCompletionClient> chatClientFactory,
        Action<ContextualEnrichmentOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(chatClientFactory);

        var options = new ContextualEnrichmentOptions();
        configure?.Invoke(options);
        var snapshot = options.Snapshot();

        services.TryAddScoped<IChunkEnricher>(sp =>
            new ContextualChunkEnricher(chatClientFactory(sp), snapshot));

        return services;
    }
}
