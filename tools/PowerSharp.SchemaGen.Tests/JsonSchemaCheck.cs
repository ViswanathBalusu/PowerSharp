using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.SchemaGen.Tests;

/// <summary>
/// A validator for the part of JSON Schema 2020-12 that the meta-schema documents (<c>MetaSchema/</c>) and the generated schemas use.
/// The repository allows no JSON Schema library (spec 02 section 2), and a validator that skips what it does not know would pass a
/// schema it did not check, so a keyword outside the supported set throws <see cref="NotSupportedException"/>.
/// </summary>
/// <remarks>
/// <para>
/// Supported: <c>$ref</c> to a registered resource or a JSON pointer, <c>$dynamicRef</c> to a <c>$dynamicAnchor</c> (resolved through the
/// dynamic scope, outermost first, as the meta-schema needs), <c>type</c>, <c>enum</c>, <c>const</c>, <c>minimum</c>, <c>maximum</c>,
/// <c>exclusiveMinimum</c>, <c>exclusiveMaximum</c>, <c>minLength</c>, <c>maxLength</c>, <c>pattern</c>, <c>minItems</c>,
/// <c>maxItems</c>, <c>uniqueItems</c>, <c>items</c>, <c>required</c>, <c>properties</c>, <c>additionalProperties</c>,
/// <c>propertyNames</c>, <c>minProperties</c>, <c>maxProperties</c>, <c>allOf</c>, <c>anyOf</c> and <c>oneOf</c>. Annotations
/// (<c>$schema</c>, <c>$id</c>, <c>$vocabulary</c>, <c>$comment</c>, <c>$defs</c>, <c>$dynamicAnchor</c>, <c>title</c>,
/// <c>description</c>, <c>default</c>, <c>deprecated</c>, <c>examples</c> and <c>format</c>, which is an annotation in 2020-12) have no
/// effect. A schema resource may be nested only through <c>$ref</c>; an <c>$id</c> inside a schema throws.
/// </para>
/// </remarks>
internal sealed class JsonSchemaCheck
{
    private static readonly HashSet<string> s_annotations =
    [
        "$schema", "$id", "$vocabulary", "$comment", "$defs", "$dynamicAnchor", "title", "description", "default", "deprecated", "examples", "format",
    ];

    private readonly Dictionary<string, JsonElement> _resources = new(StringComparer.Ordinal);

    /// <summary>Creates a validator that knows the meta-schema documents in <c>MetaSchema/</c> of the output directory.</summary>
    /// <returns>The validator.</returns>
    public static JsonSchemaCheck WithMetaSchemas()
    {
        var check = new JsonSchemaCheck();
        string directory = Path.Combine(AppContext.BaseDirectory, "MetaSchema");
        foreach (string file in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            check.Register(JsonElement.Parse(File.ReadAllText(file)));
        }

        return check;
    }

    /// <summary>Registers a schema document under its <c>$id</c>, so that <c>$ref</c> can name it.</summary>
    /// <param name="document">The document, which must have an absolute <c>$id</c>.</param>
    public void Register(JsonElement document)
    {
        _resources[ResourceUri(document).AbsoluteUri] = document;
    }

    /// <summary>Validates an instance against a schema document.</summary>
    /// <param name="schema">The document; it is registered under its <c>$id</c>.</param>
    /// <param name="instance">The instance.</param>
    /// <returns>One message per violation, each starting with the pointer into the instance; empty when the instance is valid.</returns>
    /// <exception cref="NotSupportedException">The schema uses a keyword that this validator does not support.</exception>
    public IReadOnlyList<string> Validate(JsonElement schema, JsonElement instance)
    {
        Register(schema);
        var scope = new Scope(ResourceUri(schema), schema);
        var errors = new List<string>();
        Evaluate(schema, instance, scope, [scope], string.Empty, errors);
        return errors;
    }

    /// <summary>Validates a schema document against the 2020-12 meta-schema.</summary>
    /// <param name="schema">The schema document.</param>
    /// <returns>One message per violation; empty when the document is a valid 2020-12 schema.</returns>
    public IReadOnlyList<string> ValidateAgainstMetaSchema(JsonElement schema)
    {
        return Validate(_resources["https://json-schema.org/draft/2020-12/schema"], schema);
    }

    private static Uri ResourceUri(JsonElement document)
    {
        if (document.ValueKind == JsonValueKind.Object && document.TryGetProperty("$id", out JsonElement id) && id.ValueKind == JsonValueKind.String)
        {
            return new Uri(id.GetString()!.TrimEnd('#'), UriKind.Absolute);
        }

        return new Uri("https://schema.test/anonymous", UriKind.Absolute);
    }

