// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Packaging.Namespaces;

/// <summary>
/// The registry of content that only the Transitional conformance class allows: namespaces, elements, relationship types and content types
/// that Strict output must leave out (ECMA-376-4:2016 migration features; spec 06 sections 3.3 and 6.9, FR-PKG-305). Every entry belongs to a
/// <em>kind</em>, which is what <c>PS0660</c> is reported for once (<see cref="TransitionalOnlyOmission"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>What the default holds.</b> Only content that the spec chapters name: VML (the drawing part of content type
/// <c>application/vnd.openxmlformats-officedocument.vmlDrawing</c> and its relationship type, and the VML namespaces <c>v</c>, <c>o</c> and
/// <c>pvml</c> of spec 06 section 6.8, with the VML client-data namespaces of the Word and Excel flavours that ECMA-376-4 defines next to them) as
/// kind <see cref="VmlKind"/>, and the DrawingML compatibility namespace (the <c>com:legacyDrawing</c> element that refers to a VML diagram, which an
/// <c>a:graphicData@uri</c> names) with the legacy diagram text part as kind <see cref="LegacyDiagramKind"/> (spec 09, spec 15 SR-MED-050). The
/// owning chapters add what else they find in ISO/IEC 29500-4 with <see cref="WithNamespace"/>, <see cref="WithElement"/>,
/// <see cref="WithRelationshipType"/> and <see cref="WithContentType"/>: chapter 21 lists the Transitional-only attributes and elements that
/// PowerSharp can emit (spec 21 section 6.9, open question 5).
/// </para>
/// <para>
/// <b>Matching.</b> Names compare as written (ordinal, case-sensitive). A namespace entry covers every element and attribute in that namespace; an
/// element entry covers one element name. Callers work with the canonical Transitional names of <see cref="OoxmlNamespaces"/>, but the lookups also
/// accept the Strict spelling of a namespace or a relationship type of the table of spec 06 section 6.9 and map it first, so that content read from a
/// Strict package is classified the same way. A registry is immutable and thread-safe; the <c>With</c> methods return a new one.
/// </para>
/// </remarks>
public sealed class TransitionalOnlyContent
{
    /// <summary>The kind of VML content: VML drawing parts, and elements and attributes in the VML namespaces.</summary>
    public const string VmlKind = "vml";

    /// <summary>The kind of legacy diagram content: the DrawingML compatibility namespace and the legacy diagram text part.</summary>
    public const string LegacyDiagramKind = "legacyDiagram";

    /// <summary>The namespace of VML (<c>v</c>).</summary>
    public const string VmlNamespace = "urn:schemas-microsoft-com:vml";

    /// <summary>The namespace of the Office extensions of VML (<c>o</c>).</summary>
    public const string VmlOfficeNamespace = "urn:schemas-microsoft-com:office:office";

    /// <summary>The namespace of the PowerPoint extensions of VML (<c>pvml</c>).</summary>
    public const string VmlPowerPointNamespace = "urn:schemas-microsoft-com:office:powerpoint";

    /// <summary>The namespace of the Word extensions of VML (<c>w10</c>).</summary>
    public const string VmlWordNamespace = "urn:schemas-microsoft-com:office:word";

    /// <summary>The namespace of the Excel extensions of VML (<c>x</c>).</summary>
    public const string VmlExcelNamespace = "urn:schemas-microsoft-com:office:excel";

    /// <summary>The DrawingML compatibility namespace, the <c>a:graphicData@uri</c> of a legacy drawing (<c>com:legacyDrawing</c>).</summary>
    public const string DrawingMlCompatibilityNamespace = "http://schemas.openxmlformats.org/drawingml/2006/compatibility";

    /// <summary>The Transitional relationship type of a VML drawing part.</summary>
    public const string VmlDrawingRelationshipType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "vmlDrawing";

    /// <summary>The Transitional relationship type of a legacy diagram text part.</summary>
    public const string LegacyDiagramTextRelationshipType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "legacyDiagramText";

    /// <summary>The content type of a VML drawing part.</summary>
    public const string VmlDrawingContentType = "application/vnd.openxmlformats-officedocument.vmlDrawing";

    private readonly FrozenDictionary<string, string> _namespaces;
    private readonly FrozenDictionary<(string Namespace, string LocalName), string> _elements;
    private readonly FrozenDictionary<string, string> _relationshipTypes;
    private readonly FrozenDictionary<string, string> _contentTypes;

