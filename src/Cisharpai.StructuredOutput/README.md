# Cisharpai.StructuredOutput

Provider-independent JSON Schema export and typed deserialization for structured LLM output.

Uses `System.Text.Json`'s `JsonSchemaExporter` to generate JSON Schemas from .NET types at runtime.
The exported schema describes the .NET type faithfully; provider-specific adaptation
(e.g. OpenAI Structured Outputs strict-mode constraints) is planned for later phases.

## Target Frameworks

- **.NET 10**: uses the framework-bundled `System.Text.Json` (no extra NuGet dependency).
- **.NET 8**: references the `System.Text.Json` 10.0.x NuGet package for `JsonSchemaExporter` support.

## Quick Start

```csharp
using System.Text.Json;
using System.Text.Json.Nodes;
using Cisharpai.StructuredOutput;

// Export a JSON Schema from a .NET type
var schema = SchemaExporter.GetJsonSchema<MyModel>();
var schemaJson = schema.ToJsonString();

// The exported schema describes the type for inspection or storage.
// Provider-specific adaptation (e.g. for strict-mode JSON schema features)
// will be handled by later integration work.
```

## Notes

- `JsonOutputOptions` defaults to `Strict = true`. The raw `SchemaExporter` output
  may not satisfy all provider strict-mode constraints (e.g. `additionalProperties: false`
  on every object). Provider-compatible schema transformation is later work.
- `SchemaExporter` always copies `JsonSerializerOptions` to prevent the internal
  `JsonSchemaExporter` from making caller-owned mutable options read-only.
  When no `TypeInfoResolver` is set, the copy also adds a `DefaultJsonTypeInfoResolver`.
