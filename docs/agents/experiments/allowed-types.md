# AG-06d experiment · Bind a choice of CLR types

[#124](https://github.com/alkampfergit/cisharpai/issues/124) · [Phase 1 acceptance criteria](../phase-1.md#ag-06d-choose-one-of-several-allowed-clr-types) · [Intended caller experience](../phase-1.md#choose-one-of-several-output-classes)

**Finding.** A list of concrete CLR types is sufficient for the caller. Even when two classes have identical properties, a small model-facing wrapper can identify the selected class. The same binding function works at the root and on a specific `object` or base-class property. The domain classes require no attributes.

The example derives unique aliases from the supplied types and rejects collisions. A production schema must pair each alias with its own payload contract and explain the options to the model. Never resolve a CLR name from model text. The property converter is installed only on the chosen member of a private options copy. The unmodified options still produce a `JsonElement` for an ordinary `object` property.

## Reproduce the experiment

Create an empty folder outside the solution. Save the two blocks as `Probe.csproj` and `Program.cs`. With the .NET 10 SDK and both runtimes installed, run the following commands. The first restore needs access to the Microsoft System.Text.Json package for .NET 8. No API credentials, model calls or Cisharpai implementation are required.

```sh
dotnet build
dotnet bin/Debug/net8.0/Probe.dll
dotnet bin/Debug/net10.0/Probe.dll
```

Observed with SDK 10.0.404 and System.Text.Json 10.0.16 on the .NET 8 target. The .NET 10 target used the framework library.

```text
8.0.34 / 25 checks passed
10.0.15 / 25 checks passed
```

The probe covers individual schema exports, identical member shapes, both property orders, property-scoped converters, untrusted or duplicate tags, invalid payloads and invalid registrations. It does not construct the combined provider schema or implement the package validator. The read-only converter is an experiment for ordinary reflection-based record contracts. Use the existing structured error model and actual application serializer settings in the library.

### Probe.csproj

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFrameworks>net8.0;net10.0</TargetFrameworks>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <UseAppHost>false</UseAppHost>
  </PropertyGroup>
  <ItemGroup Condition="'$(TargetFramework)' == 'net8.0'">
    <PackageReference Include="System.Text.Json" Version="10.0.16"/>
  </ItemGroup>
</Project>
```

### Program.cs

```csharp
using System.Text.Json;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

var plain = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true,
    TypeInfoResolver = new DefaultJsonTypeInfoResolver()
};

Type[] allowed = [typeof(LookupOrder), typeof(CancelOrder)];
var root = new Selection<object>(allowed);
var operations = new Selection<Operation>([typeof(Find), typeof(Cancel)]);
var nested = new JsonSerializerOptions(plain)
{
    TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithAddedModifier(info =>
    {
        if (info.Type == typeof(OrderDecision))
            info.Properties.Single(p => p.Name == "action").CustomConverter = root;
        if (info.Type == typeof(Plan))
            info.Properties.Single(p => p.Name == "action").CustomConverter = operations;
    })
};

int count = 0;
void Check(bool ok)
{
    if (!ok) throw new Exception($"Check {count + 1} failed");
    count++;
}

void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { count++; return; }
    throw new Exception($"Expected {typeof(T).Name}");
}

foreach (var type in allowed)
{
    var schema = plain.GetJsonSchemaAsNode(type);
    Check(schema["properties"]!["orderId"]!["type"]!.GetValue<string>() == "string");
    Check(schema["required"]![0]!.GetValue<string>() == "orderId");
}

var lookup = """{"choice":"lookup_order","value":{"orderId":"42"}}""";
var cancel = """{"value":{"orderId":"42"},"choice":"cancel_order"}""";
using var first = JsonDocument.Parse(lookup);
using var second = JsonDocument.Parse(cancel);
Check(root.Bind(first.RootElement, plain) is LookupOrder("42"));
Check(root.Bind(second.RootElement, plain) is CancelOrder("42"));

foreach (var choice in new[] { lookup, cancel })
{
    string input = $$$"""{"summary":"ok","action":{{{choice}}}}""";
    var result = JsonSerializer.Deserialize<OrderDecision>(input, nested)!;
    Check(result.Summary == "ok");
    Check(choice == lookup ? result.Action is LookupOrder("42") : result.Action is CancelOrder("42"));
    Check(JsonSerializer.Deserialize<OrderDecision>(input, plain)!.Action is JsonElement);
}

var plan = JsonSerializer.Deserialize<Plan>(
    """{"action":{"value":{"orderId":"42"},"choice":"find"}}""", nested);
Check(plan?.Action is Find("42"));
Check(JsonSerializer.Deserialize<Plan>(
    """{"action":{"choice":"cancel","value":{"orderId":"42"}}}""", nested)?.Action is Cancel("42"));

foreach (var bad in new[]
{
    """{"value":{"orderId":"42"}}""",
    """{"choice":"lookup_order","choice":"cancel_order","value":{"orderId":"42"}}""",
    """{"choice":"System.IO.FileInfo","value":{"orderId":"42"}}""",
    """{"choice":"lookup_order","value":{"foo":1}}""",
    """{"choice":"lookup_order","value":{}}""",
    """{"choice":"lookup_order","value":{"orderId":1}}"""
})
{
    using var document = JsonDocument.Parse(bad);
    Reject<JsonException>(() => root.Bind(document.RootElement, plain));
}
Reject<ArgumentException>(() => new Selection<Operation>(allowed));
Reject<ArgumentException>(() => new Selection<object>([]));
Reject<ArgumentException>(() => new Selection<object>([typeof(Find), typeof(Find)]));
Reject<ArgumentException>(() => new Selection<object>([typeof(Operation)]));
Reject<ArgumentException>(() => new Selection<object>([typeof(List<>)]));
Console.WriteLine($"{Environment.Version} / {count} checks passed");

record LookupOrder(string OrderId);
record CancelOrder(string OrderId);
record OrderDecision(string Summary, object Action);
abstract record Operation;
record Find(string OrderId) : Operation;
record Cancel(string OrderId) : Operation;
record Plan(Operation Action);

sealed class Selection<T> : JsonConverter<T> where T : class
{
    private readonly Dictionary<string, Type> types = new(StringComparer.Ordinal);

    public Selection(Type[] allowed)
    {
        if (allowed.Length == 0) throw new ArgumentException("Empty choice");
        foreach (var type in allowed)
        {
            if (type.IsAbstract || type.ContainsGenericParameters || !typeof(T).IsAssignableFrom(type))
                throw new ArgumentException($"Unsupported type {type}");
            var id = JsonNamingPolicy.SnakeCaseLower.ConvertName(type.Name);
            if (!types.TryAdd(id, type)) throw new ArgumentException($"Duplicate choice {id}");
        }
    }

    public T Bind(JsonElement item, JsonSerializerOptions options)
    {
        if (item.ValueKind != JsonValueKind.Object || item.EnumerateObject().Count() != 2 ||
            !item.TryGetProperty("choice", out var tag) || tag.ValueKind != JsonValueKind.String ||
            !types.TryGetValue(tag.GetString()!, out var concrete) ||
            !item.TryGetProperty("value", out var payload))
            throw new JsonException("Invalid choice");

        return (T)(payload.Deserialize(concrete, options) ?? throw new JsonException("Missing value"));
    }

    public override T Read(ref Utf8JsonReader reader, Type target, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        return Bind(document.RootElement, options);
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        => throw new NotSupportedException("Read-only experiment");
}
```
