# Cisharpai.StructuredOutput

Provider-independent JSON Schema export and typed deserialization for structured LLM output.

Uses `System.Text.Json`'s `JsonSchemaExporter` to generate JSON Schemas from .NET types at runtime,
which can then be passed to any LLM provider's structured output / JSON schema mode.

## Target Frameworks

- **.NET 10**: uses the framework-bundled `System.Text.Json` (no extra NuGet dependency).
- **.NET 8**: references the `System.Text.Json` NuGet package (9.0.x) for `JsonSchemaExporter` support.

## Quick Start

```csharp
using System.Text.Json;
using System.Text.Json.Schema;

// Export a JSON Schema from a .NET type
var options = JsonSerializerOptions.Default;
var schema = JsonSchemaExporter.GetJsonSchemaAsNode(options, typeof(MyModel));

// Use it with any Cisharpai chat client's JSON output feature
var jsonOptions = new JsonOutputOptions(
    Mode: JsonOutputMode.JsonSchema,
    SchemaName: "my_model",
    JsonSchema: schema.ToJsonString());
```
