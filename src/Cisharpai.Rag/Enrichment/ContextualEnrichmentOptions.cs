namespace Cisharpai.Rag.Enrichment;

/// <summary>Configuration for <see cref="ContextualChunkEnricher"/>.</summary>
public sealed class ContextualEnrichmentOptions
{
    /// <summary>Placeholder replaced with <see cref="EnrichmentContext.ContextText"/> in <see cref="ContextPromptTemplate"/>.</summary>
    public const string ContextPlaceholder = "{context}";

    /// <summary>Placeholder replaced with <c>TextChunk.Text</c> in <see cref="ChunkPromptTemplate"/>.</summary>
    public const string ChunkPlaceholder = "{chunk}";

    internal const int MaxAllowedParallelEnrichments = 32;

    internal const string DefaultContextPromptTemplate =
        "<document>\n{context}\n</document>";

    internal const string DefaultChunkPromptTemplate =
        "Here is the chunk we want to situate within the whole document:\n" +
        "<chunk>\n{chunk}\n</chunk>\n\n" +
        "Give a short, succinct context (1-2 sentences) that situates this chunk within the overall " +
        "document for the purposes of improving search retrieval of the chunk. " +
        "Answer only with the succinct context and nothing else.";

    /// <summary>
    /// Template for the <b>document</b> user message, identical for every chunk of a document and
    /// therefore cacheable. Must contain <c>{context}</c> and must not contain <c>{chunk}</c>.
    /// The system message contains only trusted instructions; the document goes in a lower-trust
    /// user message to prevent prompt injection from attacker-controlled document text.
    /// </summary>
    public string ContextPromptTemplate { get; set; } = DefaultContextPromptTemplate;

    /// <summary>
    /// Template for the per-chunk <b>user</b> segment. Must contain <c>{chunk}</c> and must not
    /// contain <c>{context}</c>.
    /// </summary>
    public string ChunkPromptTemplate { get; set; } = DefaultChunkPromptTemplate;

    /// <summary>
    /// Maximum concurrent model calls per document (1–32). Default 1 (sequential). When greater than 1,
    /// the first eligible chunk is sent alone to warm the prompt cache before the rest run in parallel.
    /// </summary>
    public int MaxParallelEnrichments { get; set; } = 1;

    /// <summary>Chunks whose text is shorter than this are passed through without enrichment. Default 0.</summary>
    public int MinChunkLength { get; set; }

    /// <summary>When true (default), documents with a single chunk are not enriched: the chunk already is the full context.</summary>
    public bool SkipSingleChunkDocuments { get; set; } = true;

    /// <summary>
    /// When true (default), uses <see cref="Features.Chat.IPromptCachingFeature"/> with cache breakpoints on
    /// the system message and the document user message when the chat client exposes it.
    /// </summary>
    public bool UsePromptCaching { get; set; } = true;

    /// <summary>
    /// When false (default), a failed or empty model response leaves the chunk unenriched and ingestion
    /// continues. When true, an <see cref="InvalidOperationException"/> is thrown.
    /// </summary>
    public bool ThrowOnFailure { get; set; }

    /// <summary>Optional model override; the chat client's default model is used when null.</summary>
    public string? Model { get; set; }

    /// <summary>Sampling temperature. Default 0.</summary>
    public double Temperature { get; set; }

    /// <summary>Maximum tokens for each summary. Default 200.</summary>
    public int? MaxTokens { get; set; } = 200;

    internal ContextualEnrichmentOptions Snapshot()
    {
        ValidateTemplate(ContextPromptTemplate, ContextPlaceholder, ChunkPlaceholder, nameof(ContextPromptTemplate));
        ValidateTemplate(ChunkPromptTemplate, ChunkPlaceholder, ContextPlaceholder, nameof(ChunkPromptTemplate));
        ValidateLimits(MaxParallelEnrichments, MinChunkLength, MaxTokens);

        return new ContextualEnrichmentOptions
        {
            ContextPromptTemplate = ContextPromptTemplate,
            ChunkPromptTemplate = ChunkPromptTemplate,
            MaxParallelEnrichments = MaxParallelEnrichments,
            MinChunkLength = MinChunkLength,
            SkipSingleChunkDocuments = SkipSingleChunkDocuments,
            UsePromptCaching = UsePromptCaching,
            ThrowOnFailure = ThrowOnFailure,
            Model = Model,
            Temperature = Temperature,
            MaxTokens = MaxTokens
        };
    }

    private static void ValidateLimits(int maxParallelEnrichments, int minChunkLength, int? maxTokens)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxParallelEnrichments);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxParallelEnrichments, MaxAllowedParallelEnrichments);
        ArgumentOutOfRangeException.ThrowIfNegative(minChunkLength);
        if (maxTokens is <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxTokens), maxTokens, "MaxTokens must be positive when specified.");
    }

    private static void ValidateTemplate(string? template, string required, string forbidden, string name)
    {
        if (string.IsNullOrWhiteSpace(template))
            throw new ArgumentException($"{name} must not be null or whitespace.", name);
        if (!template.Contains(required, StringComparison.Ordinal))
            throw new ArgumentException($"{name} must contain the {required} placeholder.", name);
        if (template.Contains(forbidden, StringComparison.Ordinal))
            throw new ArgumentException(
                $"{name} must not contain the {forbidden} placeholder: context and chunk belong to separate prompt segments.", name);
    }
}
