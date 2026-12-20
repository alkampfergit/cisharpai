using Cisharpai.Rag.Models;

namespace Cisharpai.Rag.Enrichment;

/// <summary>
/// Transforms the chunks of a single document between chunking and embedding, attaching
/// model-generated content through <see cref="TextChunk.Enrichments"/>.
/// </summary>
public interface IChunkEnricher
{
    /// <summary>
    /// Enriches the chunks of one document. Implementations must yield every input chunk exactly
    /// once and in input order; <see cref="TextChunk.Text"/> must not be modified.
    /// </summary>
    /// <param name="context">The document-level context shared by every chunk.</param>
    /// <param name="chunks">The document's chunks, in order.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    IAsyncEnumerable<TextChunk> EnrichAsync(
        EnrichmentContext context,
        IAsyncEnumerable<TextChunk> chunks,
        CancellationToken cancellationToken = default);
}
