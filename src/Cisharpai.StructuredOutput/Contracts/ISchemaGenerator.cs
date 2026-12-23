using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// Generates a JSON Schema from a CLR type. Implementations must produce
/// an immutable schema snapshot: the caller may store and reuse it.
/// </summary>
public interface ISchemaGenerator
{
    /// <summary>
    /// Generate a JSON Schema for the given CLR type.
    /// </summary>
    /// <param name="type">The CLR type to generate a schema for.</param>
    /// <param name="options">
    /// Serializer options that control naming policy, converters and
    /// polymorphism metadata. The same instance must be used later for
    /// deserialization. Must not be made read-only by this call.
    /// </param>
    /// <returns>An immutable JSON Schema node.</returns>
    JsonNode GenerateSchema(Type type, JsonSerializerOptions? options = null);
}
