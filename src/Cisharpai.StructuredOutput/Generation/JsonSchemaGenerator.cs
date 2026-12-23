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
        var exportOptions = PrepareOptions(options);
        ValidateContract(type, exportOptions, []);
        return JsonSchemaExporter.GetJsonSchemaAsNode(exportOptions, type);
    }

    internal static JsonNode ExportSchemaRaw(Type type, JsonSerializerOptions? options)
    {
        var exportOptions = PrepareOptions(options);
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

    private static void ValidateContract(Type type, JsonSerializerOptions options, HashSet<Type> visited)
    {
        if (!visited.Add(type))
            return;

        var typeInfo = options.GetTypeInfo(type);

        if (HasOpaqueConverter(typeInfo, type, options))
        {
            throw new NotSupportedException(
                $"Type '{type.FullName}' has a custom converter that cannot be introspected for JSON schema generation.");
        }

        if (typeInfo.Kind == JsonTypeInfoKind.Object)
        {
            ValidateObjectProperties(type, typeInfo, options, visited);
        }
        else if (typeInfo.Kind is JsonTypeInfoKind.Enumerable or JsonTypeInfoKind.Dictionary)
        {
            ValidateElementTypes(type, options, visited);
        }
    }

    private static void ValidateObjectProperties(
        Type type, JsonTypeInfo typeInfo, JsonSerializerOptions options, HashSet<Type> visited)
    {
        foreach (var prop in typeInfo.Properties)
        {
            if (prop.Get is null && prop.Set is null)
                continue;

            var ignoreAttrs = prop.AttributeProvider?.GetCustomAttributes(typeof(JsonIgnoreAttribute), true);
            if (ignoreAttrs is { Length: > 0 })
            {
                var ignoreAttr = (JsonIgnoreAttribute)ignoreAttrs[0];
                if (ignoreAttr.Condition == JsonIgnoreCondition.Always)
                    continue;
            }

            if (prop.CustomConverter is not null
                && !IsSupportedConverter(prop.CustomConverter, prop.PropertyType, options))
            {
                throw new NotSupportedException(
                    $"Type '{type.FullName}', member '{prop.Name}' has a custom converter that cannot be introspected for JSON schema generation.");
            }

            var propTypeInfo = options.GetTypeInfo(prop.PropertyType);
            if (HasOpaqueConverter(propTypeInfo, prop.PropertyType, options))
            {
                throw new NotSupportedException(
                    $"Type '{type.FullName}', member '{prop.Name}' (type '{prop.PropertyType.FullName}') has a custom converter that cannot be introspected for JSON schema generation.");
            }

            ValidateContract(prop.PropertyType, options, visited);
        }
    }

    private static void ValidateElementTypes(Type type, JsonSerializerOptions options, HashSet<Type> visited)
    {
        if (type.IsArray)
        {
            var elementType = type.GetElementType();
            if (elementType is not null)
                ValidateContract(elementType, options, visited);
            return;
        }

        var interfaces = type.IsInterface && type.IsGenericType
            ? type.GetInterfaces().Append(type)
            : (IEnumerable<Type>)type.GetInterfaces();

        foreach (var iface in interfaces)
        {
            if (!iface.IsGenericType) continue;
            var genDef = iface.GetGenericTypeDefinition();
            var args = iface.GetGenericArguments();

            if (genDef == typeof(IDictionary<,>))
            {
                ValidateContract(args[1], options, visited);
            }
            else if (genDef == typeof(IEnumerable<>))
            {
                ValidateContract(args[0], options, visited);
            }
        }
    }

    private static bool HasOpaqueConverter(JsonTypeInfo typeInfo, Type type, JsonSerializerOptions options)
    {
        return typeInfo.Kind == JsonTypeInfoKind.None
            && !IsSupportedConverter(typeInfo.Converter, type, options);
    }

    private static bool IsSupportedConverter(JsonConverter converter, Type targetType, JsonSerializerOptions options)
    {
        var effective = ResolveEffectiveConverter(converter, targetType, options);
        return IsInBuiltInNamespace(effective);
    }

    private static JsonConverter ResolveEffectiveConverter(
        JsonConverter converter, Type targetType, JsonSerializerOptions options)
    {
        if (converter is JsonConverterFactory factory && factory.CanConvert(targetType))
        {
            try
            {
                var created = factory.CreateConverter(targetType, options);
                if (created is not null)
                    return created;
            }
            catch
            {
                // Factory couldn't create a converter; fall through
            }
        }

        return converter;
    }

    private static bool IsInBuiltInNamespace(JsonConverter converter)
    {
        var ns = converter.GetType().Namespace;
        return ns is not null
            && ns.StartsWith("System.Text.Json", StringComparison.Ordinal);
    }
}
