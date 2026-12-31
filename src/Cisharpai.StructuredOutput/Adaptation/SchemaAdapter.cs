using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.StructuredOutput.Adaptation;

/// <summary>
/// Adapts a canonical JSON schema for a specific provider capability profile.
/// Each instance is bound to one profile; instantiate a separate adapter per profile.
/// </summary>
public sealed class SchemaAdapter : ISchemaAdapter
{
    private const string AdditionalPropertiesKeyword = "additionalProperties";
    private const string ConstKeyword = "const";

    private readonly SchemaCapabilityProfile _profile;

    public SchemaAdapter(SchemaCapabilityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
    }

    public SchemaAdaptationResult Adapt(JsonNode canonicalSchema, EnforcementPlan plan)
    {
        ArgumentNullException.ThrowIfNull(canonicalSchema);
        ArgumentNullException.ThrowIfNull(plan);

        var cloned = DeepClone(canonicalSchema);
        var issues = new List<ValidationDiagnostic>();

        WalkNode(cloned, "", issues);

        return new SchemaAdaptationResult
        {
            AdaptedSchema = cloned,
            IsCompatible = issues.Count == 0,
            Issues = issues
        };
    }

    private void WalkNode(JsonNode node, string path, List<ValidationDiagnostic> issues)
    {
        if (node is not JsonObject obj)
            return;

        CheckUnsupportedKeywords(obj, path, issues);
        CheckConst(obj, path, issues);
        CheckRef(obj, path, issues);
        CheckAnyOf(obj, path, issues);
        CheckObjectConstraints(obj, path, issues);

        WalkChildProperties(obj, path, issues);
        WalkChildItems(obj, path, issues);
        WalkAdditionalProperties(obj, path, issues);
        WalkDefinitions(obj, "$defs", path, issues);
        WalkDefinitions(obj, "definitions", path, issues);
    }

    private void WalkChildProperties(JsonObject obj, string path, List<ValidationDiagnostic> issues)
    {
        if (!obj.TryGetPropertyValue("properties", out var props) || props is not JsonObject propsObj)
            return;

        foreach (var (name, value) in propsObj.Where(p => p.Value is not null))
            WalkNode(value!, $"{path}/properties/{EscapeJsonPointer(name)}", issues);
    }

    private void WalkChildItems(JsonObject obj, string path, List<ValidationDiagnostic> issues)
    {
        if (obj.TryGetPropertyValue("items", out var items) && items is not null)
            WalkNode(items, $"{path}/items", issues);
    }

    private void WalkAdditionalProperties(JsonObject obj, string path, List<ValidationDiagnostic> issues)
    {
        if (obj.TryGetPropertyValue(AdditionalPropertiesKeyword, out var ap) && ap is JsonObject apObj)
            WalkNode(apObj, $"{path}/{AdditionalPropertiesKeyword}", issues);
    }

    private void WalkDefinitions(JsonObject obj, string keyword, string path, List<ValidationDiagnostic> issues)
    {
        if (!obj.TryGetPropertyValue(keyword, out var defs) || defs is not JsonObject defsObj)
            return;

        foreach (var (name, value) in defsObj.Where(d => d.Value is not null))
            WalkNode(value!, $"{path}/{keyword}/{EscapeJsonPointer(name)}", issues);
    }

    private static void CheckUnsupportedKeywords(JsonObject obj, string path, List<ValidationDiagnostic> issues)
    {
        foreach (var key in obj.Select(p => p.Key).Where(k => !SupportedKeywords.IsRecognized(k)))
        {
            issues.Add(new ValidationDiagnostic(
                path,
                $"Unsupported keyword \"{key}\" is not recognized by the structured-output pipeline.",
                $"{path}/{EscapeJsonPointer(key)}",
                key));
        }
    }

