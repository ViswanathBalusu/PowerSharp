// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>The JSON types of the <c>type</c> keyword as flags.</summary>
[Flags]
internal enum SchemaTypes
{
    None = 0,
    Null = 1,
    Boolean = 2,
    Object = 4,
    Array = 8,
    Number = 16,
    String = 32,
    Integer = 64,
}

/// <summary>A schema that tells the one member that selects an alternative of <c>oneOf</c> or <c>anyOf</c>.</summary>
internal sealed class SchemaDiscriminator
{
    public SchemaDiscriminator(string name, Dictionary<string, SchemaNode> branches)
    {
        Name = name;
        Branches = branches;
        Values = [.. branches.Keys];
    }

    /// <summary>Gets the member name, for example <c>op</c>.</summary>
    public string Name { get; }

    /// <summary>Gets the alternative by the constant that the member must have.</summary>
    public Dictionary<string, SchemaNode> Branches { get; }

    /// <summary>Gets the constants in schema order.</summary>
    public string[] Values { get; }
}

/// <summary>One compiled schema (object or boolean) of a <see cref="JsonSchemaValidator"/>: the keywords it applies, already checked.</summary>
internal sealed class SchemaNode
{
    public SchemaNode(string pointer)
    {
        Pointer = pointer;
    }

    /// <summary>Gets the JSON Pointer of the schema in its document: the base of the pointers of the keywords it reports.</summary>
    public string Pointer { get; }

    /// <summary>Gets or sets the value of a boolean schema.</summary>
    public bool? Boolean { get; set; }

    /// <summary>Gets or sets the schema that <c>$ref</c> names.</summary>
    public SchemaNode? Ref { get; set; }

    public bool HasType { get; set; }

    public SchemaTypes Types { get; set; }

    public JsonElement[]? Enum { get; set; }

    public bool HasConst { get; set; }

    public JsonElement ConstValue { get; set; }

    public JsonElement? Minimum { get; set; }

    public JsonElement? Maximum { get; set; }

    public JsonElement? ExclusiveMinimum { get; set; }

    public JsonElement? ExclusiveMaximum { get; set; }

    public JsonElement? MultipleOf { get; set; }

    public long? MinLength { get; set; }

    public long? MaxLength { get; set; }

    public string? PatternText { get; set; }

    public Regex? Pattern { get; set; }

    public SchemaNode? Items { get; set; }

    public long? MinItems { get; set; }

    public long? MaxItems { get; set; }

    public bool UniqueItems { get; set; }

    public string[]? Required { get; set; }

    public Dictionary<string, SchemaNode>? Properties { get; set; }

    public string[] PropertyNames { get; set; } = [];

    public SchemaNode? AdditionalProperties { get; set; }

    public long? MinProperties { get; set; }

    public long? MaxProperties { get; set; }

    public SchemaNode[]? AnyOf { get; set; }

    public SchemaDiscriminator? AnyOfDiscriminator { get; set; }

    public SchemaNode[]? OneOf { get; set; }

    public SchemaDiscriminator? OneOfDiscriminator { get; set; }
}

/// <summary>
/// Turns a JSON Schema document into a <see cref="SchemaNode"/> tree and fails, with a message that names the location, for anything the
/// validator does not support. Local references (<c>#</c> and <c>#/pointer</c>) are resolved once, so recursive schemas become cyclic
/// graphs; every schema under <c>$defs</c> is compiled even when nothing refers to it, so that a problem is found when the validator is
/// created and not when a value happens to reach it.
/// </summary>
internal sealed class JsonSchemaCompiler
{
    private const int MaxCompileDepth = 256;
    private const int MaxNodes = 100_000;

    // Keywords of 2020-12 that this validator does not implement. A schema that has one is refused: a validator that ignored them would
    // accept values that the schema rejects.
    private static readonly string[] s_unsupported =
    [
        "allOf", "not", "if", "then", "else", "patternProperties", "prefixItems", "contains", "minContains", "maxContains", "dependentRequired",
        "dependentSchemas", "propertyNames", "unevaluatedProperties", "unevaluatedItems", "$anchor", "$dynamicRef", "$dynamicAnchor", "$vocabulary",
    ];

    private readonly JsonElement _root;
    private readonly JsonSchemaLimits _limits;
    private readonly Dictionary<string, SchemaNode> _nodes = new(StringComparer.Ordinal);

