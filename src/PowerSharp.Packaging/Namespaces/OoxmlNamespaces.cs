// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Packaging.Namespaces;

/// <summary>One row of the Strict and Transitional namespace table (spec 06 section 6.9).</summary>
/// <param name="Vocabulary">The name of the vocabulary, as the first column of the table spells it.</param>
/// <param name="Transitional">The Transitional namespace URI, which is the canonical one inside PowerSharp.</param>
/// <param name="Strict">The Strict namespace URI of ISO/IEC 29500-1.</param>
public readonly record struct OoxmlNamespacePair(string Vocabulary, string Transitional, string Strict);

/// <summary>
/// The single table of Strict and Transitional namespaces and relationship types that every format reader and writer uses (spec 06 section 6.9,
/// FR-PKG-301, FR-PKG-302, FR-PKG-309) and the mappings between the two sides.
/// </summary>
/// <remarks>
/// <para>
/// Namespace URIs map by exact, case-sensitive match against the rows of <see cref="Table"/>; everything else, including the OPC namespaces
/// (content types, relationships, core properties, digital signatures), the markup-compatibility namespace and the Office extension namespaces, is
/// the same in both conformance classes and maps to itself (spec 06 section 6.9).
/// </para>
/// <para>
/// A relationship type maps when it starts with <see cref="StrictRelationshipTypePrefix"/> and has a name after it: the prefix becomes
/// <see cref="TransitionalRelationshipTypePrefix"/> and the name is kept, except for the two names that the schemas spell differently in the
/// two classes (<c>extendedProperties</c> and <c>customProperties</c> in Strict, <c>extended-properties</c> and <c>custom-properties</c> in
/// Transitional). Types are compared case-sensitively (FR-PKG-156). Relationship types of the OPC itself
/// (<c>http://schemas.openxmlformats.org/package/2006/relationships/…</c>) are the same in both classes and never change (FR-PKG-302).
/// </para>
/// </remarks>
public static class OoxmlNamespaces
{
    /// <summary>The start of every namespace URI that ISO/IEC 29500-1 Strict defines.</summary>
    public const string StrictNamespacePrefix = "http://purl.oclc.org/ooxml/";

    /// <summary>The start of the Transitional relationship types of the Office document vocabulary, up to and including the last slash.</summary>
    public const string TransitionalRelationshipTypePrefix = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    /// <summary>The start of the Strict relationship types of the Office document vocabulary, up to and including the last slash.</summary>
    public const string StrictRelationshipTypePrefix = "http://purl.oclc.org/ooxml/officeDocument/relationships/";

    /// <summary>The Transitional namespace of PresentationML.</summary>
    public const string PresentationMlTransitional = "http://schemas.openxmlformats.org/presentationml/2006/main";

    /// <summary>The Strict namespace of PresentationML.</summary>
    public const string PresentationMlStrict = "http://purl.oclc.org/ooxml/presentationml/main";

    /// <summary>The Transitional namespace of DrawingML main.</summary>
    public const string DrawingMlTransitional = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>The Strict namespace of DrawingML main.</summary>
    public const string DrawingMlStrict = "http://purl.oclc.org/ooxml/drawingml/main";

    /// <summary>The Transitional namespace of the relationship attributes in markup (<c>r:id</c>, <c>r:embed</c>).</summary>
    public const string RelationshipsTransitional = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>The Strict namespace of the relationship attributes in markup.</summary>
    public const string RelationshipsStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships";

    private const string StrictExtendedPropertiesName = "extendedProperties";
    private const string TransitionalExtendedPropertiesName = "extended-properties";
    private const string StrictCustomPropertiesName = "customProperties";
    private const string TransitionalCustomPropertiesName = "custom-properties";
    private const string MisplacedThumbnailName = "metadata/thumbnail";

