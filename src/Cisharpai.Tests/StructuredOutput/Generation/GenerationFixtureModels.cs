using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Cisharpai.Tests.StructuredOutput.Generation;

public sealed record RenameIgnoreFixture(
    string OriginalName,
    [property: JsonPropertyName("renamed")] string RenamedField,
    [property: JsonIgnore] string IgnoredField);

public sealed record NestedArrayFixture(
    string Label,
    IReadOnlyList<IReadOnlyList<int>> Matrix);

public sealed record MultiAddressHolder(
    string Name,
    SharedAddress Shipping,
    SharedAddress Billing,
    SharedAddress? Returns);

public sealed record SharedAddress(
    string Street,
    string City);

public enum Priority { Low, Medium, High, Critical }

public sealed record TaskWithPriority(
    string Title,
    Priority Level);

public sealed record UnsupportedConverterRoot(
    [property: JsonConverter(typeof(OpaqueConverter))] string Payload);

public sealed record HasUnsupportedNestedMember(
    string Name,
    OpaqueMember Nested);

[JsonConverter(typeof(OpaqueNestedConverter))]
public sealed record OpaqueMember(int Value);

public sealed record SupportedConverterControl(
    string Name,
    Priority Level);

public class OpaqueConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.GetString();
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(value)));
    }
}

public class OpaqueNestedConverter : JsonConverter<OpaqueMember>
{
    public override OpaqueMember? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new OpaqueMember(reader.GetInt32());
    }

    public override void Write(Utf8JsonWriter writer, OpaqueMember value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value.Value);
    }
}

public sealed record WrapperWithUnsupported(string Name, UnsupportedConverterRoot Inner);

public sealed record IgnoredOpaqueFixture(
    string Name,
    [property: JsonIgnore] OpaqueMember Hidden);

#pragma warning disable S2094
public class DerivedEnumConverter : JsonStringEnumConverter;
#pragma warning restore S2094

public sealed record DerivedEnumConverterFixture(
    string Name,
    [property: JsonConverter(typeof(DerivedEnumConverter))] Priority Level);

public sealed record UnresolvablePayload(string Data);

public sealed record AsyncEnumerableHolder(
    string Name,
    IAsyncEnumerable<OpaqueMember> Items);

public class FailingConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert == typeof(string);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        throw new InvalidOperationException("Factory configuration error");
    }
}

public sealed record FailingFactoryFixture(
    [property: JsonConverter(typeof(FailingConverterFactory))] string Payload);

public sealed record SpoofedNamespaceConverterFixture(
    [property: JsonConverter(typeof(System.Text.Json.Fake.SpoofedNamespaceConverter))] string Payload);

public sealed record BuiltInConverterControl(string Name, int Count);

public sealed class SchemaWordThrowingResolver : IJsonTypeInfoResolver
{
    private readonly Type _failType;
    private readonly DefaultJsonTypeInfoResolver _inner = new();

    public SchemaWordThrowingResolver(Type failType) => _failType = failType;

    public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options)
    {
        if (type == _failType)
            throw new InvalidOperationException(
                "Required member with no setter cannot produce a schema for this type");
        return _inner.GetTypeInfo(type, options);
    }
}
