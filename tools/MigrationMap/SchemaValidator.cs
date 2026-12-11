using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.MigrationMap;

/// <summary>
/// A validator for the JSON Schema subset the migration schemas use (draft 2020-12 vocabulary): <c>$ref</c> to
/// <c>#/...</c> pointers, <c>type</c>, <c>enum</c>, <c>const</c>, <c>required</c>, <c>properties</c>,
/// <c>additionalProperties</c>, <c>items</c>, <c>minItems</c>, <c>maxItems</c>, <c>uniqueItems</c>, <c>minLength</c>,
/// <c>maxLength</c>, <c>pattern</c>, <c>minimum</c> and <c>maximum</c>. <c>format</c> is treated as an annotation.
/// A keyword outside this subset throws, so a schema cannot silently use rules this validator does not check.
/// </summary>
internal static class SchemaValidator
{
    private static readonly HashSet<string> s_annotations = new(StringComparer.Ordinal)
    {
        "$schema", "$id", "$comment", "$defs", "title", "description", "default", "examples", "format",
    };

    /// <summary>Validates an instance.</summary>
    /// <param name="schema">The root schema.</param>
    /// <param name="instance">The instance.</param>
    /// <returns>One message per violation, each starting with a JSON pointer; empty when the instance is valid.</returns>
    /// <exception cref="NotSupportedException">The schema uses a keyword the validator does not implement.</exception>
    public static IReadOnlyList<string> Validate(JsonElement schema, JsonElement instance)
    {
        List<string> errors = [];
        ValidateNode(schema, schema, instance, string.Empty, errors);
        return errors;
    }

    private static void ValidateNode(JsonElement root, JsonElement schema, JsonElement instance, string path, List<string> errors)
    {
        if (schema.ValueKind == JsonValueKind.True)
        {
            return;
        }

        if (schema.ValueKind == JsonValueKind.False)
        {
            errors.Add(Located(path, "no value is allowed here"));
            return;
        }

        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            switch (keyword.Name)
            {
                case "$ref":
                    ValidateNode(root, Resolve(root, keyword.Value.GetString() ?? string.Empty), instance, path, errors);
                    break;
                case "type":
                    CheckType(keyword.Value, instance, path, errors);
                    break;
                case "enum":
                    if (!keyword.Value.EnumerateArray().Any(candidate => JsonElement.DeepEquals(candidate, instance)))
                    {
                        errors.Add(Located(path, "the value is not one of the allowed values"));
                    }

                    break;
                case "const":
                    if (!JsonElement.DeepEquals(keyword.Value, instance))
                    {
                        errors.Add(Located(path, "the value is not the required constant"));
                    }

                    break;
                case "required":
                    CheckRequired(keyword.Value, instance, path, errors);
                    break;
                case "properties":
                    CheckProperties(root, keyword.Value, instance, path, errors);
                    break;
                case "additionalProperties":
                    CheckAdditionalProperties(root, schema, keyword.Value, instance, path, errors);
                    break;
                case "items":
                    CheckItems(root, keyword.Value, instance, path, errors);
                    break;
                case "minItems":
                case "maxItems":
                case "uniqueItems":
                    CheckArrayLimits(keyword, instance, path, errors);
                    break;
                case "minLength":
                case "maxLength":
                case "pattern":
                    CheckString(keyword, instance, path, errors);
                    break;
                case "minimum":
                case "maximum":
                    CheckNumber(keyword, instance, path, errors);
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

    private static void CheckType(JsonElement expected, JsonElement instance, string path, List<string> errors)
    {
        IEnumerable<string> names = expected.ValueKind == JsonValueKind.Array
            ? expected.EnumerateArray().Select(e => e.GetString() ?? string.Empty)
            : [expected.GetString() ?? string.Empty];
        foreach (string name in names)
        {
            if (TypeMatches(name, instance))
            {
                return;
            }
        }

        errors.Add(Located(path, FormattableString.Invariant($"expected {string.Join(" or ", names)} but found {instance.ValueKind}")));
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

    private static void CheckRequired(JsonElement required, JsonElement instance, string path, List<string> errors)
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
                errors.Add(Located(path, FormattableString.Invariant($"the required property '{property}' is missing")));
            }
        }
    }

