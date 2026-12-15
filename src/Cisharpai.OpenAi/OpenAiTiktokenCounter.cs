using Microsoft.ML.Tokenizers;

namespace Cisharpai.OpenAi;

/// <summary>
/// Internal tiktoken-based token counter auto-registered by OpenAI DI extensions.
/// For advanced use (token slicing, index by count), install <c>Cisharpai.Rag.Tokenizers</c>.
/// </summary>
internal sealed class OpenAiTiktokenCounter : ITokenCounter
{
    private readonly Tokenizer _tokenizer;

    public OpenAiTiktokenCounter(string modelName)
    {
        _tokenizer = TiktokenTokenizer.CreateForModel(modelName);
    }

    public ValueTask<int> CountAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<int>(_tokenizer.CountTokens(text));
    }

    internal static ITokenCounter? TryCreate(string? modelName)
    {
        if (modelName is null) return null;

        try
        {
            return new OpenAiTiktokenCounter(modelName);
        }
        catch
        {
            return null;
        }
    }
}
