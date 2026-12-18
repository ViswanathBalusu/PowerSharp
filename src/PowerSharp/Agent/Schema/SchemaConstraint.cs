// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Validation keywords that the schema export adds to what <c>JsonSchemaExporter</c> derives from a contract (spec 38 section 11,
/// FR-AIX-090): the facts that the CLR type does not state, such as the range of a number, the length of a text or which members are
/// always present.
/// </summary>
/// <remarks>
/// <para>
/// A constraint targets a CLR type, or one property of it by its JSON name (as the contract writes it, for example <c>etag</c>). The
/// keywords are a JSON object that may use only <c>type</c>, <c>enum</c>, <c>const</c>, <c>minimum</c>, <c>maximum</c>,
/// <c>exclusiveMinimum</c>, <c>exclusiveMaximum</c>, <c>multipleOf</c>, <c>minLength</c>, <c>maxLength</c>, <c>pattern</c>,
/// <c>format</c>, <c>minItems</c>, <c>maxItems</c>, <c>uniqueItems</c>, <c>minProperties</c>, <c>maxProperties</c>, <c>required</c>,
/// <c>title</c>, <c>description</c>, <c>default</c> and <c>examples</c>. The export writes them into the schema of the target;
/// <c>required</c> adds to the members the exporter already requires, any other keyword replaces the exporter's own.
/// </para>
/// </remarks>
public sealed class SchemaConstraint
{
    private static readonly string[] s_allowedKeywords =
    [
        "type", "enum", "const", "minimum", "maximum", "exclusiveMinimum", "exclusiveMaximum", "multipleOf", "minLength", "maxLength", "pattern",
        "format", "minItems", "maxItems", "uniqueItems", "minProperties", "maxProperties", "required", "title", "description", "default", "examples",
    ];

    /// <summary>Creates a constraint.</summary>
    /// <param name="type">The CLR type the constraint applies to; for a property, the type that declares it.</param>
    /// <param name="property">The JSON name of the property, or <see langword="null"/> for the schema of the type itself.</param>
    /// <param name="keywordsJson">The keywords, a JSON object.</param>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> or <paramref name="keywordsJson"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="property"/> is empty; <paramref name="keywordsJson"/> is not a JSON object, is empty or has a keyword outside the
    /// list in the class remarks.
    /// </exception>
    public SchemaConstraint(Type type, string? property, string keywordsJson)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(keywordsJson);
        if (property is { Length: 0 })
        {
            throw new ArgumentException("The property name is empty; use null for a constraint on the type.", nameof(property));
        }

        string target = type.Name + (property is null ? string.Empty : "." + property);
        JsonElement keywords = SharedSchemaDefinition.Parse(target, keywordsJson, nameof(keywordsJson));
        int count = 0;
        foreach (JsonProperty keyword in keywords.EnumerateObject())
        {
            count++;
            if (Array.IndexOf(s_allowedKeywords, keyword.Name) < 0)
            {
                throw new ArgumentException(
                    "The constraint of '" + target + "' uses the keyword '" + keyword.Name + "', which a constraint may not have; use a shared definition for structure and references.",
                    nameof(keywordsJson));
            }
        }

        if (count == 0)
        {
            throw new ArgumentException("The constraint of '" + target + "' has no keyword.", nameof(keywordsJson));
        }

        Type = type;
        Property = property;
        Keywords = keywords;
    }

    /// <summary>Gets the CLR type the constraint applies to; for a property constraint, the type that declares the property.</summary>
    public Type Type { get; }

    /// <summary>Gets the JSON name of the constrained property, or <see langword="null"/> when the constraint is on the type itself.</summary>
    public string? Property { get; }

    /// <summary>Gets the keywords, a JSON object that does not depend on a disposable document.</summary>
    public JsonElement Keywords { get; }

    /// <summary>Returns the target, <c>Type.property</c> or <c>Type</c>.</summary>
    /// <returns>The target as text.</returns>
    public override string ToString()
    {
        return Property is null ? Type.Name : Type.Name + "." + Property;
    }
}
