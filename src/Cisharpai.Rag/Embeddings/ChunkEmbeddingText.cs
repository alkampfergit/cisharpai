using Cisharpai.Rag.Models;

namespace Cisharpai.Rag.Embeddings;

/// <summary>
/// Built-in composers that build the string sent to the embedding model from a <see cref="TextChunk"/>.
/// Assign one (or a custom function) to <see cref="BulkEmbeddingOptions.EmbeddingTextComposer"/>.
/// </summary>
public static class ChunkEmbeddingText
{
    /// <summary>
    /// Default composer: <c>ContextSummary + "\n\n" + Text</c> when the chunk carries a contextual
    /// summary, otherwise <c>Text</c>. Un-enriched chunks embed exactly as before.
    /// </summary>
    public static Func<TextChunk, string> Default { get; } = chunk =>
        chunk.Enrichments?.ContextSummary is { Length: > 0 } summary
            ? summary + "\n\n" + chunk.Text
            : chunk.Text;

    /// <summary>Embeds only the original chunk text, ignoring any enrichment.</summary>
    public static Func<TextChunk, string> TextOnly { get; } = chunk => chunk.Text;
}
