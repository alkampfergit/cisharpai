using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cisharpai.StructuredOutput.Validation;

internal static class JsonSemanticEquality
{
    public static bool ElementEqualsNode(JsonElement element, JsonNode? node)
    {
        if (node is null)
            return element.ValueKind == JsonValueKind.Null;

        if (element.ValueKind == JsonValueKind.Null)
            return false;

        return (element.ValueKind, node) switch
        {
            (JsonValueKind.True, JsonValue v) => v.TryGetValue<bool>(out var b) && b,
            (JsonValueKind.False, JsonValue v) => v.TryGetValue<bool>(out var b) && !b,
            (JsonValueKind.String, JsonValue v) => v.TryGetValue<string>(out var s) && s == element.GetString(),
            (JsonValueKind.Number, JsonValue v) when v.GetValueKind() == JsonValueKind.Number =>
                NumberEqual(element.GetRawText(), v.ToJsonString()),
            (JsonValueKind.Object, JsonObject obj) => ObjectElementEqualsNode(element, obj),
            (JsonValueKind.Array, JsonArray arr) => ArrayElementEqualsNode(element, arr),
            _ => false
        };
    }

    public static bool NodeEquals(JsonNode? a, JsonNode? b)
    {
        if (a is null && b is null) return true;
        if (a is null || b is null) return false;

        return (a, b) switch
        {
            (JsonValue va, JsonValue vb) => ValueEquals(va, vb),
            (JsonArray aa, JsonArray ab) => ArrayNodeEquals(aa, ab),
            (JsonObject oa, JsonObject ob) => ObjectNodeEquals(oa, ob),
            _ => false
        };
    }

    public static bool NumberEqual(string rawA, string rawB)
    {
        var (sigA, expA) = NormalizeJsonNumber(rawA);
        var (sigB, expB) = NormalizeJsonNumber(rawB);
        return sigA == sigB && expA == expB;
    }

    public static (BigInteger Significand, BigInteger Exponent) NormalizeJsonNumber(string raw)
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

    private static bool ValueEquals(JsonValue a, JsonValue b)
    {
        if (a.GetValueKind() == JsonValueKind.Number && b.GetValueKind() == JsonValueKind.Number)
            return NumberEqual(a.ToJsonString(), b.ToJsonString());
        if (a.TryGetValue<string>(out var sa) && b.TryGetValue<string>(out var sb))
            return sa == sb;
        if (a.TryGetValue<bool>(out var ba) && b.TryGetValue<bool>(out var bb))
            return ba == bb;
        return a.ToJsonString() == b.ToJsonString();
    }

    private static bool ArrayNodeEquals(JsonArray a, JsonArray b)
    {
        if (a.Count != b.Count) return false;
        return !a.Where((_, i) => !NodeEquals(a[i], b[i])).Any();
    }

    private static bool ObjectNodeEquals(JsonObject a, JsonObject b)
    {
        if (a.Count != b.Count) return false;
        return a.All(kvp =>
            b.TryGetPropertyValue(kvp.Key, out var otherValue) &&
            NodeEquals(kvp.Value, otherValue));
    }

    private static bool ObjectElementEqualsNode(JsonElement element, JsonObject node)
    {
        int count = 0;
        foreach (var _ in element.EnumerateObject()) count++;
        if (count != node.Count) return false;

        foreach (var prop in element.EnumerateObject())
        {
            if (!node.TryGetPropertyValue(prop.Name, out var nodeValue))
                return false;
            if (!ElementEqualsNode(prop.Value, nodeValue))
                return false;
        }
        return true;
    }

    private static bool ArrayElementEqualsNode(JsonElement element, JsonArray node)
    {
        int count = 0;
        foreach (var _ in element.EnumerateArray()) count++;
        if (count != node.Count) return false;

        int i = 0;
        foreach (var item in element.EnumerateArray())
        {
            if (!ElementEqualsNode(item, node[i]))
                return false;
            i++;
        }
        return true;
    }
}
