// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>
/// A validator for the subset of JSON Schema 2020-12 that <c>eng/diagnostics/registry.schema.json</c> uses. The
/// repository allows no JSON Schema library (spec 02 section 2), so the registry tests check the file with this class.
/// Supported: type, enum, const, properties, required, additionalProperties, items, minItems, uniqueItems, minLength,
/// minProperties, maxProperties, minimum, maximum, pattern, propertyNames, allOf, anyOf, not, if/then/else and local
/// <c>$ref</c> to <c>#/$defs/name</c>. Other keywords (title, description, $id, $schema) are ignored.
/// </summary>
internal sealed class MiniJsonSchema
{
    private readonly JsonElement _root;

    public MiniJsonSchema(JsonElement root)
    {
        _root = root;
    }

    /// <summary>Validates an instance and returns one message per violation, each starting with the JSON path.</summary>
    public IReadOnlyList<string> Validate(JsonElement instance)
    {
        var errors = new List<string>();
        Check(_root, instance, "$", errors);
        return errors;
    }

    private static bool TypeMatches(string type, JsonElement value)
    {
        return type switch
        {
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "string" => value.ValueKind == JsonValueKind.String,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "null" => value.ValueKind == JsonValueKind.Null,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            _ => throw new InvalidOperationException("Unsupported type keyword: " + type),
        };
    }

    private static bool JsonEquals(JsonElement a, JsonElement b)
    {
        return a.ValueKind == b.ValueKind && a.GetRawText() == b.GetRawText();
    }

    private static string Child(string path, string name)
    {
        return path + "." + name;
    }

    private JsonElement Resolve(string reference)
    {
        const string Prefix = "#/";
        if (!reference.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Only local references are supported: " + reference);
        }

        JsonElement current = _root;
        foreach (string segment in reference[Prefix.Length..].Split('/'))
        {
            current = current.GetProperty(segment);
        }

        return current;
    }

    private bool IsValid(JsonElement schema, JsonElement instance)
    {
        var errors = new List<string>();
        Check(schema, instance, "$", errors);
        return errors.Count == 0;
    }

    private void Check(JsonElement schema, JsonElement instance, string path, List<string> errors)
    {
        if (schema.ValueKind == JsonValueKind.True)
        {
            return;
        }

        if (schema.ValueKind == JsonValueKind.False)
        {
            errors.Add(path + ": no value is allowed here");
            return;
        }

        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            JsonElement argument = keyword.Value;
            switch (keyword.Name)
            {
                case "$ref":
                    Check(Resolve(argument.GetString()!), instance, path, errors);
                    break;
                case "type":
                    CheckType(argument, instance, path, errors);
                    break;
                case "enum":
                    if (!argument.EnumerateArray().Any(candidate => JsonEquals(candidate, instance)))
                    {
                        errors.Add(path + ": " + instance.GetRawText() + " is not one of the allowed values");
                    }

                    break;
                case "const":
                    if (!JsonEquals(argument, instance))
                    {
                        errors.Add(path + ": the value must be " + argument.GetRawText());
                    }

                    break;
                case "pattern":
                    if (instance.ValueKind == JsonValueKind.String && !Regex.IsMatch(instance.GetString()!, argument.GetString()!, RegexOptions.CultureInvariant))
                    {
                        errors.Add(path + ": '" + instance.GetString() + "' does not match " + argument.GetString());
                    }

                    break;
                case "minLength":
                    if (instance.ValueKind == JsonValueKind.String && instance.GetString()!.Length < argument.GetInt32())
                    {
                        errors.Add(path + ": the string is shorter than " + argument.GetInt32().ToString(CultureInfo.InvariantCulture));
                    }

                    break;
                case "minimum":
                    if (instance.ValueKind == JsonValueKind.Number && instance.GetDouble() < argument.GetDouble())
                    {
                        errors.Add(path + ": the number is below " + argument.GetRawText());
                    }

                    break;
                case "maximum":
                    if (instance.ValueKind == JsonValueKind.Number && instance.GetDouble() > argument.GetDouble())
                    {
                        errors.Add(path + ": the number is above " + argument.GetRawText());
                    }

                    break;
                case "properties":
                    CheckProperties(argument, instance, path, errors);
                    break;
                case "additionalProperties":
                    CheckAdditionalProperties(schema, argument, instance, path, errors);
                    break;
                case "required":
                    if (instance.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonElement name in argument.EnumerateArray())
                        {
                            if (!instance.TryGetProperty(name.GetString()!, out _))
                            {
                                errors.Add(path + ": the required property '" + name.GetString() + "' is missing");
                            }
                        }
                    }

                    break;
                case "propertyNames":
                    if (instance.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonProperty property in instance.EnumerateObject())
                        {
                            using var name = JsonDocument.Parse(JsonSerializer.Serialize(property.Name));
                            Check(argument, name.RootElement, Child(path, property.Name) + "(name)", errors);
                        }
                    }

