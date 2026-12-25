// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Eng.Sbom;

/// <summary>
/// A validator for the part of JSON Schema draft-07 that the pinned SBOM schemas of <c>eng/schemas/sbom/</c> use (spec 02 section 2
/// allows no JSON Schema library). A keyword outside that part throws <see cref="NotSupportedException"/>, so a newer schema cannot
/// add a constraint that is silently skipped. <c>format</c> is an annotation, as draft-07 allows.
/// </summary>
internal sealed class Draft7SchemaValidator
{
    private const int MaxDepth = 256;
    private const int MaxFindings = 50;

    private static readonly HashSet<string> s_keywords = new(StringComparer.Ordinal)
    {
        "$schema", "$id", "$comment", "title", "description", "default", "examples", "deprecated", "meta:enum", "definitions", "format",
        "$ref", "type", "enum", "const", "required", "properties", "additionalProperties", "items", "additionalItems", "minItems",
        "maxItems", "uniqueItems", "minLength", "maxLength", "pattern", "minimum", "maximum", "allOf", "anyOf", "oneOf", "if", "then",
    };

    private readonly Dictionary<string, JsonElement> _documents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Regex> _patterns = new(StringComparer.Ordinal);

    /// <summary>Adds a schema document that <c>$ref</c> can name by <paramref name="fileName"/>.</summary>
    public void Add(string fileName, JsonElement schema)
    {
        _documents[fileName] = schema;
    }

    /// <summary>One message per violation, each starting with the JSON pointer into the instance; empty when it is valid.</summary>
    public IReadOnlyList<string> Validate(string fileName, JsonElement instance)
    {
        List<string> findings = [];
        Check(fileName, _documents[fileName], instance, string.Empty, findings, 0);
        return findings;
    }

    private static bool IsType(string type, JsonElement value)
    {
        return type switch
        {
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "string" => value.ValueKind == JsonValueKind.String,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number && value.GetDecimal() % 1 == 0,
            "null" => value.ValueKind == JsonValueKind.Null,
            _ => throw new NotSupportedException($"the type '{type}' is not a JSON Schema type"),
        };
    }

