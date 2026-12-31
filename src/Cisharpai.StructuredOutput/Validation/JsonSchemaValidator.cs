using System.Text.Json;
using System.Text.Json.Nodes;
using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.StructuredOutput.Validation;

/// <summary>
/// Validates a JSON response against a JSON Schema using System.Text.Json.
/// Supports the keyword subset defined in <see cref="SupportedKeywords"/>.
/// Stateless and thread-safe.
/// </summary>
public sealed class JsonSchemaValidator : IOutputValidator
{
    private const int MaxDepth = 64;
    private const string TypeBoolean = "boolean";

    private readonly record struct ValidationContext(
        JsonNode SchemaRoot,
        List<ValidationDiagnostic> Diagnostics,
        HashSet<string> Resolving,
        int Depth)
    {
        public ValidationContext Descend() => this with { Depth = Depth + 1 };

        public ValidationContext DescendWithRef(string refValue) =>
            new(SchemaRoot, Diagnostics, [..Resolving, refValue], Depth + 1);

        public ValidationContext ForBranchDescend() =>
            new(SchemaRoot, [], Resolving, Depth + 1);
    }

    public IReadOnlyList<ValidationDiagnostic> Validate(JsonElement json, JsonNode schema)
    {
        ArgumentNullException.ThrowIfNull(schema);

        var diagnostics = new List<ValidationDiagnostic>();
        var rootObj = schema as JsonObject
            ?? throw new ArgumentException("Schema root must be a JSON object.", nameof(schema));

        var preflightIssues = PreflightCheck(rootObj);
        if (preflightIssues.Count > 0)
            return preflightIssues;

        var ctx = new ValidationContext(schema, diagnostics, [], 0);
        ValidateNode(json, rootObj, "", "", ctx);
        return diagnostics;
    }

    private static List<ValidationDiagnostic> PreflightCheck(JsonObject rootSchema)
    {
        var issues = new List<ValidationDiagnostic>();
        PreflightWalk(rootSchema, "", issues, [], 0);
        return issues;
    }

    private static void PreflightWalk(
        JsonNode node, string schemaPath, List<ValidationDiagnostic> issues,
        HashSet<string> resolving, int depth)
    {
        if (depth > MaxDepth)
        {
            issues.Add(new ValidationDiagnostic(
                schemaPath, "Schema exceeds maximum nesting depth.", schemaPath, null));
            return;
        }

        if (node is not JsonObject obj)
            return;

        CheckUnsupportedKeywords(obj, schemaPath, issues);

        if (obj.TryGetPropertyValue("$ref", out var refNode))
        {
            PreflightRef(obj, refNode, schemaPath, issues, resolving, depth);
            return;
        }

        PreflightChildren(obj, schemaPath, issues, resolving, depth);
    }

    private static void CheckUnsupportedKeywords(
        JsonObject obj, string schemaPath, List<ValidationDiagnostic> issues)
    {
        foreach (var key in obj.Select(p => p.Key).Where(k => !SupportedKeywords.IsRecognized(k)))
        {
            issues.Add(new ValidationDiagnostic(
                schemaPath,
                $"Unsupported keyword '{key}' is not recognized by the validator.",
                $"{schemaPath}/{EscapePointer(key)}",
                key));
        }
    }

    private static void PreflightRef(
        JsonObject obj, JsonNode? refNode, string schemaPath,
        List<ValidationDiagnostic> issues, HashSet<string> resolving, int depth)
    {
        var refValue = refNode?.GetValue<string>() ?? "";
        if (!refValue.StartsWith("#/", StringComparison.Ordinal) && refValue != "#")
        {
            issues.Add(new ValidationDiagnostic(
                schemaPath,
                $"External or non-local $ref '{refValue}' is not supported.",
                $"{schemaPath}/$ref",
                "$ref"));
            return;
        }

        if (resolving.Contains(refValue))
        {
            issues.Add(new ValidationDiagnostic(
                schemaPath,
                $"Non-progressing reference cycle detected at '{refValue}'.",
                $"{schemaPath}/$ref",
                "$ref"));
            return;
        }

        var root = FindRoot(obj);
        var resolved = ResolveLocalRef(root, refValue);
        if (resolved is null)
        {
            issues.Add(new ValidationDiagnostic(
                schemaPath,
                $"$ref '{refValue}' cannot be resolved in this schema.",
                $"{schemaPath}/$ref",
                "$ref"));
        }
        else
        {
            var tracking = new HashSet<string>(resolving) { refValue };
            PreflightWalk(resolved, schemaPath, issues, tracking, depth + 1);
        }
    }

