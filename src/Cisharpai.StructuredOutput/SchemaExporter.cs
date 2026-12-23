using System.Text.Json;
using System.Text.Json.Nodes;
using Cisharpai.StructuredOutput.Generation;

namespace Cisharpai.StructuredOutput;

public static class SchemaExporter
{
    public static JsonNode GetJsonSchema<T>(JsonSerializerOptions? options = null)
    {
        return GetJsonSchema(typeof(T), options);
    }

    public static JsonNode GetJsonSchema(Type type, JsonSerializerOptions? options = null)
    {
        return JsonSchemaGenerator.ExportSchemaRaw(type, options);
    }
}
