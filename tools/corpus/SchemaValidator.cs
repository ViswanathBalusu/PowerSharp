using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.CorpusTool;

/// <summary>One violation of a schema: where it is (a JSON pointer into the instance) and what is wrong.</summary>
/// <param name="Pointer">A JSON pointer into the validated document; the empty string is the document root.</param>
/// <param name="Message">What is wrong.</param>
internal sealed record SchemaViolation(string Pointer, string Message);

/// <summary>
/// A validator for the JSON Schema subset of <c>corpus/manifest.schema.json</c> (draft 2020-12 vocabulary):
/// <c>$ref</c> to <c>#/...</c> pointers, <c>type</c>, <c>enum</c>, <c>const</c>, <c>required</c>, <c>properties</c>,
/// <c>additionalProperties</c>, <c>items</c>, <c>minItems</c>, <c>maxItems</c>, <c>uniqueItems</c>,
/// <c>minLength</c>, <c>maxLength</c>, <c>pattern</c>, <c>minimum</c>, <c>maximum</c>, <c>oneOf</c>, <c>anyOf</c>,
/// <c>allOf</c> and <c>if</c>/<c>then</c>/<c>else</c>. <c>format</c> is asserted for <c>date</c> and ignored for
/// other values. A keyword outside this subset throws, so a schema cannot silently use rules this validator
/// does not check. Written by hand: the repository takes no JSON Schema package (spec 02 section 2).
/// </summary>
internal static class SchemaValidator
{
    private static readonly HashSet<string> s_annotations = new(StringComparer.Ordinal)
    {
        "$schema", "$id", "$comment", "$defs", "title", "description", "default", "examples",
    };

    /// <summary>Validates an instance.</summary>
    /// <param name="schema">The root schema.</param>
    /// <param name="instance">The instance.</param>
    /// <returns>The violations in document order; empty when the instance is valid.</returns>
    /// <exception cref="NotSupportedException">The schema uses a keyword the validator does not implement.</exception>
    public static IReadOnlyList<SchemaViolation> Validate(JsonElement schema, JsonElement instance)
    {
        List<SchemaViolation> violations = [];
        ValidateNode(schema, schema, instance, string.Empty, violations);
        return violations;
    }

