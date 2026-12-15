using System;
using System.Diagnostics.CodeAnalysis;

namespace Cisharpai.Anthropic;

/// <summary>
/// Well-known Anthropic model identifiers.
/// </summary>
public static class AnthropicModels
{
    /// <summary>Chat / completion models.</summary>
    [SuppressMessage("Naming", "CA1707:Identifiers should not match keywords", Justification = "Model identifiers mirror official API model IDs")]
    public static class Chat
    {
        public const string ClaudeOpus5_5 = "claude-opus-5-5";
        public const string ClaudeSonnet5_5 = "claude-sonnet-5-5";
        public const string ClaudeHaiku5_5 = "claude-haiku-5-5";
        public const string ClaudeOpus5 = "claude-opus-5";
        public const string ClaudeSonnet5 = "claude-sonnet-5";
        public const string ClaudeOpus4_5 = "claude-opus-4-5-20251101";

        [Obsolete("Claude Sonnet 4.5 was retired on 2026-11-30. Use ClaudeSonnet5_5 instead.")]
        [SuppressMessage("Info Code Smell", "S1133:Do not forget to remove this deprecated code someday", Justification = "Kept for backward compatibility")]
        public const string ClaudeSonnet4_5 = "claude-sonnet-4-5-20250929";

        public const string ClaudeHaiku4_5 = "claude-haiku-4-5-20251001";
        public const string ClaudeSonnet4 = "claude-sonnet-4-20250514";
        public const string ClaudeHaiku4 = "claude-haiku-4-20250414";
        public const string ClaudeOpus3 = "claude-3-opus-20240229";
    }
}