    private TransitionalOnlyContent(
        FrozenDictionary<string, string> namespaces,
        FrozenDictionary<(string Namespace, string LocalName), string> elements,
        FrozenDictionary<string, string> relationshipTypes,
        FrozenDictionary<string, string> contentTypes)
    {
        _namespaces = namespaces;
        _elements = elements;
        _relationshipTypes = relationshipTypes;
        _contentTypes = contentTypes;
    }

    /// <summary>Gets the default registry: the VML and legacy diagram content that the spec chapters name.</summary>
    public static TransitionalOnlyContent Default { get; } = CreateDefault();

    /// <summary>Gets a registry without entries, the starting point for a writer that decides for itself what Strict cannot express.</summary>
    public static TransitionalOnlyContent Empty { get; } = new(
        FrozenDictionary<string, string>.Empty,
        FrozenDictionary<(string Namespace, string LocalName), string>.Empty,
        FrozenDictionary<string, string>.Empty,
        FrozenDictionary<string, string>.Empty);

    /// <summary>Finds the kind of a namespace that only Transitional allows, so that every element and attribute in it is Transitional-only.</summary>
    /// <param name="namespaceUri">The namespace name; the Strict spelling of a namespace of the table of spec 06 section 6.9 is mapped first.</param>
    /// <returns>The kind, or <see langword="null"/> when the namespace is not registered.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUri"/> is <see langword="null"/>.</exception>
    public string? FindNamespaceKind(string namespaceUri)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        return _namespaces.TryGetValue(OoxmlNamespaces.ToTransitional(namespaceUri), out string? kind) ? kind : null;
    }

    /// <summary>Finds the kind of an element that only Transitional allows: a registered element, or an element in a registered namespace.</summary>
    /// <param name="namespaceUri">The namespace name of the element; <see langword="null"/> or empty for an element in no namespace.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <returns>The kind, or <see langword="null"/> when neither the element nor its namespace is registered.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is <see langword="null"/>.</exception>
    public string? FindElementKind(string? namespaceUri, string localName)
    {
        ArgumentNullException.ThrowIfNull(localName);
        if (string.IsNullOrEmpty(namespaceUri))
        {
            return null;
        }

        string canonical = OoxmlNamespaces.ToTransitional(namespaceUri);
        if (_elements.TryGetValue((canonical, localName), out string? kind))
        {
            return kind;
        }

        return _namespaces.TryGetValue(canonical, out kind) ? kind : null;
    }

    /// <summary>Finds the kind of a relationship type that only Transitional allows (the relationship targets a Transitional-only part).</summary>
    /// <param name="relationshipType">The relationship type; the Strict spelling is mapped first (FR-PKG-302).</param>
    /// <returns>The kind, or <see langword="null"/> when the type is not registered.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationshipType"/> is <see langword="null"/>.</exception>
    public string? FindRelationshipTypeKind(string relationshipType)
    {
        ArgumentNullException.ThrowIfNull(relationshipType);
        return _relationshipTypes.TryGetValue(OoxmlNamespaces.ToTransitionalRelationshipType(relationshipType), out string? kind) ? kind : null;
    }

    /// <summary>Finds the kind of a content type that only Transitional allows (a part of this content type is Transitional-only).</summary>
    /// <param name="contentType">The content type, compared as written.</param>
    /// <returns>The kind, or <see langword="null"/> when the content type is not registered.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="contentType"/> is <see langword="null"/>.</exception>
    public string? FindContentTypeKind(string contentType)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        return _contentTypes.TryGetValue(contentType, out string? kind) ? kind : null;
    }

    /// <summary>Creates a registry with one more Transitional-only namespace; the entry of a namespace that is registered replaces it.</summary>
    /// <param name="kind">The kind that <c>PS0660</c> is reported once for, for example <see cref="VmlKind"/>.</param>
    /// <param name="namespaceUri">The namespace name, in its Transitional spelling.</param>
    /// <returns>The new registry, or this registry when the entry exists already.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An argument is empty.</exception>
    public TransitionalOnlyContent WithNamespace(string kind, string namespaceUri)
    {
        ValidateName(kind, nameof(kind));
        ValidateName(namespaceUri, nameof(namespaceUri));
        FrozenDictionary<string, string>? namespaces = Add(_namespaces, namespaceUri, kind);
        return namespaces is null ? this : new TransitionalOnlyContent(namespaces, _elements, _relationshipTypes, _contentTypes);
    }

    /// <summary>Creates a registry with one more Transitional-only element; the entry of an element that is registered replaces it.</summary>
    /// <param name="kind">The kind that <c>PS0660</c> is reported once for.</param>
    /// <param name="namespaceUri">The namespace name of the element, in its Transitional spelling.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <returns>The new registry, or this registry when the entry exists already.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An argument is empty.</exception>
    public TransitionalOnlyContent WithElement(string kind, string namespaceUri, string localName)
    {
        ValidateName(kind, nameof(kind));
        ValidateName(namespaceUri, nameof(namespaceUri));
        ValidateName(localName, nameof(localName));
        FrozenDictionary<(string Namespace, string LocalName), string>? elements = Add(_elements, (namespaceUri, localName), kind);
        return elements is null ? this : new TransitionalOnlyContent(_namespaces, elements, _relationshipTypes, _contentTypes);
    }

    /// <summary>Creates a registry with one more Transitional-only relationship type; the entry of a type that is registered replaces it.</summary>
    /// <param name="kind">The kind that <c>PS0660</c> is reported once for.</param>
    /// <param name="relationshipType">The relationship type, in its Transitional spelling.</param>
    /// <returns>The new registry, or this registry when the entry exists already.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An argument is empty.</exception>
    public TransitionalOnlyContent WithRelationshipType(string kind, string relationshipType)
    {
        ValidateName(kind, nameof(kind));
        ValidateName(relationshipType, nameof(relationshipType));
        FrozenDictionary<string, string>? types = Add(_relationshipTypes, relationshipType, kind);
        return types is null ? this : new TransitionalOnlyContent(_namespaces, _elements, types, _contentTypes);
    }

    /// <summary>Creates a registry with one more Transitional-only content type; the entry of a content type that is registered replaces it.</summary>
    /// <param name="kind">The kind that <c>PS0660</c> is reported once for.</param>
    /// <param name="contentType">The content type.</param>
    /// <returns>The new registry, or this registry when the entry exists already.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An argument is empty.</exception>
    public TransitionalOnlyContent WithContentType(string kind, string contentType)
    {
        ValidateName(kind, nameof(kind));
        ValidateName(contentType, nameof(contentType));
        FrozenDictionary<string, string>? types = Add(_contentTypes, contentType, kind);
        return types is null ? this : new TransitionalOnlyContent(_namespaces, _elements, _relationshipTypes, types);
    }

    private static TransitionalOnlyContent CreateDefault()
    {
        var namespaces = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [VmlNamespace] = VmlKind,
            [VmlOfficeNamespace] = VmlKind,
            [VmlPowerPointNamespace] = VmlKind,
            [VmlWordNamespace] = VmlKind,
            [VmlExcelNamespace] = VmlKind,
            [DrawingMlCompatibilityNamespace] = LegacyDiagramKind,
        };
        var relationshipTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [VmlDrawingRelationshipType] = VmlKind,
            [LegacyDiagramTextRelationshipType] = LegacyDiagramKind,
        };
        var contentTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [VmlDrawingContentType] = VmlKind,
        };
        return new TransitionalOnlyContent(
            namespaces.ToFrozenDictionary(StringComparer.Ordinal),
            new Dictionary<(string Namespace, string LocalName), string>().ToFrozenDictionary(),
            relationshipTypes.ToFrozenDictionary(StringComparer.Ordinal),
            contentTypes.ToFrozenDictionary(StringComparer.Ordinal));
    }

    // The table with one more entry, or null when it holds that entry with that kind already.
    private static FrozenDictionary<string, string>? Add(FrozenDictionary<string, string> table, string key, string kind)
    {
        if (table.TryGetValue(key, out string? existing) && string.Equals(existing, kind, StringComparison.Ordinal))
        {
            return null;
        }

        var copy = new Dictionary<string, string>(table, StringComparer.Ordinal) { [key] = kind };
        return copy.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static FrozenDictionary<(string Namespace, string LocalName), string>? Add(
        FrozenDictionary<(string Namespace, string LocalName), string> table,
        (string Namespace, string LocalName) key,
        string kind)
    {
        if (table.TryGetValue(key, out string? existing) && string.Equals(existing, kind, StringComparison.Ordinal))
        {
            return null;
        }

        var copy = new Dictionary<(string Namespace, string LocalName), string>(table) { [key] = kind };
        return copy.ToFrozenDictionary();
    }

    private static void ValidateName(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(value, parameterName);
    }
}
