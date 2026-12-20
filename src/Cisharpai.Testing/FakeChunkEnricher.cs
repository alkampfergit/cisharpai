using System.Runtime.CompilerServices;
using Cisharpai.Rag.Enrichment;
using Cisharpai.Rag.Models;

namespace Cisharpai.Testing;

/// <summary>
/// A fake <see cref="IChunkEnricher"/> for unit testing. Passes chunks through unchanged by default,
/// or attaches the summary returned by <see cref="SummaryFactory"/>. Captures every received context
/// and chunk.
/// </summary>
public sealed class FakeChunkEnricher : IChunkEnricher
{
    private readonly List<EnrichmentContext> _receivedContexts = [];
    private readonly List<TextChunk> _receivedChunks = [];

    /// <summary>
    /// Produces the contextual summary for a chunk; returning <c>null</c> leaves the chunk unenriched.
    /// When unset, chunks pass through unchanged.
    /// </summary>
    public Func<EnrichmentContext, TextChunk, string?>? SummaryFactory { get; set; }

    public IReadOnlyList<EnrichmentContext> ReceivedContexts => _receivedContexts;
    public IReadOnlyList<TextChunk> ReceivedChunks => _receivedChunks;

    /// <summary>Number of documents enriched.</summary>
    public int CallCount => _receivedContexts.Count;

    public void Reset()
    {
        _receivedContexts.Clear();
        _receivedChunks.Clear();
    }

    public IAsyncEnumerable<TextChunk> EnrichAsync(
        EnrichmentContext context,
        IAsyncEnumerable<TextChunk> chunks,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(chunks);
        _receivedContexts.Add(context);
        return EnrichCoreAsync(context, chunks, cancellationToken);
    }

    private async IAsyncEnumerable<TextChunk> EnrichCoreAsync(
        EnrichmentContext context,
        IAsyncEnumerable<TextChunk> chunks,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var chunk in chunks.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            _receivedChunks.Add(chunk);
            var summary = SummaryFactory?.Invoke(context, chunk);
            yield return summary is null
                ? chunk
                : chunk with { Enrichments = (chunk.Enrichments ?? new ChunkEnrichments()) with { ContextSummary = summary } };
        }
    }
}