    private JsonSchemaCompiler(JsonElement root, JsonSchemaLimits limits)
    {
        _root = root;
        _limits = limits;
    }

    /// <summary>Gets the keywords that the validator evaluates, for <see cref="JsonSchemaValidator.SupportedKeywords"/>.</summary>
    public static IReadOnlyList<string> Keywords { get; } =
    [
        "type", "enum", "const", "minimum", "maximum", "exclusiveMinimum", "exclusiveMaximum", "multipleOf", "minLength", "maxLength", "pattern",
        "items", "minItems", "maxItems", "uniqueItems", "required", "properties", "additionalProperties", "minProperties", "maxProperties",
        "anyOf", "oneOf", "$ref",
    ];

    /// <summary>Compiles a schema document.</summary>
    /// <param name="root">The document, a JSON object or boolean that does not depend on a disposable document.</param>
    /// <param name="limits">The limits; the pattern timeout applies to the regular expressions.</param>
    /// <returns>The root node.</returns>
    /// <exception cref="ArgumentException">The schema is not valid or uses a keyword that the validator does not support.</exception>
    public static SchemaNode Compile(JsonElement root, JsonSchemaLimits limits)
    {
        var compiler = new JsonSchemaCompiler(root, limits);
        SchemaNode node = compiler.CompileAt(root, string.Empty, 0);
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("$defs", out JsonElement defs))
        {
            if (defs.ValueKind != JsonValueKind.Object)
            {
                throw Fail(string.Empty + "/$defs", "must be an object of schemas");
            }

            foreach (JsonProperty definition in defs.EnumerateObject())
            {
                _ = compiler.CompileAt(definition.Value, "/$defs/" + Escape(definition.Name), 0);
            }
        }