    private void Check(string file, JsonElement schema, JsonElement value, string path, List<string> findings, int depth)
    {
        if (findings.Count >= MaxFindings)
        {
            return;
        }

        if (depth > MaxDepth)
        {
            findings.Add($"{path}: nested deeper than {MaxDepth.ToString(CultureInfo.InvariantCulture)} levels");
            return;
        }

        if (schema.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            if (schema.ValueKind == JsonValueKind.False)
            {
                findings.Add($"{path}: not allowed");
            }

            return;
        }

        // In draft-07 the keywords next to $ref have no effect.
        if (schema.TryGetProperty("$ref", out JsonElement reference))
        {
            (string target, JsonElement resolved) = Resolve(file, reference.GetString()!);
            Check(target, resolved, value, path, findings, depth + 1);
            return;
        }

        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            if (!s_keywords.Contains(keyword.Name))
            {
                throw new NotSupportedException($"{file}: the keyword '{keyword.Name}' is not supported");
            }

            Apply(file, schema, keyword, value, path, findings, depth);
        }
    }

    private void Apply(string file, JsonElement schema, JsonProperty keyword, JsonElement value, string path, List<string> findings, int depth)
    {
        JsonElement argument = keyword.Value;
        switch (keyword.Name)
        {
            case "type":
                bool typed = argument.ValueKind == JsonValueKind.Array
                    ? argument.EnumerateArray().Any(t => IsType(t.GetString()!, value))
                    : IsType(argument.GetString()!, value);
                if (!typed)
                {
                    findings.Add($"{path}: is not of type {argument.GetRawText()}");
                }

                break;
            case "enum":
                if (!argument.EnumerateArray().Any(option => JsonElement.DeepEquals(option, value)))
                {
                    findings.Add($"{path}: is not one of the enumerated values");
                }

                break;
            case "const":
                if (!JsonElement.DeepEquals(argument, value))
                {
                    findings.Add($"{path}: must be {argument.GetRawText()}");
                }

                break;
            case "required" when value.ValueKind == JsonValueKind.Object:
                foreach (JsonElement name in argument.EnumerateArray())
                {
                    if (!value.TryGetProperty(name.GetString()!, out _))
                    {
                        findings.Add($"{path}: the required property '{name.GetString()}' is missing");
                    }
                }

                break;
            case "properties" when value.ValueKind == JsonValueKind.Object:
                foreach (JsonProperty member in value.EnumerateObject())
                {
                    if (argument.TryGetProperty(member.Name, out JsonElement memberSchema))
                    {
                        Check(file, memberSchema, member.Value, path + "/" + member.Name, findings, depth + 1);
                    }
                }

                break;
            case "additionalProperties" when value.ValueKind == JsonValueKind.Object:
                bool hasProperties = schema.TryGetProperty("properties", out JsonElement properties);
                foreach (JsonProperty member in value.EnumerateObject())
                {
                    if (!(hasProperties && properties.TryGetProperty(member.Name, out _)))
                    {
                        Check(file, argument, member.Value, path + "/" + member.Name, findings, depth + 1);
                    }
                }

                break;
            case "items" when value.ValueKind == JsonValueKind.Array:
                CheckItems(file, schema, argument, value, path, findings, depth);
                break;
            case "minItems" when value.ValueKind == JsonValueKind.Array && value.GetArrayLength() < argument.GetInt32():
            case "maxItems" when value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > argument.GetInt32():
                findings.Add($"{path}: the number of items breaks {keyword.Name} {argument.GetRawText()}");
                break;
            case "uniqueItems" when value.ValueKind == JsonValueKind.Array && argument.GetBoolean():
                JsonElement[] items = [.. value.EnumerateArray()];
                for (int i = 0; i < items.Length; i++)
                {
                    for (int j = i + 1; j < items.Length; j++)
                    {
                        if (JsonElement.DeepEquals(items[i], items[j]))
                        {
                            findings.Add($"{path}: the items are not unique");
                            return;
                        }
                    }
                }

                break;
            case "minLength" when value.ValueKind == JsonValueKind.String && value.GetString()!.EnumerateRunes().Count() < argument.GetInt32():
            case "maxLength" when value.ValueKind == JsonValueKind.String && value.GetString()!.EnumerateRunes().Count() > argument.GetInt32():
                findings.Add($"{path}: the length breaks {keyword.Name} {argument.GetRawText()}");
                break;
            case "pattern" when value.ValueKind == JsonValueKind.String:
                if (!Pattern(argument.GetString()!).IsMatch(value.GetString()!))
                {
                    findings.Add($"{path}: does not match the pattern {argument.GetString()}");
                }

                break;
            case "minimum" when value.ValueKind == JsonValueKind.Number && value.GetDecimal() < argument.GetDecimal():
            case "maximum" when value.ValueKind == JsonValueKind.Number && value.GetDecimal() > argument.GetDecimal():
                findings.Add($"{path}: breaks {keyword.Name} {argument.GetRawText()}");
                break;
            case "allOf":
                foreach (JsonElement part in argument.EnumerateArray())
                {
                    Check(file, part, value, path, findings, depth + 1);
                }

                break;
            case "anyOf":
                if (!argument.EnumerateArray().Any(part => Matches(file, part, value, depth)))
                {
                    findings.Add($"{path}: matches none of the anyOf alternatives");
                }

                break;
            case "oneOf":
                int matching = argument.EnumerateArray().Count(part => Matches(file, part, value, depth));
                if (matching != 1)
                {
                    findings.Add($"{path}: matches {matching.ToString(CultureInfo.InvariantCulture)} of the oneOf alternatives, not exactly one");
                }

                break;
            case "if" when schema.TryGetProperty("then", out JsonElement then) && Matches(file, argument, value, depth):
                Check(file, then, value, path, findings, depth + 1);
                break;
            default:
                break;
        }
    }

    private void CheckItems(string file, JsonElement schema, JsonElement argument, JsonElement value, string path, List<string> findings, int depth)
    {
        int index = 0;
        foreach (JsonElement item in value.EnumerateArray())
        {
            string itemPath = path + "/" + index.ToString(CultureInfo.InvariantCulture);
            if (argument.ValueKind != JsonValueKind.Array)
            {
                Check(file, argument, item, itemPath, findings, depth + 1);
            }
            else if (index < argument.GetArrayLength())
            {
                Check(file, argument[index], item, itemPath, findings, depth + 1);
            }
            else if (schema.TryGetProperty("additionalItems", out JsonElement additional))
            {
                Check(file, additional, item, itemPath, findings, depth + 1);
            }

            index++;
        }
    }

    private bool Matches(string file, JsonElement schema, JsonElement value, int depth)
    {
        List<string> findings = [];
        Check(file, schema, value, string.Empty, findings, depth + 1);
        return findings.Count == 0;
    }

    private Regex Pattern(string pattern)
    {
        if (!_patterns.TryGetValue(pattern, out Regex? regex))
        {
            regex = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            _patterns.Add(pattern, regex);
        }

        return regex;
    }

    private (string File, JsonElement Schema) Resolve(string file, string reference)
    {
        int hash = reference.IndexOf('#', StringComparison.Ordinal);
        string target = hash < 0 ? reference : reference[..hash];
        target = target.Length == 0 ? file : target[(target.LastIndexOf('/') + 1)..];
        if (!_documents.TryGetValue(target, out JsonElement schema))
        {
            throw new NotSupportedException($"{file}: the referenced schema '{reference}' is not loaded");
        }

        string pointer = hash < 0 ? string.Empty : reference[(hash + 1)..];
        foreach (string token in pointer.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            schema = schema.GetProperty(token.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal));
        }

        return (target, schema);
    }
}
