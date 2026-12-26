// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Translates the names of a Strict package (ISO/IEC 29500-1) to the Transitional names that the PPTX mappers know: the namespace of an element
/// or attribute, and the type of a relationship (spec 21 section 5.2, FR-PPTX-025, SR-PPTX-004).
/// </summary>
/// <remarks>
/// <para>
/// <b>One table.</b> The namespaces come from the single Strict and Transitional table of spec 06 section 6.9
/// (<see cref="OoxmlNamespaces.Table"/>), and the relationship types of the Office document vocabulary follow its last row: the Strict prefix becomes
/// the Transitional prefix and the name is kept, except for <c>extendedProperties</c> and <c>customProperties</c>, which Transitional spells
/// <c>extended-properties</c> and <c>custom-properties</c>. Nothing is retyped here. Translating the namespace of an element or attribute is
/// the same operation as <see cref="NamespaceNormalizingReader"/> performs on a stream, so the two agree by construction.
/// </para>
/// <para>
/// <b>What is not translated.</b> Local names are the same in both classes, so they pass unchanged; a name in an OPC, markup-compatibility,
/// <c>xml</c> or Office extension namespace passes unchanged, as do the namespaces of the Strict family that the table does not hold
/// (WordprocessingML, for example), which have no Transitional counterpart that PowerSharp maps. An attribute without a namespace stays without
/// one: the default namespace never applies to attributes. Relationship types of the OPC (<c>pkr:</c>) and of Microsoft (<c>msr:</c>) are the same
/// in both classes. Relationship types are compared case-sensitively (FR-PKG-156), so a type that spells the Strict prefix in another case is not a
/// Strict type and passes unchanged.
/// </para>
/// <para>
/// <b>Instances.</b> A translated namespace or relationship type of the part table is the literal that <see cref="PptxNames"/> and
/// <see cref="PptxPartTable"/> use, so it is the instance that <see cref="PptxNameTable"/> holds and mappers compare by reference. A name that
/// needs no translation is returned as the same instance. Only a relationship type that is Strict but not in the part table is built.
/// </para>
/// </remarks>
internal static class StrictNameTranslator
{
    // Strict relationship types of the part table of section 5.2 that differ from the Transitional type, with the Transitional type as the literal of
    // the table, so that a translated type of a known row allocates nothing and is the instance that the table holds.
    private static readonly Lazy<FrozenDictionary<string, string>> s_knownTypes = new(BuildKnownTypes);

    /// <summary>
    /// Tells whether a namespace URI is a Strict namespace that has a Transitional counterpart in the table of spec 06 section 6.9, which is
    /// when <see cref="TranslateNamespace"/> changes it.
    /// </summary>
    /// <param name="namespaceUri">The namespace URI, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the URI is the Strict URI of a row of the table.</returns>
    public static bool IsStrictNamespace(string? namespaceUri)
    {
        return OoxmlNamespaces.IsStrict(namespaceUri);
    }

    /// <summary>Tells whether a relationship type is a Strict type of the Office document vocabulary, which is when <see cref="TranslateRelationshipType"/> changes it.</summary>
    /// <param name="relationshipType">The relationship type, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the type starts with the Strict prefix and has a name after it.</returns>
    public static bool IsStrictRelationshipType(string? relationshipType)
    {
        return relationshipType is not null
            && relationshipType.Length > OoxmlNamespaces.StrictRelationshipTypePrefix.Length
            && relationshipType.StartsWith(OoxmlNamespaces.StrictRelationshipTypePrefix, StringComparison.Ordinal);
    }

    /// <summary>
    /// Translates a namespace URI: a Strict namespace of the table of spec 06 section 6.9 to its Transitional counterpart, anything else to itself.
    /// This also serves for values that hold a namespace URI, such as the <c>uri</c> attribute of <c>a:graphicData</c> (spec 06 section 4.13).
    /// </summary>
    /// <param name="namespaceUri">The namespace URI; the empty string is a name without a namespace.</param>
    /// <returns>The Transitional namespace, or <paramref name="namespaceUri"/> itself (the same instance) when it is not a Strict namespace of the table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUri"/> is <see langword="null"/>.</exception>
    public static string TranslateNamespace(string namespaceUri)
    {
        return OoxmlNamespaces.ToTransitional(namespaceUri);
    }