    private static void ValidateNode(JsonElement root, JsonElement schema, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        if (schema.ValueKind == JsonValueKind.True)
        {
            return;
        }

        if (schema.ValueKind == JsonValueKind.False)
        {
            violations.Add(new SchemaViolation(path, "no value is allowed here"));
            return;
        }

        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            switch (keyword.Name)
            {
                case "$ref":
                    ValidateNode(root, Resolve(root, keyword.Value.GetString() ?? string.Empty), instance, path, violations);
                    break;
                case "type":
                    CheckType(keyword.Value, instance, path, violations);
                    break;
                case "enum":
                    if (!keyword.Value.EnumerateArray().Any(candidate => JsonElement.DeepEquals(candidate, instance)))
                    {
                        violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the value is not one of {Describe(keyword.Value)}")));
                    }

                    break;
                case "const":
                    if (!JsonElement.DeepEquals(keyword.Value, instance))
                    {
                        violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the value is not the required constant {keyword.Value.GetRawText()}")));
                    }

                    break;
                case "required":
                    CheckRequired(keyword.Value, instance, path, violations);
                    break;
                case "properties":
                    CheckProperties(root, keyword.Value, instance, path, violations);
                    break;
                case "additionalProperties":
                    CheckAdditionalProperties(root, schema, keyword.Value, instance, path, violations);
                    break;
                case "items":
                    CheckItems(root, keyword.Value, instance, path, violations);
                    break;
                case "minItems":
                case "maxItems":
                case "uniqueItems":
                    CheckArrayLimits(keyword, instance, path, violations);
                    break;
                case "minLength":
                case "maxLength":
                case "pattern":
                    CheckString(keyword, instance, path, violations);
                    break;
                case "format":
                    CheckFormat(keyword.Value, instance, path, violations);
                    break;
                case "minimum":
                case "maximum":
                    CheckNumber(keyword, instance, path, violations);
                    break;
                case "oneOf":
                case "anyOf":
                    CheckAlternatives(root, keyword, instance, path, violations);
                    break;
                case "allOf":
                    foreach (JsonElement part in keyword.Value.EnumerateArray())
                    {
                        ValidateNode(root, part, instance, path, violations);
                    }

                    break;
                case "if":
                    CheckConditional(root, schema, keyword.Value, instance, path, violations);
                    break;
                case "then":
                case "else":
                    // Evaluated together with "if".
                    break;
                default:
                    if (!s_annotations.Contains(keyword.Name))
                    {
                        throw new NotSupportedException(FormattableString.Invariant($"the schema keyword '{keyword.Name}' is not supported by the validator"));
                    }

                    break;
            }
        }
    }

    private static JsonElement Resolve(JsonElement root, string reference)
    {
        if (!reference.StartsWith("#/", StringComparison.Ordinal))
        {
            throw new NotSupportedException(FormattableString.Invariant($"only local references are supported, not '{reference}'"));
        }

        JsonElement current = root;
        foreach (string raw in reference[2..].Split('/'))
        {
            string name = raw.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out JsonElement next))
            {
                throw new NotSupportedException(FormattableString.Invariant($"the reference '{reference}' does not resolve"));
            }

            current = next;
        }

        return current;
    }

    private static string Describe(JsonElement values)
    {
        return string.Join(", ", values.EnumerateArray().Select(v => v.GetRawText()));
    }

    private static void CheckType(JsonElement expected, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        List<string> names = expected.ValueKind == JsonValueKind.Array
            ? [.. expected.EnumerateArray().Select(e => e.GetString() ?? string.Empty)]
            : [expected.GetString() ?? string.Empty];
        foreach (string name in names)
        {
            if (TypeMatches(name, instance))
            {
                return;
            }
        }

        violations.Add(new SchemaViolation(path, FormattableString.Invariant($"expected {string.Join(" or ", names)} but found {instance.ValueKind}")));
    }

    private static bool TypeMatches(string name, JsonElement instance)
    {
        return name switch
        {
            "object" => instance.ValueKind == JsonValueKind.Object,
            "array" => instance.ValueKind == JsonValueKind.Array,
            "string" => instance.ValueKind == JsonValueKind.String,
            "boolean" => instance.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "null" => instance.ValueKind == JsonValueKind.Null,
            "number" => instance.ValueKind == JsonValueKind.Number,
            "integer" => instance.ValueKind == JsonValueKind.Number && IsInteger(instance),
            _ => throw new NotSupportedException(FormattableString.Invariant($"the schema type '{name}' is not supported by the validator")),
        };
    }

    private static bool IsInteger(JsonElement number)
    {
        return number.TryGetInt64(out _) || (number.TryGetDouble(out double value) && Math.Floor(value) == value);
    }

    private static void CheckRequired(JsonElement required, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        if (instance.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (JsonElement name in required.EnumerateArray())
        {
            string property = name.GetString() ?? string.Empty;
            if (!instance.TryGetProperty(property, out _))
            {
                violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the required property '{property}' is missing")));
            }
        }
    }

    private static void CheckProperties(JsonElement root, JsonElement properties, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        if (instance.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (JsonProperty property in properties.EnumerateObject())
        {
            if (instance.TryGetProperty(property.Name, out JsonElement value))
            {
                ValidateNode(root, property.Value, value, Child(path, property.Name), violations);
            }
        }
    }

    private static void CheckAdditionalProperties(JsonElement root, JsonElement schema, JsonElement rule, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        if (instance.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        bool hasProperties = schema.TryGetProperty("properties", out JsonElement declared);
        foreach (JsonProperty property in instance.EnumerateObject())
        {
            if (hasProperties && declared.TryGetProperty(property.Name, out _))
            {
                continue;
            }

            if (rule.ValueKind == JsonValueKind.False)
            {
                violations.Add(new SchemaViolation(Child(path, property.Name), FormattableString.Invariant($"the property '{property.Name}' is not allowed")));
            }
            else if (rule.ValueKind == JsonValueKind.Object)
            {
                ValidateNode(root, rule, property.Value, Child(path, property.Name), violations);
            }
        }
    }

    private static void CheckItems(JsonElement root, JsonElement itemSchema, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        if (instance.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        int index = 0;
        foreach (JsonElement item in instance.EnumerateArray())
        {
            ValidateNode(root, itemSchema, item, Child(path, index.ToString(CultureInfo.InvariantCulture)), violations);
            index++;
        }
    }

    private static void CheckArrayLimits(JsonProperty keyword, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        if (instance.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        int length = instance.GetArrayLength();
        switch (keyword.Name)
        {
            case "minItems" when length < keyword.Value.GetInt32():
                violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the array has {length} items; at least {keyword.Value.GetInt32()} are required")));
                break;
            case "maxItems" when length > keyword.Value.GetInt32():
                violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the array has {length} items; at most {keyword.Value.GetInt32()} are allowed")));
                break;
            case "uniqueItems" when keyword.Value.ValueKind == JsonValueKind.True:
                List<JsonElement> items = [.. instance.EnumerateArray()];
                for (int i = 0; i < items.Count; i++)
                {
                    for (int j = i + 1; j < items.Count; j++)
                    {
                        if (JsonElement.DeepEquals(items[i], items[j]))
                        {
                            violations.Add(new SchemaViolation(Child(path, j.ToString(CultureInfo.InvariantCulture)), FormattableString.Invariant($"item {j} repeats item {i}")));
                        }
                    }
                }

                break;
            default:
                break;
        }
    }

    private static void CheckString(JsonProperty keyword, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        if (instance.ValueKind != JsonValueKind.String)
        {
            return;
        }

        string text = instance.GetString() ?? string.Empty;
        switch (keyword.Name)
        {
            case "minLength" when CodePointCount(text) < keyword.Value.GetInt32():
                violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the string is shorter than {keyword.Value.GetInt32()} characters")));
                break;
            case "maxLength" when CodePointCount(text) > keyword.Value.GetInt32():
                violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the string is longer than {keyword.Value.GetInt32()} characters")));
                break;
            case "pattern" when !Matches(text, keyword.Value.GetString() ?? string.Empty):
                violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the string '{Shorten(text)}' does not match the pattern {keyword.Value.GetString()}")));
                break;
            default:
                break;
        }
    }

    private static int CodePointCount(string text)
    {
        int count = 0;
        foreach (Rune unused in text.EnumerateRunes())
        {
            count++;
        }

        return count;
    }

    private static bool Matches(string text, string pattern)
    {
        // ECMA 262 anchors with $ at the very end; .NET also accepts a final line feed. \z is exact.
        string effective = pattern.EndsWith('$') && !pattern.EndsWith("\\$", StringComparison.Ordinal)
            ? string.Concat(pattern.AsSpan(0, pattern.Length - 1), "\\z")
            : pattern;
        return Regex.IsMatch(text, effective, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }

    private static string Shorten(string text)
    {
        string escaped = text.Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal);
        return escaped.Length <= 80 ? escaped : escaped[..77] + "...";
    }

    private static void CheckFormat(JsonElement format, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        if (format.GetString() == "date"
            && instance.ValueKind == JsonValueKind.String
            && !DateOnly.TryParseExact(instance.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            violations.Add(new SchemaViolation(path, FormattableString.Invariant($"'{Shorten(instance.GetString() ?? string.Empty)}' is not a calendar date (yyyy-MM-dd)")));
        }
    }

    private static void CheckNumber(JsonProperty keyword, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        if (instance.ValueKind != JsonValueKind.Number)
        {
            return;
        }

        double value = instance.GetDouble();
        double limit = keyword.Value.GetDouble();
        if (keyword.Name == "minimum" && value < limit)
        {
            violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the number {instance.GetRawText()} is less than {limit}")));
        }
        else if (keyword.Name == "maximum" && value > limit)
        {
            violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the number {instance.GetRawText()} is greater than {limit}")));
        }
    }

    private static void CheckAlternatives(JsonElement root, JsonProperty keyword, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        List<List<SchemaViolation>> failures = [];
        int matches = 0;
        foreach (JsonElement alternative in keyword.Value.EnumerateArray())
        {
            List<SchemaViolation> own = [];
            ValidateNode(root, alternative, instance, path, own);
            if (own.Count == 0)
            {
                matches++;
            }
            else
            {
                failures.Add(own);
            }
        }

        bool one = keyword.Name == "oneOf";
        if (matches == 0)
        {
            string detail = string.Join(" | ", failures.Select((own, i) => FormattableString.Invariant($"alternative {i + 1}: ") + Summarize(own)));
            violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the value matches none of the {failures.Count} alternatives ({detail})")));
        }
        else if (one && matches > 1)
        {
            violations.Add(new SchemaViolation(path, FormattableString.Invariant($"the value matches {matches} alternatives; exactly one is allowed")));
        }
    }

    private static string Summarize(List<SchemaViolation> own)
    {
        return string.Join("; ", own.Select(v => v.Pointer.Length == 0 ? v.Message : v.Pointer + ": " + v.Message));
    }

    private static void CheckConditional(JsonElement root, JsonElement schema, JsonElement condition, JsonElement instance, string path, List<SchemaViolation> violations)
    {
        List<SchemaViolation> scratch = [];
        ValidateNode(root, condition, instance, path, scratch);
        string branch = scratch.Count == 0 ? "then" : "else";
        if (!schema.TryGetProperty(branch, out JsonElement chosen))
        {
            return;
        }

        // A $comment in the chosen branch says why the branch applies; it is appended to the violations it causes.
        int before = violations.Count;
        ValidateNode(root, chosen, instance, path, violations);
        if (chosen.ValueKind == JsonValueKind.Object && chosen.TryGetProperty("$comment", out JsonElement comment) && comment.ValueKind == JsonValueKind.String)
        {
            for (int i = before; i < violations.Count; i++)
            {
                violations[i] = violations[i] with { Message = violations[i].Message + " (" + comment.GetString() + ")" };
            }
        }
    }

    private static string Child(string path, string segment)
    {
        return path + "/" + JsonLineIndex.Escape(segment);
    }
}