    private static readonly OoxmlNamespacePair[] s_pairs =
    [
        new("PresentationML", PresentationMlTransitional, PresentationMlStrict),
        new("DrawingML main", DrawingMlTransitional, DrawingMlStrict),
        new("DrawingML chart", "http://schemas.openxmlformats.org/drawingml/2006/chart", "http://purl.oclc.org/ooxml/drawingml/chart"),
        new("DrawingML chartDrawing", "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing", "http://purl.oclc.org/ooxml/drawingml/chartDrawing"),
        new("DrawingML diagram", "http://schemas.openxmlformats.org/drawingml/2006/diagram", "http://purl.oclc.org/ooxml/drawingml/diagram"),
        new("DrawingML picture", "http://schemas.openxmlformats.org/drawingml/2006/picture", "http://purl.oclc.org/ooxml/drawingml/picture"),
        new("DrawingML lockedCanvas", "http://schemas.openxmlformats.org/drawingml/2006/lockedCanvas", "http://purl.oclc.org/ooxml/drawingml/lockedCanvas"),
        new("Relationships (in markup)", RelationshipsTransitional, RelationshipsStrict),
        new("Math", "http://schemas.openxmlformats.org/officeDocument/2006/math", "http://purl.oclc.org/ooxml/officeDocument/math"),
        new("Extended properties", "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties", "http://purl.oclc.org/ooxml/officeDocument/extendedProperties"),
        new("Custom properties", "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties", "http://purl.oclc.org/ooxml/officeDocument/customProperties"),
        new("docPropsVTypes", "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes", "http://purl.oclc.org/ooxml/officeDocument/docPropsVTypes"),
        new("Custom XML", "http://schemas.openxmlformats.org/officeDocument/2006/customXml", "http://purl.oclc.org/ooxml/officeDocument/customXml"),
        new("Shared types", "http://schemas.openxmlformats.org/officeDocument/2006/sharedTypes", "http://purl.oclc.org/ooxml/officeDocument/sharedTypes"),
        new("SpreadsheetML (embedded chart data)", "http://schemas.openxmlformats.org/spreadsheetml/2006/main", "http://purl.oclc.org/ooxml/spreadsheetml/main"),
    ];

    private static readonly FrozenDictionary<string, string> s_toTransitional = BuildMap(strictToTransitional: true);
    private static readonly FrozenDictionary<string, string> s_toStrict = BuildMap(strictToTransitional: false);

    /// <summary>Gets the rows of the table of spec 06 section 6.9 that are namespaces, in the order of the table.</summary>
    public static ImmutableArray<OoxmlNamespacePair> Table { get; } = [.. s_pairs];

    /// <summary>
    /// Tells whether a namespace URI is a Strict namespace of ISO/IEC 29500-1, which is every URI that starts with
    /// <see cref="StrictNamespacePrefix"/>. This is wider than <see cref="Table"/>: it also holds for the Strict namespaces of the vocabularies
    /// that PowerSharp does not map, for example WordprocessingML, which the detection of the conformance class of a package still recognizes.
    /// </summary>
    /// <param name="namespaceUri">The namespace URI, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the URI is in the Strict namespace family.</returns>
    public static bool IsStrictFamily(string? namespaceUri)
    {
        return namespaceUri is not null
            && namespaceUri.StartsWith(StrictNamespacePrefix, StringComparison.Ordinal)
            && namespaceUri.Length > StrictNamespacePrefix.Length;
    }

    /// <summary>Tells whether a namespace URI is the Strict URI of a row of <see cref="Table"/>.</summary>
    /// <param name="namespaceUri">The namespace URI, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the URI is one of the Strict URIs of the table.</returns>
    public static bool IsStrict(string? namespaceUri)
    {
        return namespaceUri is not null && s_toTransitional.ContainsKey(namespaceUri);
    }

