using Cisharpai.Rag.Models;

namespace Cisharpai.Tests.Rag.Enrichment;

internal static class ChunkTestHelpers
{
    internal static async IAsyncEnumerable<TextChunk> ToAsync(IEnumerable<TextChunk> chunks)
    {
        await Task.Yield();
        foreach (var chunk in chunks) yield return chunk;
    }

    internal static async Task<List<TextChunk>> Collect(IAsyncEnumerable<TextChunk> source)
    {
        var results = new List<TextChunk>();
        await foreach (var chunk in source) results.Add(chunk);
        return results;
    }
}