    private static void PreflightChildren(
        JsonObject obj, string schemaPath, List<ValidationDiagnostic> issues,
        HashSet<string> resolving, int depth)
    {
        if (obj.TryGetPropertyValue("properties", out var props) && props is JsonObject propsObj)
        {
            foreach (var (name, value) in propsObj.Where(p => p.Value is not null))
                PreflightWalk(value!, $"{schemaPath}/properties/{EscapePointer(name)}", issues, resolving, depth + 1);
        }

        if (obj.TryGetPropertyValue("items", out var items) && items is not null)
            PreflightWalk(items, $"{schemaPath}/items", issues, resolving, depth + 1);

        if (obj.TryGetPropertyValue("anyOf", out var anyOfNode) && anyOfNode is JsonArray anyOfArr)
        {
            for (int i = 0; i < anyOfArr.Count; i++)
            {
                if (anyOfArr[i] is { } branch)
                    PreflightWalk(branch, $"{schemaPath}/anyOf/{i}", issues, resolving, depth + 1);
            }
        }

        if (obj.TryGetPropertyValue("additionalProperties", out var ap) && ap is JsonObject apObj)
            PreflightWalk(apObj, $"{schemaPath}/additionalProperties", issues, resolving, depth + 1);

        WalkDefinitionsPreflight(obj, "$defs", schemaPath, issues, resolving, depth);
        WalkDefinitionsPreflight(obj, "definitions", schemaPath, issues, resolving, depth);
    }

    private static void WalkDefinitionsPreflight(
        JsonObject obj, string keyword, string schemaPath,
        List<ValidationDiagnostic> issues, HashSet<string> resolving, int depth)
    {
        if (!obj.TryGetPropertyValue(keyword, out var defs) || defs is not JsonObject defsObj)
            return;

        foreach (var (name, value) in defsObj.Where(d => d.Value is not null))
            PreflightWalk(value!, $"{schemaPath}/{keyword}/{EscapePointer(name)}", issues, resolving, depth + 1);
    }

    private static void ValidateNode(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        ValidationContext ctx)
    {
        if (ctx.Depth > MaxDepth)
        {
            ctx.Diagnostics.Add(new ValidationDiagnostic(
                instancePath, "Validation exceeds maximum depth.", schemaPath, null));
            return;
        }

        if (schema.TryGetPropertyValue("$ref", out var refNode))
        {
            var refValue = refNode?.GetValue<string>() ?? "";
            if (ctx.Resolving.Contains(refValue))
                return;

            var resolved = ResolveLocalRef(ctx.SchemaRoot, refValue);
            if (resolved is JsonObject resolvedObj)
                ValidateNode(instance, resolvedObj, instancePath, schemaPath, ctx.DescendWithRef(refValue));
            return;
        }

        if (schema.TryGetPropertyValue("anyOf", out var anyOfNode) && anyOfNode is JsonArray anyOfArr)
        {
            ValidateAnyOf(instance, anyOfArr, instancePath, schemaPath, ctx);
            return;
        }

        ValidateType(instance, schema, instancePath, schemaPath, ctx.Diagnostics);
        ValidateEnum(instance, schema, instancePath, schemaPath, ctx.Diagnostics);
        ValidateConst(instance, schema, instancePath, schemaPath, ctx.Diagnostics);

        if (instance.ValueKind == JsonValueKind.Object)
        {
            ValidateRequired(instance, schema, instancePath, schemaPath, ctx.Diagnostics);
            ValidateProperties(instance, schema, instancePath, schemaPath, ctx);
            ValidateAdditionalProperties(instance, schema, instancePath, schemaPath, ctx.Diagnostics);
        }

        if (instance.ValueKind == JsonValueKind.Array)
            ValidateItems(instance, schema, instancePath, schemaPath, ctx);
    }

    private static void ValidateType(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!schema.TryGetPropertyValue("type", out var typeNode) || typeNode is null)
            return;

        var expectedType = typeNode.GetValue<string>();
        var actual = MapJsonValueKind(instance.ValueKind);

        if (expectedType == "integer")
        {
            if (instance.ValueKind != JsonValueKind.Number || !IsInteger(instance))
            {
                diagnostics.Add(new ValidationDiagnostic(
                    instancePath,
                    $"Expected {expectedType}, got {actual}.",
                    $"{schemaPath}/type",
                    "type"));
            }
            return;
        }

