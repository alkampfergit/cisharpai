using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// Validates a JSON response against a schema before CLR binding.
/// Implementations must be stateless and thread-safe.
/// </summary>
public interface IOutputValidator
{
    /// <summary>
    /// Run schema-only preflight checks without an instance.
    /// Returns unsupported keywords, invalid references and
    /// structural problems. An empty list means the schema is valid
    /// for dispatch.
    /// </summary>
    IReadOnlyList<ValidationDiagnostic> Preflight(JsonNode schema);

    /// <summary>
    /// Validate the JSON response against the given schema.
    /// Returns an empty list when the response is valid.
    /// </summary>
    /// <param name="json">The raw JSON response from the model.</param>
    /// <param name="schema">The canonical schema to validate against.</param>
    /// <returns>
    /// Zero or more diagnostics. An empty list means the response
    /// conforms to the schema.
    /// </returns>
    IReadOnlyList<ValidationDiagnostic> Validate(JsonElement json, JsonNode schema);
}
