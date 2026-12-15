namespace Cisharpai.Features.Chat;

/// <summary>
/// Default implementation of <see cref="ITokenCountingFeature"/> that delegates to an <see cref="ITokenCounter"/>.
/// </summary>
public sealed class TokenCountingFeature : ITokenCountingFeature
{
    private readonly ITokenCounter _counter;

    public TokenCountingFeature(ITokenCounter counter, bool isApproximate = false)
    {
        ArgumentNullException.ThrowIfNull(counter);
        _counter = counter;
        IsApproximate = isApproximate;
    }

    /// <inheritdoc />
    public bool IsApproximate { get; }

    /// <inheritdoc />
    public ValueTask<int> CountTokensAsync(string text, CancellationToken cancellationToken = default)
        => _counter.CountAsync(text, cancellationToken);
}
