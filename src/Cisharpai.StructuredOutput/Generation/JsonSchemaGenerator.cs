using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;
using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.StructuredOutput.Generation;

internal sealed class JsonSchemaGenerator : ISchemaGenerator
{
    public JsonNode GenerateSchema(Type type, JsonSerializerOptions? options = null)
    {
        return ExportSchema(type, options);
    }

    internal static JsonNode ExportSchema(Type type, JsonSerializerOptions? options)
    {
        var exportOptions = PrepareOptions(options);
        try
        {
            return JsonSchemaExporter.GetJsonSchemaAsNode(exportOptions, type);
        }
        catch (InvalidOperationException ex) when (IsUnsupportedConverterException(ex))
        {
            throw new NotSupportedException(
                $"Type '{type.FullName}' contains a converter or shape that the JSON schema exporter cannot introspect.",
                ex);
        }
    }

    private static JsonSerializerOptions PrepareOptions(JsonSerializerOptions? options)
    {
        if (options is null)
            return JsonSerializerOptions.Default;

        var copy = new JsonSerializerOptions(options);
        if (copy.TypeInfoResolver is null)
            copy.TypeInfoResolver = new DefaultJsonTypeInfoResolver();
        return copy;
    }

    private static bool IsUnsupportedConverterException(InvalidOperationException ex)
    {
        return ex.Message.Contains("converter", StringComparison.OrdinalIgnoreCase)
            || ex.Message.Contains("not supported", StringComparison.OrdinalIgnoreCase)
            || ex.Message.Contains("schema", StringComparison.OrdinalIgnoreCase);
    }
}
