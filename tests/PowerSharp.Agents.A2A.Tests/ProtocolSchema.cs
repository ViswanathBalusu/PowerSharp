// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>
/// Checks values against the published definition of A2A 1.0: the names and types come from its JSON Schema, and which members are required or exclude each other from the
/// definition itself. A keyword that is not known here is an error, so that nothing of the schema is passed over.
/// </summary>
internal sealed partial class ProtocolSchema
{
    private const string Suffix = ".jsonschema.json";

    private readonly Dictionary<string, JsonElement> _definitions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (List<string> Required, List<List<string>> Choices)> _messages = new(StringComparer.Ordinal);

    private ProtocolSchema(byte[] schema, byte[] definition)
    {
        Digests = [Convert.ToHexStringLower(SHA256.HashData(schema)), Convert.ToHexStringLower(SHA256.HashData(definition))];
        foreach (JsonProperty item in JsonElement.Parse(schema).GetProperty("definitions").EnumerateObject())
        {
            _definitions.Add(item.Name.Replace(" ", string.Empty, StringComparison.Ordinal), item.Value);
        }

        ReadMessages(Encoding.UTF8.GetString(definition));
    }

    internal static ProtocolSchema Instance { get; } = new(ReadFixture("Fixtures.a2a-1.0/a2a.schema.json"), ReadFixture("Fixtures.a2a-1.0/a2a.proto"));

    internal IReadOnlyList<string> Digests { get; }

    internal static byte[] ReadFixture(string name)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new AssertFailedException("There is no " + name + ".");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>Gets the members of a message that the definition requires.</summary>
    internal IReadOnlyList<string> RequiredOf(string message)
    {
        return _messages[message].Required;
    }

    /// <summary>Checks a value against a message of the definition.</summary>
    /// <returns>What is wrong; nothing when the value is valid.</returns>
    internal IReadOnlyList<string> Validate(JsonElement value, string message)
    {
        var errors = new List<string>();
        CheckMessage(message, value, "$", errors);
        return errors;
    }

    internal void AssertValid(JsonElement value, string message)
    {
        IReadOnlyList<string> errors = Validate(value, message);
        Assert.IsEmpty(errors, message + ": " + string.Join('\n', errors) + "\n" + value.GetRawText());
    }

    private void CheckMessage(string message, JsonElement value, string at, List<string> errors)
    {
        Check(_definitions[message], value, at, errors);
        if (value.ValueKind != JsonValueKind.Object || !_messages.TryGetValue(message, out (List<string> Required, List<List<string>> Choices) rules))
        {
            return;
        }

        errors.AddRange(rules.Required.Where(name => !value.TryGetProperty(name, out _)).Select(name => at + ": the value has no " + name));
        errors.AddRange(rules.Choices.Where(names => names.Count(name => value.TryGetProperty(name, out _)) != 1).Select(names => at + ": the value has not one of " + string.Join(", ", names)));
    }