    /// <summary>Translates the name of an element (FR-PPTX-025): its namespace as <see cref="TranslateNamespace"/> does, its local name unchanged.</summary>
    /// <param name="namespaceUri">The namespace URI of the element; the empty string for an element without a namespace.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <returns>The Transitional name. Both parts are the instances that were passed in when nothing is translated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUri"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    public static (string NamespaceUri, string LocalName) TranslateElement(string namespaceUri, string localName)
    {
        ArgumentNullException.ThrowIfNull(localName);
        return (OoxmlNamespaces.ToTransitional(namespaceUri), localName);
    }

    /// <summary>
    /// Translates the name of an attribute (FR-PPTX-025): the namespace of a prefixed attribute such as <c>r:id</c> or <c>r:embed</c> as
    /// <see cref="TranslateNamespace"/> does, the local name unchanged. An attribute without a namespace is not in the default namespace and passes unchanged.
    /// </summary>
    /// <param name="namespaceUri">The namespace URI of the attribute; the empty string for an attribute without a prefix.</param>
    /// <param name="localName">The local name of the attribute.</param>
    /// <returns>The Transitional name. Both parts are the instances that were passed in when nothing is translated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUri"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    public static (string NamespaceUri, string LocalName) TranslateAttribute(string namespaceUri, string localName)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        ArgumentNullException.ThrowIfNull(localName);
        return namespaceUri.Length == 0 ? (namespaceUri, localName) : (OoxmlNamespaces.ToTransitional(namespaceUri), localName);
    }

    /// <summary>
    /// Translates a relationship type (FR-PPTX-025, SR-PPTX-004): a Strict type of the Office document vocabulary (<c>odr:</c>) to the Transitional
    /// type of the same name, with <c>extendedProperties</c> and <c>customProperties</c> spelled <c>extended-properties</c> and
    /// <c>custom-properties</c>; any other type, including those of the OPC (<c>pkr:</c>) and of Microsoft (<c>msr:</c>), to itself.
    /// </summary>
    /// <param name="relationshipType">The relationship type as read.</param>
    /// <returns>The Transitional type, or <paramref name="relationshipType"/> itself (the same instance) when it is not a Strict type of the Office document vocabulary.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationshipType"/> is <see langword="null"/>.</exception>
    public static string TranslateRelationshipType(string relationshipType)
    {
        ArgumentNullException.ThrowIfNull(relationshipType);
        if (!IsStrictRelationshipType(relationshipType))
        {
            return relationshipType;
        }

        return s_knownTypes.Value.TryGetValue(relationshipType, out string? known) ? known : OoxmlNamespaces.ToTransitionalRelationshipType(relationshipType);
    }

    /// <summary>Translates a relationship type and tells whether it was a Strict type.</summary>
    /// <param name="relationshipType">The relationship type as read.</param>
    /// <param name="transitional">The Transitional type, or <paramref name="relationshipType"/> itself when it is not a Strict type.</param>
    /// <returns><see langword="true"/> when the type was Strict and has been translated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationshipType"/> is <see langword="null"/>.</exception>
    public static bool TryTranslateRelationshipType(string relationshipType, out string transitional)
    {
        transitional = TranslateRelationshipType(relationshipType);
        return !ReferenceEquals(transitional, relationshipType);
    }

    /// <summary>Translates the types of relationships as <see cref="TranslateRelationshipType"/> does.</summary>
    /// <param name="relationships">The relationships as read.</param>
    /// <returns>The relationships with Transitional types, or <paramref name="relationships"/> itself when none has a Strict type.</returns>
    public static ImmutableArray<Relationship> TranslateRelationshipTypes(ImmutableArray<Relationship> relationships)
    {
        return relationships.Any(static relationship => IsStrictRelationshipType(relationship.Type))
            ? [.. relationships.Select(static relationship => relationship with { Type = TranslateRelationshipType(relationship.Type) })]
            : relationships;
    }

    private static FrozenDictionary<string, string> BuildKnownTypes()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (PptxPartRow row in PptxPartTable.Rows)
        {
            for (int i = 0; i < row.RelationshipTypes.Length; i++)
            {
                string strict = row.StrictRelationshipTypes[i];
                if (!string.Equals(strict, row.RelationshipTypes[i], StringComparison.Ordinal))
                {
                    map[strict] = row.RelationshipTypes[i];
                }
            }
        }

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
