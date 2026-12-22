using System.Runtime.CompilerServices;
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

internal sealed class CountingAsyncEnumerable : IAsyncEnumerable<TextChunk>
{
    private readonly TextChunk[] _chunks;
    private int _readCount;
    private int _disposed;

    public CountingAsyncEnumerable(TextChunk[] chunks) => _chunks = chunks;

    public int ReadCount => Volatile.Read(ref _readCount);
    public bool Disposed => Volatile.Read(ref _disposed) > 0;

    public IAsyncEnumerator<TextChunk> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
        new Enumerator(this, cancellationToken);

    private sealed class Enumerator(CountingAsyncEnumerable parent, CancellationToken token) : IAsyncEnumerator<TextChunk>
    {
        private int _index = -1;

        public TextChunk Current => parent._chunks[_index];

        public ValueTask<bool> MoveNextAsync()
        {
            token.ThrowIfCancellationRequested();
            _index++;
            if (_index >= parent._chunks.Length) return new(false);
            Interlocked.Increment(ref parent._readCount);
            return new(true);
        }

        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref parent._disposed);
            return default;
        }
    }
}