        if (expectedType == "number")
        {
            if (instance.ValueKind != JsonValueKind.Number)
            {
                diagnostics.Add(new ValidationDiagnostic(
                    instancePath,
                    $"Expected {expectedType}, got {actual}.",
                    $"{schemaPath}/type",
                    "type"));
            }
            return;
        }

        if (expectedType == TypeBoolean)
        {
            if (instance.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                diagnostics.Add(new ValidationDiagnostic(
                    instancePath,
                    $"Expected {expectedType}, got {actual}.",
                    $"{schemaPath}/type",
                    "type"));
            }
            return;
        }

        var expectedKind = MapTypeToValueKind(expectedType);
        if (expectedKind is not null && instance.ValueKind != expectedKind.Value)
        {
            diagnostics.Add(new ValidationDiagnostic(
                instancePath,
                $"Expected {expectedType}, got {actual}.",
                $"{schemaPath}/type",
                "type"));
        }
    }

    private static void ValidateEnum(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!schema.TryGetPropertyValue("enum", out var enumNode) || enumNode is not JsonArray enumArr)
            return;

        var instanceJson = instance.GetRawText();
        bool found = enumArr.Any(e =>
        {
            if (e is null)
                return instance.ValueKind == JsonValueKind.Null;
            return e.ToJsonString() == instanceJson
                || (instance.ValueKind == JsonValueKind.String
                    && e is JsonValue v
                    && v.TryGetValue<string>(out var s)
                    && s == instance.GetString());
        });

        if (!found)
        {
            var display = instance.ValueKind == JsonValueKind.String
                ? $"'{instance.GetString()}'"
                : instanceJson;
            diagnostics.Add(new ValidationDiagnostic(
                instancePath,
                $"Value {display} is not one of the allowed enum values.",
                $"{schemaPath}/enum",
                "enum"));
        }
    }

    private static void ValidateConst(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!schema.TryGetPropertyValue("const", out var constNode))
            return;

        var instanceJson = instance.GetRawText();
        bool match;
        if (constNode is null)
        {
            match = instance.ValueKind == JsonValueKind.Null;
        }
        else
        {
            match = constNode.ToJsonString() == instanceJson
                || (instance.ValueKind == JsonValueKind.String
                    && constNode is JsonValue v
                    && v.TryGetValue<string>(out var s)
                    && s == instance.GetString());
        }

        if (!match)
        {
            var display = instance.ValueKind == JsonValueKind.String
                ? $"'{instance.GetString()}'"
                : instanceJson;
            diagnostics.Add(new ValidationDiagnostic(
                instancePath,
                $"Value {display} does not match the required const.",
                $"{schemaPath}/const",
                "const"));
        }
    }

    private static void ValidateRequired(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!schema.TryGetPropertyValue("required", out var reqNode) || reqNode is not JsonArray reqArr)
            return;

        foreach (var req in reqArr)
        {
            var propName = req?.GetValue<string>();
            if (propName is null) continue;

            if (!instance.TryGetProperty(propName, out _))
            {
                diagnostics.Add(new ValidationDiagnostic(
                    instancePath,
                    $"Required property '{propName}' is missing.",
                    $"{schemaPath}/required",
                    "required"));
            }
        }
    }

    private static void ValidateProperties(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        ValidationContext ctx)
    {
        if (!schema.TryGetPropertyValue("properties", out var propsNode) || propsNode is not JsonObject propsObj)
            return;

        foreach (var (name, propSchema) in propsObj.Where(p => p.Value is not null))
        {
            if (!instance.TryGetProperty(name, out var propValue))
                continue;

            if (propSchema is not JsonObject propSchemaObj)
                continue;

            ValidateNode(
                propValue, propSchemaObj,
                $"{instancePath}/{EscapePointer(name)}",
                $"{schemaPath}/properties/{EscapePointer(name)}",
                ctx.Descend());
        }
    }

    private static void ValidateAdditionalProperties(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!schema.TryGetPropertyValue("additionalProperties", out var apNode))
            return;

        if (apNode is JsonValue apVal && !apVal.GetValue<bool>())
        {
            var defined = schema.TryGetPropertyValue("properties", out var propsNode)
                && propsNode is JsonObject propsObj
                ? propsObj.Select(p => p.Key).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);

            var extras = instance.EnumerateObject()
                .Select(p => p.Name)
                .Where(name => !defined.Contains(name));

            foreach (var name in extras)
            {
                diagnostics.Add(new ValidationDiagnostic(
                    $"{instancePath}/{EscapePointer(name)}",
                    $"Additional property '{name}' is not allowed.",
                    $"{schemaPath}/additionalProperties",
                    "additionalProperties"));
            }
        }
    }

    private static void ValidateItems(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        ValidationContext ctx)
    {
        if (!schema.TryGetPropertyValue("items", out var itemsNode) || itemsNode is not JsonObject itemsObj)
            return;

        int index = 0;
        foreach (var element in instance.EnumerateArray())
        {
            ValidateNode(
                element, itemsObj,
                $"{instancePath}/{index}",
                $"{schemaPath}/items",
                ctx.Descend());
            index++;
        }
    }

    private static void ValidateAnyOf(
        JsonElement instance, JsonArray anyOfArr,
        string instancePath, string schemaPath,
        ValidationContext ctx)
    {
        if (IsNullableAnyOf(anyOfArr) && instance.ValueKind == JsonValueKind.Null)
            return;

        var branchErrors = new List<List<ValidationDiagnostic>>();
        for (int i = 0; i < anyOfArr.Count; i++)
        {
            if (anyOfArr[i] is not JsonObject branchSchema)
                continue;

            if (IsNullBranch(branchSchema))
                continue;

            var branchCtx = ctx.ForBranchDescend();
            ValidateNode(
                instance, branchSchema,
                instancePath, $"{schemaPath}/anyOf/{i}",
                branchCtx);

            if (branchCtx.Diagnostics.Count == 0)
                return;

            branchErrors.Add(branchCtx.Diagnostics);
        }

        ctx.Diagnostics.Add(new ValidationDiagnostic(
            instancePath,
            "Value does not match any branch in anyOf.",
            $"{schemaPath}/anyOf",
            "anyOf"));
    }

    private static bool IsNullableAnyOf(JsonArray anyOfArr)
    {
        return anyOfArr.Any(branch =>
            branch is JsonObject obj
            && obj.TryGetPropertyValue("type", out var t)
            && t is JsonValue tv
            && tv.GetValue<string>() == "null");
    }

    private static bool IsNullBranch(JsonObject schema)
    {
        return schema.TryGetPropertyValue("type", out var t)
            && t is JsonValue tv
            && tv.GetValue<string>() == "null";
    }

    private static JsonNode? ResolveLocalRef(JsonNode root, string refPath)
    {
        if (refPath == "#")
            return root;

        if (!refPath.StartsWith("#/", StringComparison.Ordinal))
            return null;

        var segments = refPath[2..].Split('/');
        JsonNode? current = root;
        foreach (var rawSegment in segments)
        {
            var segment = UnescapePointer(rawSegment);
            if (current is JsonObject obj)
            {
                if (!obj.TryGetPropertyValue(segment, out current))
                    return null;
            }
            else if (current is JsonArray arr && int.TryParse(segment, out var idx) && idx < arr.Count)
            {
                current = arr[idx];
            }
            else
            {
                return null;
            }
        }
        return current;
    }

    private static JsonNode FindRoot(JsonNode node)
    {
        var current = node;
        while (current.Parent is not null)
            current = current.Parent;
        return current;
    }

    private static bool IsInteger(JsonElement element)
    {
        if (element.TryGetInt64(out _))
            return true;

        if (!element.TryGetDecimal(out var d))
            return false;

        return d == decimal.Truncate(d);
    }

    private static string MapJsonValueKind(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "array",
        JsonValueKind.String => "string",
        JsonValueKind.Number => "number",
        JsonValueKind.True => TypeBoolean,
        JsonValueKind.False => TypeBoolean,
        JsonValueKind.Null => "null",
        _ => "undefined"
    };

    private static JsonValueKind? MapTypeToValueKind(string type) => type switch
    {
        "object" => JsonValueKind.Object,
        "array" => JsonValueKind.Array,
        "string" => JsonValueKind.String,
        TypeBoolean => null, // handled via True/False
        "null" => JsonValueKind.Null,
        _ => null
    };

    private static string EscapePointer(string segment)
    {
        return segment.Replace("~", "~0").Replace("/", "~1");
    }

    private static string UnescapePointer(string segment)
    {
        return segment.Replace("~1", "/").Replace("~0", "~");
    }
}
