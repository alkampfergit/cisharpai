using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;

namespace Cisharpai.StructuredOutput;

public static class SchemaExporter
{
    public static JsonNode GetJsonSchema<T>(JsonSerializerOptions? options = null)
    {
        return GetJsonSchema(typeof(T), options);
    }

    public static JsonNode GetJsonSchema(Type type, JsonSerializerOptions? options = null)
    {
        options = EnsureResolver(options);
        return JsonSchemaExporter.GetJsonSchemaAsNode(options, type);
    }

    private static JsonSerializerOptions EnsureResolver(JsonSerializerOptions? options)
    {
        if (options is null)
            return JsonSerializerOptions.Default;

        if (options.TypeInfoResolver is not null)
            return options;

        var copy = new JsonSerializerOptions(options)
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver()
        };
        return copy;
    }
}
