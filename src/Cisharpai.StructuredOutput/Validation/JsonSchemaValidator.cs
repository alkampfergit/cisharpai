using System.Numerics;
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
        public ValidationContext DescendProgressing() =>
            new(SchemaRoot, Diagnostics, [], Depth + 1);

        public ValidationContext DescendWithRef(string refValue) =>
            new(SchemaRoot, Diagnostics, [..Resolving, refValue], Depth + 1);

        public ValidationContext ForBranchDescend() =>
            new(SchemaRoot, [], Resolving, Depth + 1);
    }

    public IReadOnlyList<ValidationDiagnostic> Preflight(JsonNode schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        if (schema is not JsonObject rootObj)
            return [new ValidationDiagnostic("", "Schema root must be a JSON object.", "", null)];
        return PreflightCheck(rootObj);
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
        var checkedRefs = new HashSet<string>();
        PreflightWalk(rootSchema, "", issues, [], checkedRefs, 0);
        return issues;
    }

    private static void PreflightWalk(
        JsonNode node, string schemaPath, List<ValidationDiagnostic> issues,
        HashSet<string> resolving, HashSet<string> checkedRefs, int depth)
    {
        if (depth > MaxDepth)
        {
            issues.Add(new ValidationDiagnostic(
                schemaPath, "Schema exceeds maximum nesting depth.", schemaPath, null));
            return;
        }

        if (node is not JsonObject obj)
        {
            issues.Add(new ValidationDiagnostic(
                schemaPath,
                "Schema node must be a JSON object.",
                schemaPath,
                null));
            return;
        }

        CheckUnsupportedKeywords(obj, schemaPath, issues);

        if (obj.TryGetPropertyValue("$ref", out var refNode))
            PreflightRef(obj, refNode, schemaPath, issues, resolving, checkedRefs, depth);

        PreflightChildren(obj, schemaPath, issues, resolving, checkedRefs, depth);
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
        List<ValidationDiagnostic> issues, HashSet<string> resolving,
        HashSet<string> checkedRefs, int depth)
    {
        if (refNode is not JsonValue refVal || !refVal.TryGetValue<string>(out var refValue) || refValue is null)
        {
            issues.Add(new ValidationDiagnostic(
                schemaPath,
                "$ref must be a string.",
                $"{schemaPath}/$ref",
                "$ref"));
            return;
        }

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

        if (resolving.Count == 0 && checkedRefs.Contains(refValue))
            return;

        var root = FindRoot(obj);
        var resolved = ResolveLocalRef(root, refValue);
        if (resolved is null)
        {
            issues.Add(new ValidationDiagnostic(
                schemaPath,
                $"$ref '{refValue}' cannot be resolved in this schema.",
                $"{schemaPath}/$ref",
                "$ref"));
            return;
        }

        if (resolved is not JsonObject)
        {
            issues.Add(new ValidationDiagnostic(
                schemaPath,
                $"$ref '{refValue}' resolves to a non-object node.",
                $"{schemaPath}/$ref",
                "$ref"));
            return;
        }

        checkedRefs.Add(refValue);
        var tracking = new HashSet<string>(resolving) { refValue };
        PreflightWalk(resolved, schemaPath, issues, tracking, checkedRefs, depth + 1);
    }

    private static void PreflightChildren(
        JsonObject obj, string schemaPath, List<ValidationDiagnostic> issues,
        HashSet<string> resolving, HashSet<string> checkedRefs, int depth)
    {
        PreflightProperties(obj, schemaPath, issues, checkedRefs, depth);

        if (obj.TryGetPropertyValue("items", out var items) && items is not null)
            PreflightWalk(items, $"{schemaPath}/items", issues, [], checkedRefs, depth + 1);

        PreflightAnyOf(obj, schemaPath, issues, resolving, checkedRefs, depth);
        PreflightAdditionalProperties(obj, schemaPath, issues, checkedRefs, depth);

        WalkDefinitionsPreflight(obj, "$defs", schemaPath, issues, resolving, checkedRefs, depth);
        WalkDefinitionsPreflight(obj, "definitions", schemaPath, issues, resolving, checkedRefs, depth);
    }

    private static void PreflightProperties(
        JsonObject obj, string schemaPath, List<ValidationDiagnostic> issues,
        HashSet<string> checkedRefs, int depth)
    {
        if (!obj.TryGetPropertyValue("properties", out var props) || props is not JsonObject propsObj)
            return;

        foreach (var (name, value) in propsObj.Where(p => p.Value is not null))
            PreflightWalk(value!, $"{schemaPath}/properties/{EscapePointer(name)}", issues, [], checkedRefs, depth + 1);
    }

    private static void PreflightAnyOf(
        JsonObject obj, string schemaPath, List<ValidationDiagnostic> issues,
        HashSet<string> resolving, HashSet<string> checkedRefs, int depth)
    {
        if (!obj.TryGetPropertyValue("anyOf", out var anyOfNode) || anyOfNode is not JsonArray anyOfArr)
            return;

        for (int i = 0; i < anyOfArr.Count; i++)
        {
            if (anyOfArr[i] is { } branch)
                PreflightWalk(branch, $"{schemaPath}/anyOf/{i}", issues, resolving, checkedRefs, depth + 1);
        }
    }

    private static void PreflightAdditionalProperties(
        JsonObject obj, string schemaPath, List<ValidationDiagnostic> issues,
        HashSet<string> checkedRefs, int depth)
    {
        if (!obj.TryGetPropertyValue("additionalProperties", out var ap) || ap is null)
            return;

        if (ap is JsonObject apObj)
            PreflightWalk(apObj, $"{schemaPath}/additionalProperties", issues, [], checkedRefs, depth + 1);
        else if (ap is not JsonValue apVal || !apVal.TryGetValue<bool>(out _))
        {
            issues.Add(new ValidationDiagnostic(
                schemaPath,
                "additionalProperties must be a boolean or schema object.",
                $"{schemaPath}/additionalProperties",
                "additionalProperties"));
        }
    }

    private static void WalkDefinitionsPreflight(
        JsonObject obj, string keyword, string schemaPath,
        List<ValidationDiagnostic> issues, HashSet<string> resolving,
        HashSet<string> checkedRefs, int depth)
    {
        if (!obj.TryGetPropertyValue(keyword, out var defs) || defs is not JsonObject defsObj)
            return;

        foreach (var (name, value) in defsObj.Where(d => d.Value is not null))
            PreflightWalk(value!, $"{schemaPath}/{keyword}/{EscapePointer(name)}", issues, resolving, checkedRefs, depth + 1);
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

        ValidateRef(instance, schema, instancePath, schemaPath, ctx);

        if (schema.TryGetPropertyValue("anyOf", out var anyOfNode) && anyOfNode is JsonArray anyOfArr)
            ValidateAnyOf(instance, anyOfArr, instancePath, schemaPath, ctx);

        ValidateType(instance, schema, instancePath, schemaPath, ctx.Diagnostics);
        ValidateEnum(instance, schema, instancePath, schemaPath, ctx.Diagnostics);
        ValidateConst(instance, schema, instancePath, schemaPath, ctx.Diagnostics);

        if (instance.ValueKind == JsonValueKind.Object)
        {
            ValidateRequired(instance, schema, instancePath, schemaPath, ctx.Diagnostics);
            ValidateProperties(instance, schema, instancePath, schemaPath, ctx);
            ValidateAdditionalProperties(instance, schema, instancePath, schemaPath, ctx);
        }

        if (instance.ValueKind == JsonValueKind.Array)
            ValidateItems(instance, schema, instancePath, schemaPath, ctx);
    }

    private static void ValidateRef(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        ValidationContext ctx)
    {
        if (!schema.TryGetPropertyValue("$ref", out var refNode))
            return;

        var refValue = (refNode is JsonValue rv && rv.TryGetValue<string>(out var r)) ? r : null;
        if (refValue is null || ctx.Resolving.Contains(refValue))
            return;

        var resolved = ResolveLocalRef(ctx.SchemaRoot, refValue);
        if (resolved is JsonObject resolvedObj)
            ValidateNode(instance, resolvedObj, instancePath, schemaPath, ctx.DescendWithRef(refValue));
    }

    private static void ValidateType(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!schema.TryGetPropertyValue("type", out var typeNode) || typeNode is null)
            return;

        if (typeNode is JsonArray typeArr)
        {
            ValidateTypeArray(instance, typeArr, instancePath, schemaPath, diagnostics);
            return;
        }

        if (typeNode is not JsonValue typeVal || !typeVal.TryGetValue<string>(out var expectedType))
        {
            diagnostics.Add(new ValidationDiagnostic(
                instancePath,
                "Keyword 'type' must be a string or array of strings.",
                $"{schemaPath}/type",
                "type"));
            return;
        }

        if (!IsValidTypeName(expectedType))
        {
            diagnostics.Add(new ValidationDiagnostic(
                instancePath,
                $"Unknown type name '{expectedType}'.",
                $"{schemaPath}/type",
                "type"));
            return;
        }

        ValidateSingleType(instance, expectedType, instancePath, schemaPath, diagnostics);
    }

    private static void ValidateTypeArray(
        JsonElement instance, JsonArray typeArr,
        string instancePath, string schemaPath,
        List<ValidationDiagnostic> diagnostics)
    {
        var types = new List<string>();
        foreach (var item in typeArr)
        {
            if (item is not JsonValue v || !v.TryGetValue<string>(out var typeName))
            {
                diagnostics.Add(new ValidationDiagnostic(
                    instancePath,
                    "Type array contains a non-string member.",
                    $"{schemaPath}/type",
                    "type"));
                return;
            }

            if (!IsValidTypeName(typeName))
            {
                diagnostics.Add(new ValidationDiagnostic(
                    instancePath,
                    $"Type array contains invalid type name '{typeName}'.",
                    $"{schemaPath}/type",
                    "type"));
                return;
            }

            types.Add(typeName);
        }

        if (types.Any(t => InstanceMatchesType(instance, t)))
            return;

        var actual = MapJsonValueKind(instance.ValueKind);
        diagnostics.Add(new ValidationDiagnostic(
            instancePath,
            $"Expected one of [{string.Join(", ", types)}], got {actual}.",
            $"{schemaPath}/type",
            "type"));
    }

    private static void ValidateSingleType(
        JsonElement instance, string expectedType,
        string instancePath, string schemaPath,
        List<ValidationDiagnostic> diagnostics)
    {
        if (InstanceMatchesType(instance, expectedType))
            return;

        var actual = MapJsonValueKind(instance.ValueKind);
        diagnostics.Add(new ValidationDiagnostic(
            instancePath,
            $"Expected {expectedType}, got {actual}.",
            $"{schemaPath}/type",
            "type"));
    }

    private static bool InstanceMatchesType(JsonElement instance, string type) => type switch
    {
        "integer" => instance.ValueKind == JsonValueKind.Number && IsInteger(instance),
        "number" => instance.ValueKind == JsonValueKind.Number,
        TypeBoolean => instance.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => instance.ValueKind == JsonValueKind.Null,
        "object" => instance.ValueKind == JsonValueKind.Object,
        "array" => instance.ValueKind == JsonValueKind.Array,
        "string" => instance.ValueKind == JsonValueKind.String,
        _ => false
    };

    private static bool IsValidTypeName(string name) =>
        name is "object" or "array" or "string" or "number" or "integer" or TypeBoolean or "null";

    private static void ValidateEnum(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!schema.TryGetPropertyValue("enum", out var enumNode))
            return;

        if (enumNode is not JsonArray enumArr)
        {
            diagnostics.Add(new ValidationDiagnostic(
                instancePath,
                "Keyword 'enum' must be an array.",
                $"{schemaPath}/enum",
                "enum"));
            return;
        }

        bool found = enumArr.Any(e => JsonSemanticEquality.ElementEqualsNode(instance, e));

        if (!found)
        {
            diagnostics.Add(new ValidationDiagnostic(
                instancePath,
                "Value does not match any of the allowed enum values.",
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

        bool match = JsonSemanticEquality.ElementEqualsNode(instance, constNode);

        if (!match)
        {
            diagnostics.Add(new ValidationDiagnostic(
                instancePath,
                "Value does not match the required const.",
                $"{schemaPath}/const",
                "const"));
        }
    }

    private static void ValidateRequired(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!schema.TryGetPropertyValue("required", out var reqNode))
            return;

        if (reqNode is not JsonArray reqArr)
        {
            diagnostics.Add(new ValidationDiagnostic(
                instancePath,
                "Keyword 'required' must be an array of strings.",
                $"{schemaPath}/required",
                "required"));
            return;
        }

        foreach (var req in reqArr)
        {
            if (req is not JsonValue rv || !rv.TryGetValue<string>(out var propName) || propName is null)
            {
                diagnostics.Add(new ValidationDiagnostic(
                    instancePath,
                    "required array contains a non-string element.",
                    $"{schemaPath}/required",
                    "required"));
                continue;
            }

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
                ctx.DescendProgressing());
        }
    }

    private static void ValidateAdditionalProperties(
        JsonElement instance, JsonObject schema,
        string instancePath, string schemaPath,
        ValidationContext ctx)
    {
        if (!schema.TryGetPropertyValue("additionalProperties", out var apNode))
            return;

        var defined = schema.TryGetPropertyValue("properties", out var propsNode)
            && propsNode is JsonObject propsObj
            ? propsObj.Select(p => p.Key).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

        if (apNode is JsonValue apVal && apVal.TryGetValue<bool>(out var apBool) && !apBool)
        {
            foreach (var name in instance.EnumerateObject().Select(p => p.Name).Where(n => !defined.Contains(n)))
            {
                ctx.Diagnostics.Add(new ValidationDiagnostic(
                    $"{instancePath}/{EscapePointer(name)}",
                    $"Additional property '{name}' is not allowed.",
                    $"{schemaPath}/additionalProperties",
                    "additionalProperties"));
            }
        }
        else if (apNode is JsonObject apSchemaObj)
        {
            foreach (var prop in instance.EnumerateObject().Where(p => !defined.Contains(p.Name)))
            {
                ValidateNode(
                    prop.Value, apSchemaObj,
                    $"{instancePath}/{EscapePointer(prop.Name)}",
                    $"{schemaPath}/additionalProperties",
                    ctx.DescendProgressing());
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
                ctx.DescendProgressing());
            index++;
        }
    }

    private static void ValidateAnyOf(
        JsonElement instance, JsonArray anyOfArr,
        string instancePath, string schemaPath,
        ValidationContext ctx)
    {
        var branchErrors = new List<List<ValidationDiagnostic>>();
        for (int i = 0; i < anyOfArr.Count; i++)
        {
            if (anyOfArr[i] is not JsonObject branchSchema)
                continue;

            if (instance.ValueKind != JsonValueKind.Null && IsNullBranch(branchSchema))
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

    private static bool IsNullBranch(JsonObject schema)
    {
        return schema.TryGetPropertyValue("type", out var t)
            && t is JsonValue tv
            && tv.TryGetValue<string>(out var typeName)
            && typeName == "null";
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
            else if (current is JsonArray arr && int.TryParse(segment, out var idx) && idx >= 0 && idx < arr.Count)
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
        if (element.ValueKind != JsonValueKind.Number)
            return false;

        var (_, exp) = JsonSemanticEquality.NormalizeJsonNumber(element.GetRawText());
        return exp >= BigInteger.Zero;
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

    private static string EscapePointer(string segment)
    {
        return segment.Replace("~", "~0").Replace("/", "~1");
    }

    private static string UnescapePointer(string segment)
    {
        return segment.Replace("~1", "/").Replace("~0", "~");
    }
}
