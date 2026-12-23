using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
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
        ValidateContract(type, exportOptions);
        return JsonSchemaExporter.GetJsonSchemaAsNode(exportOptions, type);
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

    private static void ValidateContract(Type type, JsonSerializerOptions options)
    {
        var typeInfo = options.GetTypeInfo(type);

        if (HasOpaqueConverter(typeInfo))
        {
            throw new NotSupportedException(
                $"Type '{type.FullName}' has a custom converter that cannot be introspected for JSON schema generation.");
        }

        if (typeInfo.Kind != JsonTypeInfoKind.Object)
            return;

        foreach (var prop in typeInfo.Properties)
        {
            if (prop.CustomConverter is not null && !IsBuiltInConverter(prop.CustomConverter))
            {
                throw new NotSupportedException(
                    $"Type '{type.FullName}', member '{prop.Name}' has a custom converter that cannot be introspected for JSON schema generation.");
            }

            var propTypeInfo = options.GetTypeInfo(prop.PropertyType);
            if (HasOpaqueConverter(propTypeInfo))
            {
                throw new NotSupportedException(
                    $"Type '{type.FullName}', member '{prop.Name}' (type '{prop.PropertyType.FullName}') has a custom converter that cannot be introspected for JSON schema generation.");
            }
        }
    }

    private static bool HasOpaqueConverter(JsonTypeInfo typeInfo)
    {
        return typeInfo.Kind == JsonTypeInfoKind.None
            && !IsBuiltInConverter(typeInfo.Converter);
    }

    private static bool IsBuiltInConverter(JsonConverter converter)
    {
        var ns = converter.GetType().Namespace;
        return ns is not null
            && ns.StartsWith("System.Text.Json", StringComparison.Ordinal);
    }
}
