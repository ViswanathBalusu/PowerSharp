// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The single JSON Schema definition of one shared type (spec 38 section 6.6, FR-AIX-211): wherever the schema export meets the CLR
/// type, in any contract of any module, it writes a reference to this definition in <c>$defs</c> instead of the schema that
/// <c>JsonSchemaExporter</c> would derive, so that no chapter can define a second grammar for the type.
/// </summary>
/// <remarks>
/// <para>
/// The definition is a JSON object in JSON Schema 2020-12. It must be self-contained (FR-AIX-200): the only references it may hold are
/// <c>#/$defs/name</c> to other definitions of the same <see cref="SchemaConstraints"/> table, and it may not declare <c>$id</c>,
/// <c>$schema</c>, <c>$anchor</c>, <c>$dynamicAnchor</c>, <c>$dynamicRef</c> or its own <c>$defs</c>. A definition is immutable.
/// </para>
/// </remarks>
public sealed class SharedSchemaDefinition
{
    private const int MaxDepth = 32;
    private const int MaxNameLength = 64;

    private static readonly string[] s_forbiddenKeywords = ["$id", "$schema", "$anchor", "$dynamicAnchor", "$dynamicRef", "$defs"];

    /// <summary>Creates a definition.</summary>
    /// <param name="name">
    /// The name in <c>$defs</c>: 1 to 64 ASCII letters and digits starting with a lowercase letter, for example <c>elementRef</c>.
    /// </param>
    /// <param name="type">The CLR type the definition stands for, exactly (a derived type is not covered).</param>
    /// <param name="schemaJson">The schema, a JSON object.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is not a valid name; <paramref name="schemaJson"/> is not a JSON object, holds a keyword that a shared
    /// definition may not have or refers to anything but <c>#/$defs/name</c>.
    /// </exception>
    public SharedSchemaDefinition(string name, Type type, string schemaJson)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(schemaJson);
        if (!IsValidName(name))
        {
            throw new ArgumentException(
                "The definition name '" + MessageText(name) + "' is not valid: use 1 to 64 ASCII letters and digits starting with a lowercase letter, as in elementRef.",
                nameof(name));
        }

        JsonElement schema = Parse(name, schemaJson, nameof(schemaJson));
        var references = new SortedSet<string>(StringComparer.Ordinal);
        CollectReferences(name, schema, references, 0);
        Name = name;
        Type = type;
        Schema = schema;
        References = [.. references];
    }

    /// <summary>Gets the name of the definition in <c>$defs</c>.</summary>
    public string Name { get; }

    /// <summary>Gets the CLR type the definition stands for.</summary>
    public Type Type { get; }

    /// <summary>Gets the schema, a JSON object that does not depend on a disposable document.</summary>
    public JsonElement Schema { get; }

    /// <summary>Gets the names of the other definitions the schema refers to, in ordinal order.</summary>
    internal IReadOnlyList<string> References { get; }

    /// <summary>Returns the name.</summary>
    /// <returns>The value of <see cref="Name"/>.</returns>
    public override string ToString()
    {
        return Name;
    }

    /// <summary>Tells whether a text is a valid definition name.</summary>
    /// <param name="name">The text.</param>
    /// <returns><see langword="true"/> when the text can be a <c>$defs</c> name of a shared definition.</returns>
    internal static bool IsValidName(string name)
    {
        if (name.Length is 0 or > MaxNameLength || name[0] is < 'a' or > 'z')
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Parses a JSON object with the depth limit of schema tables.</summary>
    /// <param name="owner">The name of what the JSON belongs to, for messages.</param>
    /// <param name="json">The JSON text.</param>
    /// <param name="parameterName">The parameter the text came from.</param>
    /// <returns>The object, cloned.</returns>
    internal static JsonElement Parse(string owner, string json, string parameterName)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaxDepth });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("The schema of '" + MessageText(owner) + "' is a JSON " + document.RootElement.ValueKind.ToString() + "; use a JSON object.", parameterName);
            }

            return document.RootElement.Clone();
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("The schema of '" + MessageText(owner) + "' is not valid JSON: " + exception.Message, parameterName, exception);
        }
    }

    private static string MessageText(string text)
    {
        return text.Length <= MaxNameLength ? text : string.Concat(text.AsSpan(0, MaxNameLength), "...");
    }

    private static void CollectReferences(string owner, JsonElement element, SortedSet<string> references, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new ArgumentException("The schema of '" + owner + "' is nested deeper than " + MaxDepth + " levels.");
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (Array.IndexOf(s_forbiddenKeywords, property.Name) >= 0)
                    {
                        throw new ArgumentException(
                            "The schema of '" + owner + "' uses the keyword " + property.Name + ", which a shared definition may not have: it must be self-contained and is placed in $defs of each document.");
                    }

                    if (property.Name == "$ref")
                    {
                        references.Add(ReferenceName(owner, property.Value));
                    }
                    else
                    {
                        CollectReferences(owner, property.Value, references, depth + 1);
                    }
                }

                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                {
                    CollectReferences(owner, item, references, depth + 1);
                }

                break;
            default:
                break;
        }
    }

    private static string ReferenceName(string owner, JsonElement reference)
    {
        const string Prefix = "#/$defs/";
        string? text = reference.ValueKind == JsonValueKind.String ? reference.GetString() : null;
        if (text is null || !text.StartsWith(Prefix, StringComparison.Ordinal) || !IsValidName(text[Prefix.Length..]))
        {
            throw new ArgumentException(
                "The schema of '" + owner + "' has the reference " + (text is null ? "(not a string)" : "'" + MessageText(text) + "'")
                    + "; a shared definition may refer only to another one as #/$defs/name, so that the documents stay self-contained (FR-AIX-200).");
        }

        return text[Prefix.Length..];
    }
}
