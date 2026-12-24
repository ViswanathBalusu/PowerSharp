// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Agents.Tests.Surfaces;

/// <summary>
/// Checks JSON against the published schemas of A2UI 1.0 and the basic catalog. It knows the keywords of JSON Schema 2020-12 that these use, and fails for another one, so that a
/// newer revision is not checked by halves. A member of a component that no schema has a word about is an error as well, although the schemas would let it pass.
/// </summary>
internal static class A2uiSchema
{
    private const string Catalog = "catalog.json";
    private const string Common = "common_types.json";
    private const string ToRenderer = "agent_to_renderer.json";

    private static readonly HashSet<string> s_annotations =
        ["$schema", "$id", "$defs", "title", "description", "default", "format", "returnType", "allowedParents", "discriminator", "protocolVersion", "unevaluatedProperties"];

    private static readonly Dictionary<string, JsonElement> s_files = new(StringComparer.Ordinal)
    {
        [Catalog] = Load(Catalog),
        [Common] = Load(Common),
        [ToRenderer] = Load(ToRenderer),
        ["agent_to_renderer_list.json"] = Load("agent_to_renderer_list.json"),
        ["renderer_to_agent.json"] = Load("renderer_to_agent.json"),
    };

    internal static byte[] Read(string file)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("A2ui." + file) ?? throw new AssertFailedException("There is no " + file + ".");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>Checks what the host sends: a list of messages, with every component against its own schema.</summary>
    internal static void AssertSurface(JsonElement messages)
    {
        var errors = new List<string>();
        _ = Check("agent_to_renderer_list.json", s_files["agent_to_renderer_list.json"], messages, "$", errors);
        Assert.AreEqual("1.0", s_files[Catalog].GetProperty("protocolVersion").GetString());
        foreach (JsonElement message in messages.EnumerateArray())
        {
            foreach (JsonElement component in message.GetProperty("createSurface").GetProperty("components").EnumerateArray())
            {
                string type = component.GetProperty("component").GetString()!;
                string at = "component " + component.GetProperty("id").GetString();
                if (!s_files[Catalog].GetProperty("components").TryGetProperty(type, out JsonElement schema))
                {
                    errors.Add(at + ": the basic catalog has no " + type);
                    continue;
                }

                HashSet<string> known = Check(Catalog, schema, component, at, errors);
                known.UnionWith(Check(Common, s_files[Common].GetProperty("$defs").GetProperty("ComponentCommon"), component, at, errors));
                errors.AddRange(component.EnumerateObject().Where(member => !known.Contains(member.Name)).Select(member => at + ": nobody knows the member " + member.Name));
            }
        }

        Assert.IsEmpty(errors, string.Join('\n', errors));
    }

    /// <summary>Checks what a renderer sends.</summary>
    internal static void AssertAction(JsonElement message)
    {
        var errors = new List<string>();
        _ = Check("renderer_to_agent.json", s_files["renderer_to_agent.json"], message, "$", errors);
        Assert.IsEmpty(errors, string.Join('\n', errors));
    }

    private static JsonElement Load(string file)
    {
        return JsonElement.Parse(Read(file));
    }

    private static bool IsValid(string file, JsonElement schema, JsonElement value)
    {
        var errors = new List<string>();
        _ = Check(file, schema, value, "$", errors);
        return errors.Count == 0;
    }

    // Gives the members that the schema, or one that it refers to, has a word about.
    private static HashSet<string> Check(string file, JsonElement schema, JsonElement value, string at, List<string> errors)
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
                    (string target, JsonElement found) = Resolve(file, rule.GetString()!);
                    known.UnionWith(Check(target, found, value, at, errors));
                    break;
                case "allOf":
                    foreach (JsonElement part in rule.EnumerateArray())
                    {
                        known.UnionWith(Check(file, part, value, at, errors));
                    }

                    break;
                case "oneOf" or "anyOf":
                    JsonElement[] fits = [.. rule.EnumerateArray().Where(part => IsValid(file, part, value))];
                    if (keyword.Name == "oneOf" ? fits.Length != 1 : fits.Length == 0)
                    {
                        errors.Add($"{at}: {fits.Length} of the alternatives fit {value.GetRawText()}");
                    }