        return node;
    }

    private static ArgumentException Fail(string pointer, string problem)
    {
        return new ArgumentException("The schema at " + (pointer.Length == 0 ? "its root" : pointer) + " " + problem + ".");
    }

    private static string Escape(string name)
    {
        return name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    }

    private SchemaNode CompileAt(JsonElement element, string pointer, int depth)
    {
        if (_nodes.TryGetValue(pointer, out SchemaNode? existing))
        {
            return existing;
        }

        if (depth > MaxCompileDepth)
        {
            throw Fail(pointer, "is nested or chained through $ref more than " + MaxCompileDepth.ToString(CultureInfo.InvariantCulture) + " levels deep");
        }

        if (_nodes.Count >= MaxNodes)
        {
            throw Fail(pointer, "is part of a schema with more than " + MaxNodes.ToString(CultureInfo.InvariantCulture) + " subschemas");
        }

        var node = new SchemaNode(pointer);
        _nodes.Add(pointer, node);
        switch (element.ValueKind)
        {
            case JsonValueKind.True:
                node.Boolean = true;
                return node;
            case JsonValueKind.False:
                node.Boolean = false;
                return node;
            case JsonValueKind.Object:
                break;
            default:
                throw Fail(pointer, "is " + element.ValueKind.ToString().ToLowerInvariant() + "; a schema is an object or a boolean");
        }

        foreach (JsonProperty keyword in element.EnumerateObject())
        {
            ReadKeyword(node, keyword.Name, keyword.Value, pointer, depth);
        }

        FindDiscriminators(node);
        return node;
    }

    private void ReadKeyword(SchemaNode node, string name, JsonElement value, string pointer, int depth)
    {
        string where = pointer + "/" + name;
        switch (name)
        {
            case "type":
                ReadType(node, value, where);
                break;
            case "enum":
                if (value.ValueKind != JsonValueKind.Array)
                {
                    throw Fail(where, "must be an array");
                }

                node.Enum = [.. value.EnumerateArray()];
                break;
            case "const":
                node.HasConst = true;
                node.ConstValue = value;
                break;
            case "minimum":
                node.Minimum = Number(value, where, positive: false);
                break;
            case "maximum":
                node.Maximum = Number(value, where, positive: false);
                break;
            case "exclusiveMinimum":
                node.ExclusiveMinimum = Number(value, where, positive: false);
                break;
            case "exclusiveMaximum":
                node.ExclusiveMaximum = Number(value, where, positive: false);
                break;
            case "multipleOf":
                node.MultipleOf = Number(value, where, positive: true);
                break;
            case "minLength":
                node.MinLength = Count(value, where);
                break;
            case "maxLength":
                node.MaxLength = Count(value, where);
                break;
            case "minItems":
                node.MinItems = Count(value, where);
                break;
            case "maxItems":
                node.MaxItems = Count(value, where);
                break;
            case "minProperties":
                node.MinProperties = Count(value, where);
                break;
            case "maxProperties":
                node.MaxProperties = Count(value, where);
                break;
            case "uniqueItems":
                node.UniqueItems = value.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    _ => throw Fail(where, "must be a boolean"),
                };
                break;
            case "pattern":
                ReadPattern(node, value, where);
                break;
            case "required":
                node.Required = ReadStrings(value, where);
                break;
            case "items":
                node.Items = CompileAt(value, where, depth + 1);
                break;
            case "additionalProperties":
                node.AdditionalProperties = CompileAt(value, where, depth + 1);
                break;
            case "properties":
                ReadProperties(node, value, where, depth);
                break;
            case "anyOf":
                node.AnyOf = ReadAlternatives(value, where, depth);
                break;
            case "oneOf":
                node.OneOf = ReadAlternatives(value, where, depth);
                break;
            case "$ref":
                ReadRef(node, value, where, depth);
                break;
            default:
                if (Array.IndexOf(s_unsupported, name) >= 0)
                {
                    throw Fail(where, "uses the keyword '" + name + "', which the validator does not support (supported: " + string.Join(", ", Keywords) + ")");
                }

                // Annotations ($schema, $id, $comment, $defs, title, description, default, examples, format, deprecated, readOnly, writeOnly,
                // the content keywords) and keywords that nobody defined have no effect on validation (JSON Schema 2020-12 section 6.5).
                break;
        }
    }

    private static void ReadType(SchemaNode node, JsonElement value, string where)
    {
        SchemaTypes types = SchemaTypes.None;
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                types = TypeFlag(value.GetString()!, where);
                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in value.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String)
                    {
                        throw Fail(where, "must be a type name or an array of type names");
                    }

                    types |= TypeFlag(item.GetString()!, where);
                }

                break;
            default:
                throw Fail(where, "must be a type name or an array of type names");
        }

        node.HasType = true;
        node.Types = types;
    }

    private static SchemaTypes TypeFlag(string name, string where)
    {
        return name switch
        {
            "null" => SchemaTypes.Null,
            "boolean" => SchemaTypes.Boolean,
            "object" => SchemaTypes.Object,
            "array" => SchemaTypes.Array,
            "number" => SchemaTypes.Number,
            "string" => SchemaTypes.String,
            "integer" => SchemaTypes.Integer,
            _ => throw Fail(where, "names the type '" + name + "', which is not one of null, boolean, object, array, number, string and integer"),
        };
    }

    private static JsonElement Number(JsonElement value, string where, bool positive)
    {
        if (value.ValueKind != JsonValueKind.Number)
        {
            throw Fail(where, "must be a number");
        }

        if (positive && !IsPositive(value))
        {
            throw Fail(where, "must be greater than 0");
        }

        return value;
    }

    private static bool IsPositive(JsonElement value)
    {
        return value.TryGetDecimal(out decimal exact) ? exact > 0 : value.TryGetDouble(out double approximate) && approximate > 0;
    }

    private static long Count(JsonElement value, string where)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long count) || count < 0)
        {
            throw Fail(where, "must be a non-negative integer");
        }

        return count;
    }

    private static string[] ReadStrings(JsonElement value, string where)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw Fail(where, "must be an array of strings");
        }

        var names = new List<string>();
        foreach (JsonElement item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                throw Fail(where, "must be an array of strings");
            }

            names.Add(item.GetString()!);
        }

        return [.. names];
    }

    private void ReadPattern(SchemaNode node, JsonElement value, string where)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            throw Fail(where, "must be a string");
        }

        string text = value.GetString()!;
        node.PatternText = text;
        try
        {
            // ECMAScript mode gives the ASCII classes of ECMA 262 that JSON Schema names; it cannot be combined with other options.
            node.Pattern = new Regex(text, RegexOptions.ECMAScript, _limits.PatternTimeout);
        }
        catch (ArgumentException exception)
        {
            throw Fail(where, "has the pattern '" + text + "', which is not a regular expression that the validator supports (" + exception.Message + ")");
        }
    }

    private void ReadProperties(SchemaNode node, JsonElement value, string where, int depth)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw Fail(where, "must be an object of schemas");
        }

        var properties = new Dictionary<string, SchemaNode>(StringComparer.Ordinal);
        var names = new List<string>();
        foreach (JsonProperty property in value.EnumerateObject())
        {
            if (properties.ContainsKey(property.Name))
            {
                throw Fail(where, "has the property '" + property.Name + "' twice");
            }

            properties.Add(property.Name, CompileAt(property.Value, where + "/" + Escape(property.Name), depth + 1));
            names.Add(property.Name);
        }

        node.Properties = properties;
        node.PropertyNames = [.. names];
    }

    private SchemaNode[] ReadAlternatives(JsonElement value, string where, int depth)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0)
        {
            throw Fail(where, "must be a non-empty array of schemas");
        }

        var branches = new List<SchemaNode>();
        int index = 0;
        foreach (JsonElement item in value.EnumerateArray())
        {
            branches.Add(CompileAt(item, where + "/" + index.ToString(CultureInfo.InvariantCulture), depth + 1));
            index++;
        }

        return [.. branches];
    }

    private void ReadRef(SchemaNode node, JsonElement value, string where, int depth)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            throw Fail(where, "must be a string");
        }

        string reference = value.GetString()!;
        if (reference.Length == 0 || reference[0] != '#')
        {
            throw Fail(where, "refers to '" + reference + "'; only references to the same document ('#' or '#/pointer') are supported");
        }

        string pointer = reference.Contains('%', StringComparison.Ordinal) ? Uri.UnescapeDataString(reference[1..]) : reference[1..];
        JsonElement target = _root;
        if (pointer.Length > 0)
        {
            if (pointer[0] != '/')
            {
                throw Fail(where, "refers to '" + reference + "'; a fragment is a JSON Pointer that starts with '/'");
            }

            foreach (string raw in pointer[1..].Split('/'))
            {
                string segment = raw.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
                if (target.ValueKind == JsonValueKind.Object && target.TryGetProperty(segment, out JsonElement next))
                {
                    target = next;
                }
                else if (target.ValueKind == JsonValueKind.Array && int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                    && index < target.GetArrayLength())
                {
                    target = target[index];
                }
                else
                {
                    throw Fail(where, "refers to '" + reference + "', which does not exist in the document");
                }
            }
        }

        node.Ref = CompileAt(target, pointer, depth + 1);
    }

    // A oneOf or anyOf whose alternatives all pin the same member to a different string constant is a tagged union: the member picks
    // the alternative, so that a mistake is reported against that alternative alone (FR-AIX-135, "oneOf by discriminator").
    private static void FindDiscriminators(SchemaNode node)
    {
        if (node.AnyOf is { Length: > 1 } anyOf)
        {
            node.AnyOfDiscriminator = FindDiscriminator(anyOf);
        }

        if (node.OneOf is { Length: > 1 } oneOf)
        {
            node.OneOfDiscriminator = FindDiscriminator(oneOf);
        }
    }

    private static SchemaDiscriminator? FindDiscriminator(SchemaNode[] branches)
    {
        SchemaNode first = Target(branches[0]);
        if (first.Properties is null || first.Required is null)
        {
            return null;
        }

        foreach (string candidate in first.PropertyNames)
        {
            var map = new Dictionary<string, SchemaNode>(StringComparer.Ordinal);
            bool all = true;
            foreach (SchemaNode branch in branches)
            {
                SchemaNode target = Target(branch);
                if (target.Properties is null || target.Required is null || Array.IndexOf(target.Required, candidate) < 0
                    || !target.Properties.TryGetValue(candidate, out SchemaNode? member))
                {
                    all = false;
                    break;
                }

                SchemaNode constant = Target(member);
                if (!constant.HasConst || constant.ConstValue.ValueKind != JsonValueKind.String || !map.TryAdd(constant.ConstValue.GetString()!, branch))
                {
                    all = false;
                    break;
                }
            }

            if (all)
            {
                return new SchemaDiscriminator(candidate, map);
            }
        }

        return null;
    }

    private static SchemaNode Target(SchemaNode node)
    {
        // A branch that is a reference with sibling keywords still shows the constant of the referenced schema when it has none itself.
        SchemaNode current = node;
        for (int i = 0; i < 16; i++)
        {
            if (current.Ref is not { } next || current.Properties is not null || current.HasConst)
            {
                break;
            }

            current = next;
        }

        return current;
    }
}
