using Microsoft.ML.Tokenizers;

namespace Cisharpai.Azure.Common;

/// <summary>
/// Internal tiktoken-based token counter auto-registered by Azure DI extensions.
/// For advanced use (token slicing, index by count), install <c>Cisharpai.Rag.Tokenizers</c>.
/// </summary>
internal sealed class AzureTiktokenCounter : ITokenCounter
{
    private readonly Tokenizer _tokenizer;

    public AzureTiktokenCounter(string modelName)
    {
        _tokenizer = TiktokenTokenizer.CreateForModel(modelName);
    }

    public ValueTask<int> CountAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<int>(_tokenizer.CountTokens(text));
    }

    internal static ITokenCounter? TryCreate(string? modelName, bool fallbackToGpt4o = false)
    {
        try
        {
            return new AzureTiktokenCounter(modelName ?? "gpt-4o");
        }
        catch when (fallbackToGpt4o)
        {
            try { return new AzureTiktokenCounter("gpt-4o"); }
            catch { return null; }
        }
        catch
        {
            return null;
        }
    }
}
