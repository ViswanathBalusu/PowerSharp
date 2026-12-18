// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Conversion.Tests.Text;

/// <summary>
/// A validator for the subset of JSON Schema 2020-12 that <c>schemas/agent/presentation-text.schema.json</c> uses: type, required,
/// properties, additionalProperties, items, minimum, maximum, pattern, enum, const and local <c>$ref</c> to <c>#/$defs/name</c>.
/// The repository allows no JSON Schema library (spec 02 section 2). A keyword outside the subset fails the check instead of being
/// ignored, so the schema cannot grow a constraint that this validator silently skips; annotation keywords (<c>$schema</c>,
/// <c>$id</c>, <c>$defs</c>, <c>title</c>, <c>description</c>) are accepted.
/// </summary>
internal sealed class JsonSchemaSubset
{
    private static readonly HashSet<string> s_annotations = ["$schema", "$id", "$defs", "title", "description"];

    private readonly JsonElement _root;

    internal JsonSchemaSubset(JsonElement root)
    {
        _root = root;
    }

    /// <summary>Validates an instance and returns one message per violation, each starting with the JSON path.</summary>
    internal IReadOnlyList<string> Validate(JsonElement instance)
    {
        var errors = new List<string>();
        Check(_root, instance, "$", errors);
        return errors;
    }

    private static string Index(string path, int index)
    {
        return path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";
    }

    private static bool TypeMatches(string type, JsonElement value)
    {
        return type switch
        {
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "string" => value.ValueKind == JsonValueKind.String,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            _ => throw new InvalidOperationException("Unsupported type keyword: " + type),
        };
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

    private void Check(JsonElement schema, JsonElement instance, string path, List<string> errors)
    {
        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            JsonElement argument = keyword.Value;
            switch (keyword.Name)
            {
                case "$ref":
                    Check(Resolve(argument.GetString()!), instance, path, errors);
                    break;
                case "type":
                    if (!TypeMatches(argument.GetString()!, instance))
                    {
                        errors.Add(path + ": expected " + argument.GetString() + " but found " + instance.ValueKind);
                    }

                    break;
                case "enum":
                    if (!argument.EnumerateArray().Any(candidate => candidate.GetRawText() == instance.GetRawText()))
                    {
                        errors.Add(path + ": " + instance.GetRawText() + " is not one of the allowed values");
                    }

                    break;
                case "const":
                    if (argument.GetRawText() != instance.GetRawText())
                    {
                        errors.Add(path + ": the value must be " + argument.GetRawText());
                    }

                    break;
                case "pattern":
                    if (instance.ValueKind == JsonValueKind.String && !Regex.IsMatch(instance.GetString()!, argument.GetString()!, RegexOptions.CultureInvariant))
                    {
                        errors.Add(path + ": the string does not match " + argument.GetString());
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
                case "properties":
                    if (instance.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonProperty property in instance.EnumerateObject())
                        {
                            if (argument.TryGetProperty(property.Name, out JsonElement propertySchema))
                            {
                                Check(propertySchema, property.Value, path + "." + property.Name, errors);
                            }
                        }
                    }

                    break;
                case "additionalProperties":
                    if (instance.ValueKind == JsonValueKind.Object && argument.ValueKind == JsonValueKind.False)
                    {
                        schema.TryGetProperty("properties", out JsonElement declared);
                        foreach (JsonProperty property in instance.EnumerateObject())
                        {
                            if (declared.ValueKind != JsonValueKind.Object || !declared.TryGetProperty(property.Name, out _))
                            {
                                errors.Add(path + "." + property.Name + ": the property is not allowed");
                            }
                        }
                    }
                    else if (argument.ValueKind != JsonValueKind.False)
                    {
                        throw new InvalidOperationException("Only additionalProperties false is supported.");
                    }

                    break;
                case "items":
                    if (instance.ValueKind == JsonValueKind.Array)
                    {
                        int index = 0;
                        foreach (JsonElement item in instance.EnumerateArray())
                        {
                            Check(argument, item, Index(path, index++), errors);
                        }
                    }

                    break;
                default:
                    if (!s_annotations.Contains(keyword.Name))
                    {
                        throw new InvalidOperationException("The validator does not support the keyword " + keyword.Name);
                    }

                    break;
            }
        }
    }
}