    private void Check(JsonElement schema, JsonElement value, string at, List<string> errors)
    {
        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            JsonElement rule = keyword.Value;
            switch (keyword.Name)
            {
                case "$ref":
                    string name = rule.GetString()!;
                    name = name[(name.LastIndexOf('.', name.Length - Suffix.Length - 1) + 1)..^Suffix.Length];
                    CheckMessage(name, value, at, errors);
                    break;
                case "type":
                    Require(IsOfType(value, rule.GetString()!), "is no " + rule.GetString());
                    break;
                case "enum":
                    Require(rule.EnumerateArray().Any(item => JsonElement.DeepEquals(item, value)), "is none of " + rule.GetRawText());
                    break;
                case "anyOf":
                    Require(rule.EnumerateArray().Any(choice => IsValid(choice, value)), "is none of the choices");
                    break;
                case "pattern" when value.ValueKind == JsonValueKind.String:
                    Require(Regex.IsMatch(value.GetString()!, rule.GetString()!, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(10)), "does not match " + rule.GetString());
                    break;
                case "minimum" when value.ValueKind == JsonValueKind.Number:
                    Require(value.GetDouble() >= rule.GetDouble(), "is too small");
                    break;
                case "maximum" when value.ValueKind == JsonValueKind.Number:
                    Require(value.GetDouble() <= rule.GetDouble(), "is too large");
                    break;
                case "format" when value.ValueKind == JsonValueKind.String:
                    Assert.AreEqual("date-time", rule.GetString());
                    Require(DateTimeOffset.TryParseExact(value.GetString(), "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _), "is no time in UTC");
                    break;
                case "items" when value.ValueKind == JsonValueKind.Array:
                    int index = 0;
                    foreach (JsonElement item in value.EnumerateArray())
                    {
                        Check(rule, item, at + "[" + index++ + "]", errors);
                    }

                    break;
                case "properties" when value.ValueKind == JsonValueKind.Object:
                    foreach (JsonProperty property in rule.EnumerateObject())
                    {
                        if (value.TryGetProperty(property.Name, out JsonElement member))
                        {
                            Check(property.Value, member, at + "." + property.Name, errors);
                        }
                    }

                    break;
                case "additionalProperties" when value.ValueKind == JsonValueKind.Object:
                    CheckOthers(schema, rule, value, at, errors);
                    break;

                // The spelling with underscores is for readers. What is written has the other one, so the pattern counts as unknown.
                case "patternProperties" or "propertyNames" or "$schema" or "title" or "description" or "default":
                case "pattern" or "minimum" or "maximum" or "format" or "items" or "properties" or "additionalProperties":
                    break;
                default:
                    Assert.Fail("The validator does not know the keyword " + keyword.Name + ".");
                    break;
            }
        }

        void Require(bool holds, string message)
        {
            if (!holds)
            {
                errors.Add(at + ": the value " + message);
            }
        }
    }

    private void CheckOthers(JsonElement schema, JsonElement rule, JsonElement value, string at, List<string> errors)
    {
        JsonElement known = schema.TryGetProperty("properties", out JsonElement properties) ? properties : JsonElement.Parse("{}");
        foreach (JsonProperty member in value.EnumerateObject().Where(member => !known.TryGetProperty(member.Name, out _)))
        {
            if (rule.ValueKind == JsonValueKind.False)
            {
                errors.Add(at + ": " + member.Name + " is not defined");
            }
            else if (rule.ValueKind == JsonValueKind.Object)
            {
                Check(rule, member.Value, at + "." + member.Name, errors);
            }
        }
    }

    private bool IsValid(JsonElement schema, JsonElement value)
    {
        var errors = new List<string>();
        Check(schema, value, "$", errors);
        return errors.Count == 0;
    }

    private static bool IsOfType(JsonElement value, string type)
    {
        return type switch
        {
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "string" => value.ValueKind == JsonValueKind.String,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            "number" => value.ValueKind == JsonValueKind.Number,
            "null" => value.ValueKind == JsonValueKind.Null,
            _ => throw new AssertFailedException("No type " + type + "."),
        };
    }

    // The messages of the definition are not nested, and a field is on one line.
    private void ReadMessages(string definition)
    {
        List<string>? choice = null;
        (List<string> Required, List<List<string>> Choices)? message = null;
        foreach (string line in definition.Split('\n'))
        {
            if (MessageLine().Match(line) is { Success: true } begin)
            {
                message = ([], []);
                _messages.Add(begin.Groups[1].Value, message.Value);
            }
            else if (message is null)
            {
                continue;
            }
            else if (line == "}")
            {
                message = null;
            }
            else if (line.StartsWith("  oneof ", StringComparison.Ordinal))
            {
                choice = [];
                message.Value.Choices.Add(choice);
            }
            else if (line == "  }")
            {
                choice = null;
            }
            else if (FieldLine().Match(line) is { Success: true } field)
            {
                string name = CamelCase().Replace(field.Groups[1].Value, static match => match.Value[1..].ToUpperInvariant());
                choice?.Add(name);
                if (line.Contains("(google.api.field_behavior) = REQUIRED", StringComparison.Ordinal))
                {
                    message.Value.Required.Add(name);
                }
            }
        }
    }

    [GeneratedRegex("^message (\\w+) \\{")]
    private static partial Regex MessageLine();

    [GeneratedRegex("^\\s+(?!//)[\\w.<>, ]+ (\\w+) = \\d+[ ;]")]
    private static partial Regex FieldLine();

    [GeneratedRegex("_[a-z0-9]")]
    private static partial Regex CamelCase();
}