    private static bool IsType(string type, JsonElement value)
    {
        return type switch
        {
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "string" => value.ValueKind == JsonValueKind.String,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "null" => value.ValueKind == JsonValueKind.Null,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number && (value.TryGetInt64(out _) || IsIntegral(value.GetDouble())),
            _ => throw new NotSupportedException("The type '" + type + "' is not a JSON Schema type."),
        };
    }

    private static bool IsIntegral(double value)
    {
        return double.IsFinite(value) && value == Math.Floor(value);
    }

    private static bool JsonEquals(JsonElement a, JsonElement b)
    {
        if (a.ValueKind is JsonValueKind.True or JsonValueKind.False || b.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return a.ValueKind == b.ValueKind;
        }

        if (a.ValueKind != b.ValueKind)
        {
            return false;
        }

        switch (a.ValueKind)
        {
            case JsonValueKind.Number:
                return a.GetDouble() == b.GetDouble();
            case JsonValueKind.String:
                return string.Equals(a.GetString(), b.GetString(), StringComparison.Ordinal);
            case JsonValueKind.Array:
                JsonElement[] left = [.. a.EnumerateArray()];
                JsonElement[] right = [.. b.EnumerateArray()];
                return left.Length == right.Length && left.Zip(right).All(static pair => JsonEquals(pair.First, pair.Second));
            case JsonValueKind.Object:
                JsonProperty[] members = [.. a.EnumerateObject()];
                return members.Length == b.EnumerateObject().Count()
                    && members.All(member => b.TryGetProperty(member.Name, out JsonElement other) && JsonEquals(member.Value, other));
            default:
                return true;
        }
    }

    private static string Child(string path, string name)
    {
        return path + "/" + name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    }

    private static string Child(string path, int index)
    {
        return path + "/" + index.ToString(CultureInfo.InvariantCulture);
    }

    private static string Where(string path)
    {
        return path.Length == 0 ? "(root)" : path;
    }

