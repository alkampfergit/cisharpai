using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Cisharpai.Models;
using Cisharpai.Rag.Models;

namespace Cisharpai.Rag.Embeddings;

/// <summary>
/// Embeds chunks in bounded batches with optional concurrency, retry, and token-aware splitting.
/// Failed batches are reported but do not stop the run; cancellation and transport exceptions propagate.
/// </summary>
public sealed class BulkEmbeddingProcessor : IBulkEmbeddingProcessor
{
    private readonly IEmbeddingClient _client;
    private readonly BulkEmbeddingOptions _options;

    public BulkEmbeddingProcessor(IEmbeddingClient client, BulkEmbeddingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        _client = client;
        _options = (options ?? new BulkEmbeddingOptions()).Snapshot();
    }

    public IAsyncEnumerable<EmbeddingBatchResult> EmbedAsync(
        IEnumerable<TextChunk> chunks,
        IProgress<BulkEmbeddingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        return EmbedCoreAsync(AsAsync(chunks, cancellationToken), progress, cancellationToken);
    }

    public IAsyncEnumerable<EmbeddingBatchResult> EmbedAsync(
        IAsyncEnumerable<TextChunk> chunks,
        IProgress<BulkEmbeddingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        return EmbedCoreAsync(chunks, progress, cancellationToken);
    }

    private async IAsyncEnumerable<EmbeddingBatchResult> EmbedCoreAsync(
        IAsyncEnumerable<TextChunk> chunks,
        IProgress<BulkEmbeddingProgress>? progress,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (_options.MaxConcurrency <= 1)
        {
            await foreach (var result in EmbedSequentialAsync(chunks, progress, cancellationToken))
                yield return result;
        }
        else
        {
            await foreach (var result in EmbedConcurrentAsync(chunks, progress, cancellationToken))
                yield return result;
        }
    }

