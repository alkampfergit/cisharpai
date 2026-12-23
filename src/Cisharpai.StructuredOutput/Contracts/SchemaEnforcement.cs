namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// How the caller wants the model's JSON output to be enforced.
/// </summary>
public enum SchemaEnforcement
{
    /// <summary>
    /// Require the provider's strict JSON Schema enforcement.
    /// Fail closed if the provider cannot guarantee strict compliance.
    /// </summary>
    Strict,

    /// <summary>
    /// Ask the provider for JSON mode (json_object) and validate the
    /// response locally against the schema.
    /// </summary>
    JsonMode,

    /// <summary>
    /// Include the expected structure in the prompt, use ordinary chat
    /// completion and validate entirely on the client side.
    /// </summary>
    Prompt,

    /// <summary>
    /// Choose the strongest compatible path from the modes the caller
    /// permits. Resolve before dispatch.
    /// </summary>
    Auto
}