    private static JsonElement? FindDynamicAnchor(JsonElement element, string name)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("$dynamicAnchor", out JsonElement anchor) && anchor.ValueKind == JsonValueKind.String && anchor.GetString() == name)
                {
                    return element;
                }

                foreach (JsonProperty property in element.EnumerateObject())
                {
                    JsonElement? found = FindDynamicAnchor(property.Value, name);
                    if (found is not null)
                    {
                        return found;
                    }
                }

                return null;
            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                {
                    JsonElement? found = FindDynamicAnchor(item, name);
                    if (found is not null)
                    {
                        return found;
                    }
                }

                return null;
            default:
                return null;
        }
    }

    private static JsonElement FollowPointer(JsonElement root, string fragment, string reference)
    {
        JsonElement current = root;
        string pointer = Uri.UnescapeDataString(fragment.TrimStart('#'));
        if (pointer.Length == 0)
        {
            return current;
        }

        if (pointer[0] != '/')
        {
            throw new NotSupportedException("The reference '" + reference + "' names an anchor; only JSON pointers are supported.");
        }

        foreach (string raw in pointer[1..].Split('/'))
        {
            string segment = raw.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (current.ValueKind == JsonValueKind.Object && current.TryGetProperty(segment, out JsonElement next))
            {
                current = next;
            }
            else if (current.ValueKind == JsonValueKind.Array && int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < current.GetArrayLength())
            {
                current = current[index];
            }
            else
            {
                throw new InvalidOperationException("The reference '" + reference + "' does not resolve: there is no '" + segment + "'.");
            }
        }

        return current;
    }

    private (JsonElement Schema, Scope Scope) Resolve(string reference, Scope scope, bool anchorsAllowed = false)
    {
        var target = new Uri(scope.Base, reference);
        string resourceKey = target.GetLeftPart(UriPartial.Query);
        Scope resource = scope;
        if (!string.Equals(resourceKey, scope.Base.GetLeftPart(UriPartial.Query), StringComparison.Ordinal))
        {
            if (!_resources.TryGetValue(resourceKey, out JsonElement root))
            {
                throw new InvalidOperationException("The reference '" + reference + "' names the resource " + resourceKey + ", which is not registered.");
            }

            resource = new Scope(ResourceUri(root), root);
        }

        string fragment = target.Fragment.TrimStart('#');
        bool isAnchor = fragment.Length > 0 && fragment[0] != '/';
        return (anchorsAllowed && isAnchor ? resource.Root : FollowPointer(resource.Root, target.Fragment, reference), resource);
    }

    private bool IsValid(JsonElement schema, JsonElement instance, Scope scope, List<Scope> dynamicScope, string path)
    {
        var errors = new List<string>();
        Evaluate(schema, instance, scope, dynamicScope, path, errors);
        return errors.Count == 0;
    }

    private void Evaluate(JsonElement schema, JsonElement instance, Scope scope, List<Scope> dynamicScope, string path, List<string> errors)
    {
        if (schema.ValueKind == JsonValueKind.True)
        {
            return;
        }

        if (schema.ValueKind == JsonValueKind.False)
        {
            errors.Add(Where(path) + ": nothing is allowed here");
            return;
        }

        if (schema.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("A schema must be an object or a boolean, not " + schema.ValueKind + " (at " + Where(path) + ").");
        }

        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            JsonElement argument = keyword.Value;
            switch (keyword.Name)
            {
                case "$id":
                    if (!schema.Equals(scope.Root))
                    {
                        throw new NotSupportedException("An embedded schema resource ($id inside a schema) is not supported.");
                    }

                    break;
                case "$ref":
                    {
                        (JsonElement target, Scope targetScope) = Resolve(argument.GetString()!, scope);
                        EvaluateThrough(target, instance, targetScope, scope, dynamicScope, path, errors);
                        break;
                    }

                case "$dynamicRef":
                    {
                        string reference = argument.GetString()!;
                        (JsonElement target, Scope targetScope) = Resolve(reference, scope, anchorsAllowed: true);
                        string fragment = new Uri(scope.Base, reference).Fragment.TrimStart('#');
                        if (fragment.Length > 0 && fragment[0] != '/' && FindDynamicAnchor(targetScope.Root, fragment) is { } initial)
                        {
                            target = initial;
                            // The outermost resource of the dynamic scope that declares the anchor wins.
                            foreach (Scope candidate in dynamicScope)
                            {
                                if (FindDynamicAnchor(candidate.Root, fragment) is { } found)
                                {
                                    target = found;
                                    targetScope = candidate;
                                    break;
                                }
                            }
                        }
                        else if (fragment.Length > 0 && fragment[0] != '/')
                        {
                            throw new InvalidOperationException("The dynamic reference '" + reference + "' names no dynamic anchor.");
                        }

                        EvaluateThrough(target, instance, targetScope, scope, dynamicScope, path, errors);
                        break;
                    }

                case "type":
                    string[] types = argument.ValueKind == JsonValueKind.Array ? [.. argument.EnumerateArray().Select(static t => t.GetString()!)] : [argument.GetString()!];
                    if (!types.Any(type => IsType(type, instance)))
                    {
                        errors.Add(Where(path) + ": expected " + string.Join(" or ", types) + " but found " + instance.ValueKind);
                    }

                    break;
                case "enum":
                    if (!argument.EnumerateArray().Any(candidate => JsonEquals(candidate, instance)))
                    {
                        errors.Add(Where(path) + ": " + instance.GetRawText() + " is not one of the allowed values");
                    }

                    break;
                case "const":
                    if (!JsonEquals(argument, instance))
                    {
                        errors.Add(Where(path) + ": the value must be " + argument.GetRawText());
                    }

                    break;
                case "minimum" or "maximum" or "exclusiveMinimum" or "exclusiveMaximum":
                    if (instance.ValueKind == JsonValueKind.Number)
                    {
                        double value = instance.GetDouble();
                        double limit = argument.GetDouble();
                        bool ok = keyword.Name switch
                        {
                            "minimum" => value >= limit,
                            "maximum" => value <= limit,
                            "exclusiveMinimum" => value > limit,
                            _ => value < limit,
                        };
                        if (!ok)
                        {
                            errors.Add(Where(path) + ": " + instance.GetRawText() + " violates " + keyword.Name + " " + argument.GetRawText());
                        }
                    }

                    break;
                case "minLength" or "maxLength":
                    if (instance.ValueKind == JsonValueKind.String)
                    {
                        int length = instance.GetString()!.EnumerateRunes().Count();
                        if (keyword.Name == "minLength" ? length < argument.GetInt32() : length > argument.GetInt32())
                        {
                            errors.Add(Where(path) + ": the string has " + length.ToString(CultureInfo.InvariantCulture) + " characters, violating " + keyword.Name + " " + argument.GetRawText());
                        }
                    }

                    break;
                case "pattern":
                    if (instance.ValueKind == JsonValueKind.String
                        && !Regex.IsMatch(instance.GetString()!, argument.GetString()!, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)))
                    {
                        errors.Add(Where(path) + ": the string does not match " + argument.GetString());
                    }

                    break;
                case "minItems" or "maxItems":
                    if (instance.ValueKind == JsonValueKind.Array)
                    {
                        int count = instance.GetArrayLength();
                        if (keyword.Name == "minItems" ? count < argument.GetInt32() : count > argument.GetInt32())
                        {
                            errors.Add(Where(path) + ": the array has " + count.ToString(CultureInfo.InvariantCulture) + " items, violating " + keyword.Name + " " + argument.GetRawText());
                        }
                    }

                    break;
                case "uniqueItems":
                    if (instance.ValueKind == JsonValueKind.Array && argument.ValueKind == JsonValueKind.True)
                    {
                        JsonElement[] items = [.. instance.EnumerateArray()];
                        for (int i = 0; i < items.Length; i++)
                        {
                            for (int j = i + 1; j < items.Length; j++)
                            {
                                if (JsonEquals(items[i], items[j]))
                                {
                                    errors.Add(Where(path) + ": items " + i.ToString(CultureInfo.InvariantCulture) + " and " + j.ToString(CultureInfo.InvariantCulture) + " are equal");
                                }
                            }
                        }
                    }

                    break;
                case "items":
                    if (instance.ValueKind == JsonValueKind.Array)
                    {
                        int index = 0;
                        foreach (JsonElement item in instance.EnumerateArray())
                        {
                            Evaluate(argument, item, scope, dynamicScope, Child(path, index++), errors);
                        }
                    }

                    break;
                case "required":
                    if (instance.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonElement name in argument.EnumerateArray())
                        {
                            if (!instance.TryGetProperty(name.GetString()!, out _))
                            {
                                errors.Add(Where(path) + ": the required property '" + name.GetString() + "' is missing");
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
                                Evaluate(propertySchema, property.Value, scope, dynamicScope, Child(path, property.Name), errors);
                            }
                        }
                    }

                    break;
                case "additionalProperties":
                    if (instance.ValueKind == JsonValueKind.Object)
                    {
                        schema.TryGetProperty("properties", out JsonElement declared);
                        foreach (JsonProperty property in instance.EnumerateObject())
                        {
                            if (declared.ValueKind != JsonValueKind.Object || !declared.TryGetProperty(property.Name, out _))
                            {
                                Evaluate(argument, property.Value, scope, dynamicScope, Child(path, property.Name), errors);
                            }
                        }
                    }

                    break;
                case "propertyNames":
                    if (instance.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonProperty property in instance.EnumerateObject())
                        {
                            var name = JsonElement.Parse(JsonSerializer.Serialize(property.Name));
                            Evaluate(argument, name, scope, dynamicScope, Child(path, property.Name), errors);
                        }
                    }

                    break;
                case "minProperties" or "maxProperties":
                    if (instance.ValueKind == JsonValueKind.Object)
                    {
                        int count = instance.EnumerateObject().Count();
                        if (keyword.Name == "minProperties" ? count < argument.GetInt32() : count > argument.GetInt32())
                        {
                            errors.Add(Where(path) + ": the object has " + count.ToString(CultureInfo.InvariantCulture) + " properties, violating " + keyword.Name + " " + argument.GetRawText());
                        }
                    }

                    break;
                case "allOf":
                    foreach (JsonElement branch in argument.EnumerateArray())
                    {
                        Evaluate(branch, instance, scope, dynamicScope, path, errors);
                    }

                    break;
                case "anyOf":
                    if (!argument.EnumerateArray().Any(branch => IsValid(branch, instance, scope, dynamicScope, path)))
                    {
                        errors.Add(Where(path) + ": the value matches none of the anyOf alternatives");
                    }

                    break;
                case "oneOf":
                    int matches = argument.EnumerateArray().Count(branch => IsValid(branch, instance, scope, dynamicScope, path));
                    if (matches != 1)
                    {
                        errors.Add(Where(path) + ": the value matches " + matches.ToString(CultureInfo.InvariantCulture) + " of the oneOf alternatives instead of exactly one");
                    }

                    break;
                default:
                    if (!s_annotations.Contains(keyword.Name))
                    {
                        throw new NotSupportedException("The validator does not support the keyword '" + keyword.Name + "'.");
                    }

                    break;
            }
        }
    }

    // A reference into another resource enters the dynamic scope of that resource; a reference inside the same one does not.
    private void EvaluateThrough(JsonElement target, JsonElement instance, Scope targetScope, Scope current, List<Scope> dynamicScope, string path, List<string> errors)
    {
        if (targetScope.Base == current.Base)
        {
            Evaluate(target, instance, targetScope, dynamicScope, path, errors);
            return;
        }

        dynamicScope.Add(targetScope);
        try
        {
            Evaluate(target, instance, targetScope, dynamicScope, path, errors);
        }
        finally
        {
            dynamicScope.RemoveAt(dynamicScope.Count - 1);
        }
    }

    private readonly record struct Scope(Uri Base, JsonElement Root);
}
