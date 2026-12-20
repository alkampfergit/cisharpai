namespace Cisharpai.Rag.Models;

/// <summary>
/// Model-generated content attached to a <see cref="TextChunk"/>, kept separate from the
/// original chunk text so indexing can distinguish source content from generated content.
/// </summary>
/// <remarks>
/// Properties are init-only (not positional) so new enrichment kinds can be added without
/// breaking existing callers.
/// </remarks>
public sealed record ChunkEnrichments
{
    /// <summary>
    /// A short, model-generated description situating the chunk within its source document
    /// (contextual retrieval). <c>null</c> when the chunk was not enriched.
    /// </summary>
    public string? ContextSummary { get; init; }
}
