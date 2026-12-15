namespace Cisharpai.Anthropic.Models;

internal sealed class AnthropicTokenCountRequest
{
    public string Model { get; set; } = string.Empty;

    public List<AnthropicMessage> Messages { get; set; } = [];
}
