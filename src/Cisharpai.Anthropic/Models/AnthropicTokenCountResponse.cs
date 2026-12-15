using System.Text.Json.Serialization;

namespace Cisharpai.Anthropic.Models;

internal sealed class AnthropicTokenCountResponse
{
    [JsonPropertyName("input_tokens")]
    public int InputTokens { get; set; }
}