    private async IAsyncEnumerable<EmbeddingBatchResult> EmbedSequentialAsync(
        IAsyncEnumerable<TextChunk> chunks,
        IProgress<BulkEmbeddingProgress>? progress,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var enumerator = chunks.GetAsyncEnumerator(cancellationToken);
        long batchIndex = 0;
        int? expectedDimensions = _options.Dimensions;
        long totalChunksProcessed = 0;
        long failedBatches = 0;
        TextChunk? carryover = null;
        string? carryoverText = null;

        while (true)
        {
            List<TextChunk> batch;
            string[] composedTexts;
            (batch, composedTexts, carryover, carryoverText) = await CollectBatchAsync(enumerator, carryover, carryoverText, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (batch.Count == 0) yield break;

            var result = await ProcessBatchWithRetryAsync(batch, composedTexts, batchIndex, expectedDimensions, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            if (result.IsSuccess && expectedDimensions is null && result.Response.Embeddings.Count > 0)
                expectedDimensions = result.Response.Embeddings[0].Length;

            batchIndex++;
            totalChunksProcessed += batch.Count;
            if (!result.IsSuccess) failedBatches++;

            progress?.Report(new BulkEmbeddingProgress(batchIndex, totalChunksProcessed, failedBatches));
            yield return result;
        }
    }

    private async IAsyncEnumerable<EmbeddingBatchResult> EmbedConcurrentAsync(
        IAsyncEnumerable<TextChunk> chunks,
        IProgress<BulkEmbeddingProgress>? progress,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var channel = Channel.CreateUnbounded<EmbeddingBatchResult>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
        var dimensionState = new DimensionState(_options.Dimensions);

        // The producer must acquire a window slot before dispatching a batch and the consumer releases
        // it only after that batch has been handed to the caller. This bounds the number of dispatched
        // but not-yet-yielded batches - and therefore the channel plus the reordering buffer - to
        // MaxPendingBatches, regardless of corpus size or how far ahead completion order runs.
        // The head batch is always dispatched before any later one, so a full window can always drain.
        var windowSize = _options.EffectiveMaxPendingBatches;
        using var window = new SemaphoreSlim(windowSize, windowSize);
        var producerTask = ProduceAndProcessAsync(chunks, channel.Writer, dimensionState, window, linkedCts.Token);

        long completedBatches = 0;
        long totalChunksProcessed = 0;
        long failedBatches = 0;
        var buffer = new SortedDictionary<long, EmbeddingBatchResult>();
        long nextYieldIndex = 0;
        var consumerDone = false;

        try
        {
            await foreach (var result in channel.Reader.ReadAllAsync(cancellationToken))
            {
                buffer[result.BatchIndex] = result;
                while (buffer.Remove(nextYieldIndex, out var next))
                {
                    nextYieldIndex++;
                    completedBatches++;
                    totalChunksProcessed += next.Chunks.Count;
                    if (!next.IsSuccess) failedBatches++;
                    progress?.Report(new BulkEmbeddingProgress(completedBatches, totalChunksProcessed, failedBatches));
                    yield return next;
                    window.Release();
                }
            }
            consumerDone = true;
        }
        finally
        {
            if (!consumerDone)
                await linkedCts.CancelAsync().ConfigureAwait(false);
            try { await producerTask.ConfigureAwait(false); }
            catch (OperationCanceledException) when (linkedCts.IsCancellationRequested)
            {
                // Expected when the consumer breaks out early — cancellation is the normal shutdown path
            }
        }
    }

    private async Task ProduceAndProcessAsync(
        IAsyncEnumerable<TextChunk> chunks,
        ChannelWriter<EmbeddingBatchResult> writer,
        DimensionState dimensionState,
        SemaphoreSlim window,
        CancellationToken cancellationToken)
    {
        using var semaphore = new SemaphoreSlim(_options.MaxConcurrency);
        var tasks = new List<Task>();
        Exception? producerException = null;

        try
        {
            await using var enumerator = chunks.GetAsyncEnumerator(cancellationToken);
            long batchIndex = 0;
            TextChunk? carryover = null;
            string? carryoverText = null;

            while (true)
            {
                List<TextChunk> batch;
                string[] composedTexts;
                (batch, composedTexts, carryover, carryoverText) = await CollectBatchAsync(enumerator, carryover, carryoverText, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (batch.Count == 0) break;

                // Reserve a delivery slot before dispatching, so input is never read arbitrarily far
                // ahead of what the caller has actually consumed.
                await window.WaitAsync(cancellationToken).ConfigureAwait(false);
                await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
                var idx = batchIndex++;
                tasks.Add(ProcessAndWriteAsync(batch, composedTexts, idx, writer, semaphore, dimensionState, cancellationToken));
            }
        }
        catch (Exception ex)
        {
            producerException = ex;
        }
        finally
        {
            try
            {
                if (tasks.Count > 0)
                    await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                producerException ??= ex;
            }
            writer.TryComplete(producerException);
        }
    }

    private async Task ProcessAndWriteAsync(
        List<TextChunk> batch, string[] composedTexts, long batchIndex,
        ChannelWriter<EmbeddingBatchResult> writer,
        SemaphoreSlim semaphore,
        DimensionState dimensionState,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await ProcessBatchWithRetryAsync(
                batch, composedTexts, batchIndex, dimensionState.ExpectedDimensions, cancellationToken).ConfigureAwait(false);

            if (result.IsSuccess && result.Response.Embeddings.Count > 0)
                dimensionState.TrySetInferred(result.Response.Embeddings[0].Length);

            await writer.WriteAsync(result, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            semaphore.Release();
        }
    }

    private async Task<EmbeddingBatchResult> ProcessBatchWithRetryAsync(
        List<TextChunk> batch, string[] composedTexts, long batchIndex, int? expectedDimensions,
        CancellationToken cancellationToken)
    {
        var request = new EmbeddingRequest(
            composedTexts,
            Model: _options.Model,
            InputType: _options.InputType,
            Dimensions: _options.Dimensions,
            EncodingFormat: "float",
            IncludeRawResponse: _options.IncludeRawResponse,
            ExtraParameters: _options.ExtraParameters);
        var isTransient = _options.IsTransientError ?? DefaultIsTransient;

        var attempt = 0;
        while (true)
        {
            var response = await _client.GetEmbeddingsAsync(request, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            if (response.IsSuccess)
            {
                var error = Validate(response, batch.Count, expectedDimensions);
                if (error is not null)
                    response = response with { IsSuccess = false, ErrorMessage = error };
                else
                    expectedDimensions ??= response.Embeddings[0].Length;
            }

            if (response.IsSuccess)
            {
                var items = batch.Select((chunk, i) => new ChunkEmbedding(chunk, response.Embeddings[i])).ToArray();
                return new EmbeddingBatchResult(batchIndex, batch.AsReadOnly(), items, response);
            }

            if (attempt < _options.MaxRetries && isTransient(response))
            {
                var delay = ComputeRetryDelay(attempt);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                attempt++;
                continue;
            }

            return new EmbeddingBatchResult(batchIndex, batch.AsReadOnly(), Array.Empty<ChunkEmbedding>(), response);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Jitter for retry delay, not security-sensitive")]
    private TimeSpan ComputeRetryDelay(int attempt)
    {
        var baseMs = _options.RetryBaseDelay.TotalMilliseconds;
        var exponential = baseMs * Math.Pow(2, attempt);
        var jitter = Random.Shared.NextDouble() * exponential * 0.5;
        return TimeSpan.FromMilliseconds(exponential + jitter);
    }

    /// <summary>
    /// Default transient classification: any HTTP 429 or 5xx status code mentioned in the error message,
    /// plus the common throttling and server-error phrases providers return without a status code.
    /// </summary>
    public static bool DefaultIsTransient(EmbeddingResponse response)
    {
        if (response.IsSuccess) return false;
        var msg = response.ErrorMessage;
        if (string.IsNullOrEmpty(msg)) return false;
        return ContainsTransientStatusCode(msg) ||
               msg.Contains("rate limit", StringComparison.OrdinalIgnoreCase) ||
               msg.Contains("too many requests", StringComparison.OrdinalIgnoreCase) ||
               msg.Contains("throttl", StringComparison.OrdinalIgnoreCase) ||
               msg.Contains("internal server error", StringComparison.OrdinalIgnoreCase) ||
               msg.Contains("service unavailable", StringComparison.OrdinalIgnoreCase) ||
               msg.Contains("bad gateway", StringComparison.OrdinalIgnoreCase) ||
               msg.Contains("gateway timeout", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Scans for a standalone three-digit number that is an HTTP 429 or any 5xx status. Digit runs of a
    /// different length, or ones glued to a letter (a model name such as <c>embed-500d</c>), are skipped.
    /// </summary>
    private static bool ContainsTransientStatusCode(string message)
    {
        var index = 0;
        while (index < message.Length)
        {
            if (!char.IsAsciiDigit(message[index]))
            {
                index++;
                continue;
            }

            var start = index;
            while (index < message.Length && char.IsAsciiDigit(message[index])) index++;
            if (!IsStandaloneThreeDigitRun(message, start, index)) continue;

            var code = (message[start] - '0') * 100 + (message[start + 1] - '0') * 10 + (message[start + 2] - '0');
            if (code == 429 || code is >= 500 and <= 599) return true;
        }

        return false;
    }

    private static bool IsStandaloneThreeDigitRun(string message, int start, int end) =>
        end - start == 3
        && !(start > 0 && char.IsAsciiLetter(message[start - 1]))
        && !(end < message.Length && char.IsAsciiLetter(message[end]));

    private async Task<(List<TextChunk> Batch, string[] ComposedTexts, TextChunk? Carryover, string? CarryoverText)> CollectBatchAsync(
        IAsyncEnumerator<TextChunk> enumerator, TextChunk? carryover, string? carryoverText, CancellationToken cancellationToken)
    {
        var batch = new List<TextChunk>();
        var composed = new List<string>();
        long runningTokens = 0;

        if (carryover is not null)
        {
            batch.Add(carryover);
            var text = carryoverText ?? ComposeEmbeddingText(carryover);
            composed.Add(text);
            if (_options is { MaxBatchTokens: not null, TokenEstimator: not null })
                runningTokens += _options.TokenEstimator(text);
        }

        while (batch.Count < _options.MaxBatchItems)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hasMore = await enumerator.MoveNextAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (!hasMore) return (batch, composed.ToArray(), null, null);
            ValidateChunk(enumerator.Current);

            var embeddingText = ComposeEmbeddingText(enumerator.Current);

            if (_options is { MaxBatchTokens: not null, TokenEstimator: not null } && batch.Count > 0)
            {
                var tokens = _options.TokenEstimator(embeddingText);
                if (runningTokens + tokens > _options.MaxBatchTokens.Value)
                    return (batch, composed.ToArray(), enumerator.Current, embeddingText);
                runningTokens += tokens;
            }
            else if (_options is { MaxBatchTokens: not null, TokenEstimator: not null })
            {
                runningTokens += _options.TokenEstimator(embeddingText);
            }

            batch.Add(enumerator.Current);
            composed.Add(embeddingText);
        }

        return (batch, composed.ToArray(), null, null);
    }

    private string ComposeEmbeddingText(TextChunk chunk) =>
        _options.EmbeddingTextComposer(chunk)
        ?? throw new InvalidOperationException(
            $"{nameof(BulkEmbeddingOptions.EmbeddingTextComposer)} returned null for chunk {chunk.Index} of document '{chunk.DocumentId}'.");

    private static void ValidateChunk(TextChunk chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentException.ThrowIfNullOrWhiteSpace(chunk.DocumentId);
        ArgumentNullException.ThrowIfNull(chunk.Text);
        ArgumentOutOfRangeException.ThrowIfNegative(chunk.Index);
        chunk.Validate();
    }

    private static string? Validate(EmbeddingResponse response, int count, int? expectedDimensions)
    {
        if (response.Embeddings is null || response.Embeddings.Count != count)
        {
            if (response.Base64Embeddings is { Count: > 0 })
                return "Embedding response contains base64-encoded vectors. BulkEmbeddingProcessor requires float encoding; remove any ExtraParameters override of encoding_format.";
            return "Embedding response vector count does not match the submitted chunk count.";
        }
        foreach (var vector in response.Embeddings)
        {
            if (vector is null || vector.Length == 0)
                return "Embedding response contains an empty vector.";
            expectedDimensions ??= vector.Length;
            if (vector.Length != expectedDimensions)
                return "Embedding response vector dimensions are inconsistent with the requested dimensions or previous vectors.";
            if (vector.Any(value => !float.IsFinite(value)))
                return "Embedding response contains a non-finite vector value.";
        }
        return null;
    }

    private static async IAsyncEnumerable<TextChunk> AsAsync(
        IEnumerable<TextChunk> chunks,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        using var enumerator = chunks.GetEnumerator();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!enumerator.MoveNext()) yield break;
            cancellationToken.ThrowIfCancellationRequested();
            yield return enumerator.Current;
        }
    }

    private sealed class DimensionState
    {
        private readonly int? _configured;
        private int _inferred;

        public DimensionState(int? configured) => _configured = configured;

        public int? ExpectedDimensions
        {
            get
            {
                if (_configured is not null) return _configured;
                var inferred = Volatile.Read(ref _inferred);
                return inferred > 0 ? inferred : null;
            }
        }

        public void TrySetInferred(int dims) => Interlocked.CompareExchange(ref _inferred, dims, 0);
    }
}