    /// <summary>Maps a Strict namespace URI of the table to its Transitional counterpart (FR-PKG-301).</summary>
    /// <param name="namespaceUri">The namespace URI.</param>
    /// <returns>The Transitional counterpart, or <paramref name="namespaceUri"/> itself (the same instance) when it is not a Strict URI of the table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUri"/> is <see langword="null"/>.</exception>
    public static string ToTransitional(string namespaceUri)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        return IsStrictFamily(namespaceUri) && s_toTransitional.TryGetValue(namespaceUri, out string? transitional) ? transitional : namespaceUri;
    }

    /// <summary>Maps a Transitional namespace URI of the table to its Strict counterpart (FR-PKG-304).</summary>
    /// <param name="namespaceUri">The namespace URI.</param>
    /// <returns>The Strict counterpart, or <paramref name="namespaceUri"/> itself (the same instance) when it is not a Transitional URI of the table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUri"/> is <see langword="null"/>.</exception>
    public static string ToStrict(string namespaceUri)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        return s_toStrict.TryGetValue(namespaceUri, out string? strict) ? strict : namespaceUri;
    }

    /// <summary>
    /// Maps a Strict relationship type of the Office document vocabulary to its Transitional counterpart (FR-PKG-302): the Strict prefix becomes the
    /// Transitional prefix and the name is kept, apart from <c>extendedProperties</c> and <c>customProperties</c>. <c>metadata/thumbnail</c>, which PowerPoint
    /// writes with the Strict prefix, becomes the OPC type of the thumbnail.
    /// </summary>
    /// <param name="relationshipType">The relationship type.</param>
    /// <returns>The Transitional type, or <paramref name="relationshipType"/> itself (the same instance) when it is not a Strict type of the Office document vocabulary, has no name after the prefix, or is an OPC type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationshipType"/> is <see langword="null"/>.</exception>
    public static string ToTransitionalRelationshipType(string relationshipType)
    {
        ArgumentNullException.ThrowIfNull(relationshipType);
        if (relationshipType.Length <= StrictRelationshipTypePrefix.Length
            || !relationshipType.StartsWith(StrictRelationshipTypePrefix, StringComparison.Ordinal))
        {
            return relationshipType;
        }

        ReadOnlySpan<char> name = relationshipType.AsSpan(StrictRelationshipTypePrefix.Length);
        if (name.SequenceEqual(StrictExtendedPropertiesName))
        {
            return TransitionalRelationshipTypePrefix + TransitionalExtendedPropertiesName;
        }

        // PowerPoint 16.0 writes the thumbnail relationship of a Strict package with the Strict Office prefix; the type itself is one of the OPC.
        if (name.SequenceEqual(MisplacedThumbnailName))
        {
            return PackageThumbnail.RelationshipType;
        }

        return name.SequenceEqual(StrictCustomPropertiesName)
            ? TransitionalRelationshipTypePrefix + TransitionalCustomPropertiesName
            : string.Concat(TransitionalRelationshipTypePrefix, name);
    }

    /// <summary>
    /// Maps a Transitional relationship type of the Office document vocabulary to its Strict counterpart (FR-PKG-304), the inverse of
    /// <see cref="ToTransitionalRelationshipType"/>.
    /// </summary>
    /// <param name="relationshipType">The relationship type.</param>
    /// <returns>The Strict type, or <paramref name="relationshipType"/> itself (the same instance) when it is not a Transitional type of the Office document vocabulary, has no name after the prefix, or is an OPC type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationshipType"/> is <see langword="null"/>.</exception>
    public static string ToStrictRelationshipType(string relationshipType)
    {
        ArgumentNullException.ThrowIfNull(relationshipType);
        if (relationshipType.Length <= TransitionalRelationshipTypePrefix.Length
            || !relationshipType.StartsWith(TransitionalRelationshipTypePrefix, StringComparison.Ordinal))
        {
            return relationshipType;
        }

        ReadOnlySpan<char> name = relationshipType.AsSpan(TransitionalRelationshipTypePrefix.Length);
        if (name.SequenceEqual(TransitionalExtendedPropertiesName))
        {
            return StrictRelationshipTypePrefix + StrictExtendedPropertiesName;
        }

        return name.SequenceEqual(TransitionalCustomPropertiesName)
            ? StrictRelationshipTypePrefix + StrictCustomPropertiesName
            : string.Concat(StrictRelationshipTypePrefix, name);
    }

    private static FrozenDictionary<string, string> BuildMap(bool strictToTransitional)
    {
        var map = new Dictionary<string, string>(s_pairs.Length, StringComparer.Ordinal);
        foreach (OoxmlNamespacePair pair in s_pairs)
        {
            if (strictToTransitional)
            {
                map.Add(pair.Strict, pair.Transitional);
            }
            else
            {
                map.Add(pair.Transitional, pair.Strict);
            }
        }

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