    private void CheckConst(JsonObject obj, string path, List<ValidationDiagnostic> issues)
    {
        if (!obj.ContainsKey(ConstKeyword) || _profile.SupportsConst)
            return;

        var constValue = obj[ConstKeyword];

        if (obj.TryGetPropertyValue("enum", out var existingEnum) && existingEnum is JsonArray enumArray)
        {
            bool constInEnum = enumArray.Any(e => JsonNodeEqual(e, constValue));

            if (!constInEnum)
            {
                issues.Add(new ValidationDiagnostic(
                    path,
                    $"Provider does not support {ConstKeyword}, and the {ConstKeyword} value is not included in the existing enum.",
                    $"{path}/{ConstKeyword}",
                    ConstKeyword));
                return;
            }
        }

        var constClone = constValue is null ? null : JsonNode.Parse(constValue.ToJsonString());
        obj.Remove(ConstKeyword);
        obj["enum"] = new JsonArray(constClone);
    }

    private void CheckRef(JsonObject obj, string path, List<ValidationDiagnostic> issues)
    {
        if (!obj.ContainsKey("$ref") || _profile.SupportsRef)
            return;

        var refValue = obj["$ref"]?.GetValue<string>() ?? "";
        issues.Add(new ValidationDiagnostic(
            path,
            $"Provider does not support $ref; found reference to \"{refValue}\".",
            $"{path}/$ref",
            "$ref"));
    }

    private void CheckAnyOf(JsonObject obj, string path, List<ValidationDiagnostic> issues)
    {
        if (!obj.TryGetPropertyValue("anyOf", out var anyOfNode) || anyOfNode is not JsonArray anyOfArray)
            return;

        if (!_profile.SupportsAnyOf)
        {
            issues.Add(new ValidationDiagnostic(
                path,
                "Provider does not support anyOf.",
                $"{path}/anyOf",
                "anyOf"));
        }
        else
        {
            bool isNullablePattern = IsNullableAnyOfPattern(anyOfArray);

            if (isNullablePattern && !_profile.SupportsNullableAnyOf)
            {
                issues.Add(new ValidationDiagnostic(
                    path,
                    "Provider does not support nullable anyOf pattern (anyOf with a \"type\": \"null\" branch).",
                    $"{path}/anyOf",
                    "anyOf"));
            }
        }

        for (int i = 0; i < anyOfArray.Count; i++)
        {
            if (anyOfArray[i] is { } branch)
                WalkNode(branch, $"{path}/anyOf/{i}", issues);
        }
    }

    private void CheckObjectConstraints(JsonObject obj, string path, List<ValidationDiagnostic> issues)
    {
        if (!IsObjectSchema(obj))
            return;

        CheckAdditionalProperties(obj, path, issues);
        CheckAllPropertiesRequired(obj, path, issues);
    }

    private static bool IsObjectSchema(JsonObject obj)
    {
        var typeNode = obj["type"];
        if (typeNode is JsonValue tv)
        {
            try { return tv.GetValue<string>() == "object"; }
            catch { return false; }
        }

        if (typeNode is JsonArray ta)
            return ta.Any(t => t is JsonValue v && v.TryGetValue<string>(out var s) && s == "object");

        return typeNode is null &&
               (obj.ContainsKey("properties") || obj.ContainsKey("required") || obj.ContainsKey(AdditionalPropertiesKeyword));
    }

    private void CheckAdditionalProperties(JsonObject obj, string path, List<ValidationDiagnostic> issues)
    {
        if (!_profile.RequiresAdditionalPropertiesFalse)
            return;

        if (obj.TryGetPropertyValue(AdditionalPropertiesKeyword, out var ap2) &&
            ap2 is JsonValue apVal &&
            !apVal.GetValue<bool>())
            return;

        issues.Add(new ValidationDiagnostic(
            path,
            $"Provider requires \"{AdditionalPropertiesKeyword}\": false on every object.",
            $"{path}/{AdditionalPropertiesKeyword}",
            AdditionalPropertiesKeyword));
    }

    private void CheckAllPropertiesRequired(JsonObject obj, string path, List<ValidationDiagnostic> issues)
    {
        if (!_profile.RequiresAllPropertiesRequired)
            return;

        if (!obj.TryGetPropertyValue("properties", out var props) || props is not JsonObject propsObj)
            return;

        var definedProperties = propsObj.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);

        var requiredArray = obj["required"] as JsonArray;
        var requiredProperties = requiredArray?
            .Select(r => r?.GetValue<string>())
            .Where(r => r is not null)
            .ToHashSet(StringComparer.Ordinal) ?? [];

