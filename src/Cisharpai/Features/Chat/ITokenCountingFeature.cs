namespace Cisharpai.Features.Chat;

/// <summary>
/// Optional feature for counting tokens before sending a prompt.
/// Clients that support token counting register this feature in their <see cref="IFeatureCollection"/>.
/// </summary>
public interface ITokenCountingFeature
{
    /// <summary>
    /// Whether the token count is an approximation rather than exact.
    /// True when the underlying tokenizer does not match the model precisely
    /// (e.g. Azure AI Inference non-GPT models using tiktoken as a fallback).
    /// </summary>
    bool IsApproximate { get; }

    /// <summary>
    /// Counts the number of tokens in <paramref name="text"/> using the model's tokenizer.
    /// </summary>
    ValueTask<int> CountTokensAsync(string text, CancellationToken cancellationToken = default);
}