                    break;
                case "minProperties":
                    if (instance.ValueKind == JsonValueKind.Object && instance.EnumerateObject().Count() < argument.GetInt32())
                    {
                        errors.Add(path + ": the object has fewer than " + argument.GetInt32().ToString(CultureInfo.InvariantCulture) + " properties");
                    }

                    break;
                case "maxProperties":
                    if (instance.ValueKind == JsonValueKind.Object && instance.EnumerateObject().Count() > argument.GetInt32())
                    {
                        errors.Add(path + ": the object has more than " + argument.GetInt32().ToString(CultureInfo.InvariantCulture) + " properties");
                    }

                    break;
                case "items":
                    if (instance.ValueKind == JsonValueKind.Array)
                    {
                        int index = 0;
                        foreach (JsonElement item in instance.EnumerateArray())
                        {
                            Check(argument, item, path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]", errors);
                            index++;
                        }
                    }

                    break;
                case "minItems":
                    if (instance.ValueKind == JsonValueKind.Array && instance.GetArrayLength() < argument.GetInt32())
                    {
                        errors.Add(path + ": the array has fewer than " + argument.GetInt32().ToString(CultureInfo.InvariantCulture) + " items");
                    }

                    break;
                case "uniqueItems":
                    if (argument.GetBoolean() && instance.ValueKind == JsonValueKind.Array)
                    {
                        string[] raw = instance.EnumerateArray().Select(item => item.GetRawText()).ToArray();
                        if (raw.Distinct(StringComparer.Ordinal).Count() != raw.Length)
                        {
                            errors.Add(path + ": the array items are not unique");
                        }
                    }

                    break;
                case "allOf":
                    foreach (JsonElement part in argument.EnumerateArray())
                    {
                        Check(part, instance, path, errors);
                    }

                    break;
                case "anyOf":
                    if (!argument.EnumerateArray().Any(part => IsValid(part, instance)))
                    {
                        errors.Add(path + ": none of the anyOf alternatives match");
                    }

                    break;
                case "not":
                    if (IsValid(argument, instance))
                    {
                        errors.Add(path + ": the value matches a schema that it must not match");
                    }

                    break;
                case "if":
                    CheckConditional(schema, argument, instance, path, errors);
                    break;
                default:
                    break;
            }
        }
    }

    private void CheckConditional(JsonElement schema, JsonElement condition, JsonElement instance, string path, List<string> errors)
    {
        if (IsValid(condition, instance))
        {
            if (schema.TryGetProperty("then", out JsonElement then))
            {
                Check(then, instance, path, errors);
            }
        }
        else if (schema.TryGetProperty("else", out JsonElement otherwise))
        {
            Check(otherwise, instance, path, errors);
        }
    }

    private static void CheckType(JsonElement argument, JsonElement instance, string path, List<string> errors)
    {
        string[] types = argument.ValueKind == JsonValueKind.Array
            ? argument.EnumerateArray().Select(t => t.GetString()!).ToArray()
            : [argument.GetString()!];
        if (!types.Any(type => TypeMatches(type, instance)))
        {
            errors.Add(path + ": expected " + string.Join(" or ", types) + " but found " + instance.ValueKind);
        }
    }

    private void CheckProperties(JsonElement declared, JsonElement instance, string path, List<string> errors)
    {
        if (instance.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (JsonProperty property in instance.EnumerateObject())
        {
            if (declared.TryGetProperty(property.Name, out JsonElement propertySchema))
            {
                Check(propertySchema, property.Value, Child(path, property.Name), errors);
            }
        }
    }

    private void CheckAdditionalProperties(JsonElement schema, JsonElement additional, JsonElement instance, string path, List<string> errors)
    {
        if (instance.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        schema.TryGetProperty("properties", out JsonElement declared);
        foreach (JsonProperty property in instance.EnumerateObject())
        {
            bool isDeclared = declared.ValueKind == JsonValueKind.Object && declared.TryGetProperty(property.Name, out _);
            if (isDeclared)
            {
                continue;
            }

            if (additional.ValueKind == JsonValueKind.False)
            {
                errors.Add(Child(path, property.Name) + ": the property is not allowed");
            }
            else if (additional.ValueKind == JsonValueKind.Object)
            {
                Check(additional, property.Value, Child(path, property.Name), errors);
            }
        }
    }
}