        var missing = definedProperties.Except(requiredProperties).OrderBy(p => p, StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            issues.Add(new ValidationDiagnostic(
                path,
                $"Provider requires all properties in \"required\". Missing: {string.Join(", ", missing)}.",
                $"{path}/required",
                "required"));
        }
    }

    private static bool IsNullableAnyOfPattern(JsonArray anyOfArray)
    {
        return anyOfArray.Any(branch =>
            branch is JsonObject branchObj &&
            branchObj.TryGetPropertyValue("type", out var typeNode) &&
            typeNode is JsonValue tv &&
            tv.GetValue<string>() == "null");
    }

    private static bool JsonNodeEqual(JsonNode? a, JsonNode? b)
    {
        if (a is null && b is null) return true;
        if (a is null || b is null) return false;

        return (a, b) switch
        {
            (JsonValue va, JsonValue vb) => JsonValueEqual(va, vb),
            (JsonArray aa, JsonArray ab) => JsonArrayEqual(aa, ab),
            (JsonObject oa, JsonObject ob) => JsonObjectEqual(oa, ob),
            _ => false
        };
    }

    private static bool JsonValueEqual(JsonValue a, JsonValue b)
    {
        if (a.TryGetValue<double>(out _) && b.TryGetValue<double>(out _))
            return JsonNumberEqual(a.ToJsonString(), b.ToJsonString());
        if (a.TryGetValue<string>(out var sa) && b.TryGetValue<string>(out var sb))
            return sa == sb;
        if (a.TryGetValue<bool>(out var ba) && b.TryGetValue<bool>(out var bb))
            return ba == bb;
        return a.ToJsonString() == b.ToJsonString();
    }

    private static bool JsonNumberEqual(string a, string b)
    {
        var (sigA, expA) = NormalizeJsonNumber(a);
        var (sigB, expB) = NormalizeJsonNumber(b);
        return sigA == sigB && expA == expB;
    }

    private static (BigInteger Significand, BigInteger Exponent) NormalizeJsonNumber(string raw)
    {
        raw = raw.Trim();
        int i = 0;
        bool negative = false;
        if (i < raw.Length && raw[i] == '-')
        {
            negative = true;
            i++;
        }

        int intStart = i;
        while (i < raw.Length && char.IsAsciiDigit(raw[i])) i++;
        var intPart = raw.AsSpan(intStart, i - intStart);

        int fracDigits = 0;
        ReadOnlySpan<char> fracPart = default;
        if (i < raw.Length && raw[i] == '.')
        {
            i++;
            int fracStart = i;
            while (i < raw.Length && char.IsAsciiDigit(raw[i])) i++;
            fracPart = raw.AsSpan(fracStart, i - fracStart);
            fracDigits = fracPart.Length;
        }

        BigInteger explicitExp = 0;
        if (i < raw.Length && (raw[i] == 'e' || raw[i] == 'E'))
        {
            i++;
            explicitExp = BigInteger.Parse(raw.AsSpan(i), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        }

        var allDigits = string.Concat(intPart.ToString(), fracPart.ToString());
        var sig = BigInteger.Parse(allDigits, CultureInfo.InvariantCulture);
        if (negative) sig = -sig;
        var exp = explicitExp - fracDigits;

        if (sig == BigInteger.Zero)
            return (BigInteger.Zero, BigInteger.Zero);

        while (sig % 10 == 0)
        {
            sig /= 10;
            exp++;
        }

        return (sig, exp);
    }

    private static bool JsonArrayEqual(JsonArray a, JsonArray b)
    {
        if (a.Count != b.Count) return false;
        return !a.Where((_, i) => !JsonNodeEqual(a[i], b[i])).Any();
    }

    private static bool JsonObjectEqual(JsonObject a, JsonObject b)
    {
        if (a.Count != b.Count) return false;
        return a.All(kvp =>
            b.TryGetPropertyValue(kvp.Key, out var otherValue) &&
            JsonNodeEqual(kvp.Value, otherValue));
    }

    private static string EscapeJsonPointer(string segment)
    {
        return segment.Replace("~", "~0").Replace("/", "~1");
    }

    private static JsonNode DeepClone(JsonNode node)
    {
        return JsonNode.Parse(node.ToJsonString())!;
    }
}