                    foreach (JsonElement part in fits)
                    {
                        known.UnionWith(Check(file, part, value, at, errors));
                    }

                    break;
                case "not":
                    Require(!IsValid(file, rule, value), "is one that is not allowed");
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
                case "pattern":
                    Require(value.ValueKind != JsonValueKind.String || Matches(value.GetString()!, rule.GetString()!), "does not match " + rule.GetString());
                    break;
                case "minItems":
                    Require(value.ValueKind != JsonValueKind.Array || value.GetArrayLength() >= rule.GetInt32(), "has too few items");
                    break;
                case "minProperties":
                    Require(value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() >= rule.GetInt32(), "has too few members");
                    break;
                case "maxProperties":
                    Require(value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() <= rule.GetInt32(), "has too many members");
                    break;
                case "items":
                    int index = 0;
                    foreach (JsonElement item in value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : default)
                    {
                        _ = Check(file, rule, item, $"{at}[{index++}]", errors);
                    }

                    break;
                case "required":
                    foreach (JsonElement name in rule.EnumerateArray())
                    {
                        Require(value.ValueKind != JsonValueKind.Object || value.TryGetProperty(name.GetString()!, out _), "has no " + name.GetString());
                    }

                    break;
                case "propertyNames":
                    foreach (JsonProperty member in MembersOf(value))
                    {
                        _ = Check(file, rule, JsonSerializer.SerializeToElement(member.Name), at + " name", errors);
                    }

                    break;
                case "properties":
                    foreach (JsonProperty member in MembersOf(value))
                    {
                        if (rule.TryGetProperty(member.Name, out JsonElement property))
                        {
                            _ = known.Add(member.Name);
                            _ = Check(file, property, member.Value, at + "." + member.Name, errors);
                        }
                    }

                    break;
                case "patternProperties":
                    break;
                case "additionalProperties":
                    bool hasPatterns = schema.TryGetProperty("patternProperties", out JsonElement patterns);
                    foreach (JsonProperty member in MembersOf(value))
                    {
                        bool isNamed = (schema.TryGetProperty("properties", out JsonElement named) && named.TryGetProperty(member.Name, out _))
                            || (hasPatterns && patterns.EnumerateObject().Any(pattern => Matches(member.Name, pattern.Name)));
                        if (isNamed || rule.ValueKind == JsonValueKind.True)
                        {
                            _ = known.Add(member.Name);
                        }
                        else if (rule.ValueKind == JsonValueKind.False)
                        {
                            errors.Add(at + ": the member " + member.Name + " does not belong there");
                        }
                        else
                        {
                            _ = known.Add(member.Name);
                            _ = Check(file, rule, member.Value, at + "." + member.Name, errors);
                        }
                    }

                    break;
                default:
                    Assert.Contains(keyword.Name, s_annotations, "The validator does not know this keyword.");
                    break;
            }
        }

        return known;

        void Require(bool condition, string problem)
        {
            if (!condition)
            {
                errors.Add(at + ": the value " + problem);
            }
        }
    }

    private static (string File, JsonElement Schema) Resolve(string file, string reference)
    {
        string[] parts = reference.Split('#');
        string target = parts[0].Length == 0 ? file : parts[0][(parts[0].LastIndexOf('/') + 1)..];
        JsonElement schema = s_files[target];
        foreach (string name in parts.Length > 1 ? parts[1].Split('/', StringSplitOptions.RemoveEmptyEntries) : [])
        {
            schema = schema.GetProperty(name);
        }

        return (target, schema);
    }

    private static JsonElement.ObjectEnumerator MembersOf(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Object ? value.EnumerateObject() : default;
    }

    // .NET has no names for the two properties of Unicode. These are what they hold for the letters and digits that the host uses, and no more.
    private static bool Matches(string text, string pattern)
    {
        string known = pattern.Replace(@"\p{XID_Start}", @"\p{L}", StringComparison.Ordinal).Replace(@"\p{XID_Continue}", @"\p{L}\p{Nd}_", StringComparison.Ordinal);
        return Regex.IsMatch(text, known, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(10));
    }

    private static bool IsOfType(JsonElement value, string type)
    {
        return type switch
        {
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "string" => value.ValueKind == JsonValueKind.String,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            _ => throw new AssertFailedException("The validator does not know the type " + type + "."),
        };
    }
}
