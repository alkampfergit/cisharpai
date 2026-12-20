using System.Runtime.CompilerServices;
using Cisharpai.Rag.Chunking;
using Cisharpai.Rag.Embeddings;
using Cisharpai.Rag.Enrichment;
using Cisharpai.Rag.Models;

namespace Cisharpai.Rag;

/// <summary>
/// Chunks documents, optionally enriches each document's chunks (e.g. contextual retrieval), and
/// embeds them in bounded batches.
/// </summary>
public sealed class RagIngestionPipeline : IRagIngestionPipeline
{
    private readonly ITextChunker _chunker;
    private readonly IBulkEmbeddingProcessor _processor;
    private readonly IChunkEnricher? _enricher;

    public RagIngestionPipeline(ITextChunker chunker, IBulkEmbeddingProcessor processor)
        : this(chunker, processor, null)
    {
    }

    /// <summary>Creates a pipeline with an optional enrichment stage between chunking and embedding.</summary>
    /// <param name="chunker">Splits each document into chunks.</param>
    /// <param name="processor">Embeds the (optionally enriched) chunks.</param>
    /// <param name="enricher">Optional enricher applied to each document's chunks; <c>null</c> disables enrichment.</param>
    public RagIngestionPipeline(ITextChunker chunker, IBulkEmbeddingProcessor processor, IChunkEnricher? enricher)
    {
        ArgumentNullException.ThrowIfNull(chunker);
        ArgumentNullException.ThrowIfNull(processor);
        _chunker = chunker;
        _processor = processor;
        _enricher = enricher;
    }

    public IAsyncEnumerable<EmbeddingBatchResult> IngestAsync(
        IEnumerable<RagDocument> documents,
        IProgress<BulkEmbeddingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        return _processor.EmbedAsync(
            ChunkDocumentsAsync(AsAsync(documents, cancellationToken), cancellationToken),
            progress,
            cancellationToken);
    }

    public IAsyncEnumerable<EmbeddingBatchResult> IngestAsync(
        IAsyncEnumerable<RagDocument> documents,
        IProgress<BulkEmbeddingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        return _processor.EmbedAsync(
            ChunkDocumentsAsync(documents, cancellationToken),
            progress,
            cancellationToken);
    }

    private static async IAsyncEnumerable<RagDocument> AsAsync(
        IEnumerable<RagDocument> documents,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        using var enumerator = documents.GetEnumerator();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (!enumerator.MoveNext()) yield break;
            token.ThrowIfCancellationRequested();
            yield return enumerator.Current;
        }
    }

    private async IAsyncEnumerable<TextChunk> ChunkDocumentsAsync(
        IAsyncEnumerable<RagDocument> documents,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        await foreach (var document in documents.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var chunks = _chunker.ChunkAsync(document, token);
            if (_enricher is not null)
                chunks = _enricher.EnrichAsync(new EnrichmentContext(document.Id, document.Text), chunks, token);

            await foreach (var chunk in chunks.ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                yield return chunk;
            }
        }
    }
}