    private static void CheckProperties(JsonElement root, JsonElement properties, JsonElement instance, string path, List<string> errors)
    {
        if (instance.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (JsonProperty property in properties.EnumerateObject())
        {
            if (instance.TryGetProperty(property.Name, out JsonElement value))
            {
                ValidateNode(root, property.Value, value, path + "/" + property.Name, errors);
            }
        }
    }

    private static void CheckAdditionalProperties(JsonElement root, JsonElement schema, JsonElement rule, JsonElement instance, string path, List<string> errors)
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
                errors.Add(Located(path, FormattableString.Invariant($"the property '{property.Name}' is not allowed")));
            }
            else if (rule.ValueKind == JsonValueKind.Object)
            {
                ValidateNode(root, rule, property.Value, path + "/" + property.Name, errors);
            }
        }
    }

    private static void CheckItems(JsonElement root, JsonElement itemSchema, JsonElement instance, string path, List<string> errors)
    {
        if (instance.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        int index = 0;
        foreach (JsonElement item in instance.EnumerateArray())
        {
            ValidateNode(root, itemSchema, item, path + "/" + index.ToString(CultureInfo.InvariantCulture), errors);
            index++;
        }
    }

    private static void CheckArrayLimits(JsonProperty keyword, JsonElement instance, string path, List<string> errors)
    {
        if (instance.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        int length = instance.GetArrayLength();
        switch (keyword.Name)
        {
            case "minItems" when length < keyword.Value.GetInt32():
                errors.Add(Located(path, FormattableString.Invariant($"the array has {length} items; at least {keyword.Value.GetInt32()} are required")));
                break;
            case "maxItems" when length > keyword.Value.GetInt32():
                errors.Add(Located(path, FormattableString.Invariant($"the array has {length} items; at most {keyword.Value.GetInt32()} are allowed")));
                break;
            case "uniqueItems" when keyword.Value.ValueKind == JsonValueKind.True:
                List<JsonElement> items = [.. instance.EnumerateArray()];
                for (int i = 0; i < items.Count; i++)
                {
                    for (int j = i + 1; j < items.Count; j++)
                    {
                        if (JsonElement.DeepEquals(items[i], items[j]))
                        {
                            errors.Add(Located(path, FormattableString.Invariant($"items {i} and {j} are equal")));
                        }
                    }
                }

                break;
            default:
                break;
        }
    }

    private static void CheckString(JsonProperty keyword, JsonElement instance, string path, List<string> errors)
    {
        if (instance.ValueKind != JsonValueKind.String)
        {
            return;
        }

        string text = instance.GetString() ?? string.Empty;
        switch (keyword.Name)
        {
            case "minLength" when text.Length < keyword.Value.GetInt32():
                errors.Add(Located(path, FormattableString.Invariant($"the string is shorter than {keyword.Value.GetInt32()}")));
                break;
            case "maxLength" when text.Length > keyword.Value.GetInt32():
                errors.Add(Located(path, FormattableString.Invariant($"the string is longer than {keyword.Value.GetInt32()}")));
                break;
            case "pattern" when !Regex.IsMatch(text, keyword.Value.GetString() ?? string.Empty, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)):
                errors.Add(Located(path, FormattableString.Invariant($"the string does not match the pattern {keyword.Value.GetString()}")));
                break;
            default:
                break;
        }
    }

    private static void CheckNumber(JsonProperty keyword, JsonElement instance, string path, List<string> errors)
    {
        if (instance.ValueKind != JsonValueKind.Number)
        {
            return;
        }

        double value = instance.GetDouble();
        double limit = keyword.Value.GetDouble();
        if (keyword.Name == "minimum" && value < limit)
        {
            errors.Add(Located(path, FormattableString.Invariant($"the number is less than {limit}")));
        }
        else if (keyword.Name == "maximum" && value > limit)
        {
            errors.Add(Located(path, FormattableString.Invariant($"the number is greater than {limit}")));
        }
    }

    private static string Located(string path, string message)
    {
        return (path.Length == 0 ? "/" : path) + ": " + message;
    }
}
