// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Agents.AgUi.Tests;

/// <summary>
/// Checks JSON against the published schema of AG-UI 1.0. It knows the keywords of JSON Schema 2020-12 that this schema uses, and fails for a schema that uses another one, so
/// that a newer revision is not checked by halves.
/// </summary>
internal sealed class SpecSchema
{
    private const string Name = "Fixtures.ag-ui-1.0/ag-ui.schema.json";

    private static readonly HashSet<string> s_annotations = ["description", "title", "$schema", "$id", "$anchor", "$defs", "default", "contentEncoding"];

    private readonly JsonElement _root;

    private SpecSchema(byte[] file)
    {
        Digest = Convert.ToHexStringLower(SHA256.HashData(file));
        _root = JsonElement.Parse(file);
    }

    internal static SpecSchema Instance { get; } = new(ReadFixture(Name));

    internal string Digest { get; }

    internal static byte[] ReadFixture(string name)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name.Replace('\\', '/')) ?? throw new AssertFailedException("There is no " + name + ".");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>Checks a value against a definition of the schema, or against an event when none is named.</summary>
    /// <returns>What is wrong; nothing when the value is valid.</returns>
    internal IReadOnlyList<string> Validate(JsonElement value, string? definition = null)
    {
        var errors = new List<string>();
        JsonElement schema = definition is null ? _root : _root.GetProperty("$defs").GetProperty(definition);
        _ = Check(schema, value, "$", errors);
        return errors;
    }

    /// <summary>Checks a value, and gets the members that the schema or one that it refers to has a word about.</summary>
    private HashSet<string> Check(JsonElement schema, JsonElement value, string at, List<string> errors)
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        if (schema.ValueKind == JsonValueKind.True)
        {
            return known;
        }

        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            JsonElement rule = keyword.Value;
            switch (keyword.Name)
            {
                case "$ref":
                    known.UnionWith(Check(_root.GetProperty("$defs").GetProperty(rule.GetString()!["#/$defs/".Length..]), value, at, errors));
                    break;
                case "allOf":
                    foreach (JsonElement part in rule.EnumerateArray())
                    {
                        known.UnionWith(Check(part, value, at, errors));
                    }

                    break;
                case "oneOf":
                    CheckOneOf(rule, value, at, errors, known);
                    break;
                case "not":
                    if (IsValid(rule, value))
                    {
                        errors.Add(at + ": the value is one that is not allowed");
                    }

                    break;
                case "type":
                    Require(IsOfType(value, rule.GetString()!), "is no " + rule.GetString());
                    break;
                case "const":
                    Require(JsonElement.DeepEquals(rule, value), "is not " + rule.GetRawText());
                    break;
                case "enum":
                    Require(rule.EnumerateArray().Any(item => JsonElement.DeepEquals(item, value)), "is none of " + rule.GetRawText());
                    break;
                case "required" when value.ValueKind == JsonValueKind.Object:
                    foreach (JsonElement name in rule.EnumerateArray())
                    {
                        Require(value.TryGetProperty(name.GetString()!, out _), "has no " + name.GetString());
                    }

                    break;
                case "properties" when value.ValueKind == JsonValueKind.Object:
                    foreach (JsonProperty property in rule.EnumerateObject())
                    {
                        if (value.TryGetProperty(property.Name, out JsonElement member))
                        {
                            _ = known.Add(property.Name);
                            _ = Check(property.Value, member, at + "." + property.Name, errors);
                        }
                    }

                    break;
                case "items" when value.ValueKind == JsonValueKind.Array:
                    int index = 0;
                    foreach (JsonElement item in value.EnumerateArray())
                    {
                        _ = Check(rule, item, at + "[" + index++ + "]", errors);
                    }

                    break;
                case "minItems" when value.ValueKind == JsonValueKind.Array:
                    Require(value.GetArrayLength() >= rule.GetInt32(), "has too few items");
                    break;
                case "minimum" when value.ValueKind == JsonValueKind.Number:
                    Require(value.GetDouble() >= rule.GetDouble(), "is too small");
                    break;
                case "maximum" when value.ValueKind == JsonValueKind.Number:
                    Require(value.GetDouble() <= rule.GetDouble(), "is too large");
                    break;
                case "pattern" when value.ValueKind == JsonValueKind.String:
                    Require(Regex.IsMatch(value.GetString()!, rule.GetString()!, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(10)), "does not match " + rule.GetString());
                    break;
                case "additionalProperties" when rule.ValueKind == JsonValueKind.True && value.ValueKind == JsonValueKind.Object:
                    known.UnionWith(value.EnumerateObject().Select(member => member.Name));
                    break;
                case "required" or "properties" or "items" or "minItems" or "minimum" or "maximum" or "pattern" or "additionalProperties" or "unevaluatedProperties":
                    break;
                default:
                    Assert.Contains(keyword.Name, s_annotations, "The validator does not know this keyword.");
                    break;
            }
        }

        // It counts what every other keyword of the schema has seen, so it comes last.
        if (schema.TryGetProperty("unevaluatedProperties", out JsonElement closed) && closed.ValueKind == JsonValueKind.False && value.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty member in value.EnumerateObject().Where(member => !known.Contains(member.Name)))
            {
                errors.Add(at + ": " + member.Name + " is not defined");
            }
        }

        return known;

        void Require(bool holds, string message)
        {
            if (!holds)
            {
                errors.Add(at + ": the value " + message);
            }
        }
    }

    private void CheckOneOf(JsonElement rule, JsonElement value, string at, List<string> errors, HashSet<string> known)
    {
        int matches = 0;
        var why = new List<string>();
        foreach (JsonElement choice in rule.EnumerateArray())
        {
            var found = new List<string>();
            HashSet<string> seen = Check(choice, value, at, found);
            if (found.Count == 0)
            {
                matches++;
                known.UnionWith(seen);
            }
            else if (!found.Any(error => error.StartsWith(at + ".type: ", StringComparison.Ordinal) || error.StartsWith(at + ".role: ", StringComparison.Ordinal) || error.StartsWith(at + ".op: ", StringComparison.Ordinal)))
            {
                // The one that was meant.
                why.AddRange(found);
            }
        }

        if (matches != 1)
        {
            errors.Add(at + ": " + matches + " of the choices match");
            errors.AddRange(why);
        }
    }

    private bool IsValid(JsonElement schema, JsonElement value)
    {
        var errors = new List<string>();
        _ = Check(schema, value, "$", errors);
        return errors.Count == 0;
    }

    private static bool IsOfType(JsonElement value, string type)
    {
        return type switch
        {
            "null" => value.ValueKind == JsonValueKind.Null,
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "string" => value.ValueKind == JsonValueKind.String,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            _ => throw new AssertFailedException("No type " + type + "."),
        };
    }
}
