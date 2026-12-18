// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Styles;

/// <summary>
/// The index of the styles of an ODF document, built before content is mapped (spec 23 section 4.4, FR-ODP-050, FR-ODP-056, FR-ODP-057, section 6.1
/// step 2): the common styles of <c>office:styles</c>, the automatic styles of <c>office:automatic-styles</c> of <c>styles.xml</c> and of
/// <c>content.xml</c>, each scoped to its file, the default styles (<c>style:default-style</c>) of every family, the font-face declarations, and the
/// other named elements of the style containers that later steps look up by name.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The parts are read forward, once, with the hardened reader (FR-ODP-030). A reader that walks a part calls
/// <see cref="TryReadContainer"/> on each child of the root: it consumes <c>office:font-face-decls</c>, <c>office:styles</c> and
/// <c>office:automatic-styles</c>, leaves the reader behind them like <see cref="XmlReader.Skip"/>, and returns <see langword="false"/> for any other
/// element, which the caller reads itself (the master pages and the body are not the index's). <see cref="ReadPart"/> does the whole walk for a
/// reader on the document root and skips everything else. The index of a package is filled from <c>styles.xml</c> first and then
/// <c>content.xml</c>, with <see cref="OdfStyleSource"/> naming the file; a flat document is read as the two virtual parts of
/// <see cref="PowerSharp.Formats.Odf.Flat.FlatOdfReader"/>.
/// </para>
/// <para>
/// <b>What is kept.</b> A <c>style:style</c> is an <see cref="OdfStyle"/> that holds its element whole: property elements, <c>style:map</c> and every
/// attribute and child the index does not interpret, including those of foreign namespaces, so that the writer (FR-ODP-371, FR-ODP-058) and the
/// preservation of unmapped content lose nothing. Any other element of a container is an <see cref="OdfStyleResource"/>: <c>draw:gradient</c>,
/// <c>draw:hatch</c>, <c>draw:marker</c>, <c>draw:stroke-dash</c>, <c>draw:fill-image</c>, <c>draw:opacity</c>, <c>text:list-style</c>,
/// <c>text:outline-style</c>, the <c>number:</c> data styles, <c>style:page-layout</c>, <c>style:presentation-page-layout</c>,
/// <c>table:table-template</c>, configuration elements and so on, found by their name. The default graphic style is an ordinary default style
/// of the index, which the resolver uses and the writer writes back unchanged (FR-ODP-056).
/// </para>
/// <para>
/// <b>Foreign content.</b> An element in a foreign namespace directly inside a container is not a style. When <see cref="SetPreservation"/> has
/// given the file a capture and a model node, the element becomes an <c>Odf</c> payload of the node at the part level (FR-ODP-033) and PS2305 is
/// reported; without them it is kept as an unnamed <see cref="OdfStyleResource"/> so that it is not lost.
/// </para>
/// <para>
/// <b>Lookup.</b> An element names its style, and the style is the automatic style of that name in the element's own file, else the common style
/// (<see cref="TryFind(OdfStyleFamily, string, OdfStyleSource, out OdfStyle)"/>, spec 23 section 6.2); the parent of a style is a common style (<see cref="TryFindCommon(OdfStyleFamily, string, out OdfStyle)"/>); the defaults of a family are
/// found with <see cref="TryFindDefault(OdfStyleFamily, out OdfStyle)"/>. Names are compared as given (SR-ODP-008), and the family is part of the key: a graphic style and a
/// paragraph style may share a name. A name used twice in one scope and family keeps the first style and reports PS2306; every style stays in
/// <see cref="Styles"/>. A style without a name or family, or with an empty parent name, is reported with PS2308 and the invalid part is ignored.
/// </para>
/// <para>
/// The index holds what the part holds and nothing more: its size follows from the XML limits of the part, and the depth of a parent chain is
/// bounded where the chains are followed (FR-ODP-450), not here. The index is not thread safe while it is being filled.
/// </para>
/// </remarks>
internal sealed class OdfStyleIndex
{
    private const string StylesPartName = "styles.xml";
    private const string ContentPartName = "content.xml";

    private readonly OperationScope _scope;
    private readonly string _partPrefix;
    private readonly List<OdfStyle> _styles = [];
    private readonly List<OdfStyleResource> _resources = [];
    private readonly Dictionary<(string Family, string Name), OdfStyle> _common = [];
    private readonly Dictionary<(string Family, string Name), OdfStyle>[] _automatic = [[], []];
    private readonly Dictionary<string, OdfStyle> _defaults = new(StringComparer.Ordinal);
    private readonly List<OdfStyle> _defaultList = [];
    private readonly Dictionary<(string Uri, string LocalName, string Name), OdfStyleResource> _commonResources = [];
    private readonly Dictionary<(string Uri, string LocalName, string Name), OdfStyleResource>[] _automaticResources = [[], []];
    private readonly Dictionary<(string Uri, string Name), OdfStyleResource> _commonResourcesByName = [];
    private readonly Dictionary<(string Uri, string Name), OdfStyleResource>[] _automaticResourcesByName = [[], []];
    private readonly (OdfPreservationCapture? Capture, ModelNode? Target)[] _preservation = new (OdfPreservationCapture?, ModelNode?)[2];

    /// <summary>Initializes an empty index.</summary>
    /// <param name="scope">The operation scope: diagnostics and cancellation.</param>
    /// <param name="partPrefix">The directory of the document inside the package when it is a subdocument (<c>Object 1/</c>), or empty for the main document; it makes the part names of diagnostics.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> or <paramref name="partPrefix"/> is <see langword="null"/>.</exception>
    public OdfStyleIndex(OperationScope scope, string partPrefix = "")
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(partPrefix);
        _scope = scope;
        _partPrefix = partPrefix;
        FontFaces = new OdfFontFaces(scope);
    }

    /// <summary>Gets the font-face declarations of both files (FR-ODP-057).</summary>
    public OdfFontFaces FontFaces { get; }

    /// <summary>Gets every style read (common, automatic and default, of both files) in the order read, including those whose name repeats an earlier one.</summary>
    public IReadOnlyList<OdfStyle> Styles => _styles;

    /// <summary>Gets the default styles (<c>style:default-style</c>) that the lookup returns, in the order read.</summary>
    public IReadOnlyList<OdfStyle> DefaultStyles => _defaultList;

    /// <summary>Gets every other element of the style containers in the order read.</summary>
    public IReadOnlyList<OdfStyleResource> Resources => _resources;

    /// <summary>
    /// Sets where the foreign elements of the containers of a file are preserved (FR-ODP-033). Call it before the file is read; without it the
    /// foreign elements are kept as resources.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <param name="capture">The capture of the file's part.</param>
    /// <param name="target">The model node that gets the payloads, usually the presentation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="capture"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="source"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public void SetPreservation(OdfStyleSource source, OdfPreservationCapture capture, ModelNode target)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(target);
        _preservation[IndexOf(source)] = (capture, target);
    }

    /// <summary>Reads the style containers of a whole part: the reader is on the document, and everything but the three containers is skipped.</summary>
    /// <param name="reader">The reader, before or on the root element.</param>
    /// <param name="source">The file the part is.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="source"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public void ReadPart(XmlReader reader, OdfStyleSource source)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _ = IndexOf(source);
        if (reader.MoveToContent() != XmlNodeType.Element)
        {
            return;
        }

        if (reader.IsEmptyElement)
        {
            _ = reader.Read();
            return;
        }

        int depth = reader.Depth;
        _ = reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (!TryReadContainer(reader, source))
            {
                reader.Skip();
            }
        }

        if (!reader.EOF)
        {
            _ = reader.Read();
        }
    }

    /// <summary>
    /// Reads the element the reader is on when it is <c>office:font-face-decls</c>, <c>office:styles</c> or <c>office:automatic-styles</c>, and
    /// moves the reader behind it, as <see cref="XmlReader.Skip"/> does.
    /// </summary>
    /// <param name="reader">The reader, on any node.</param>
    /// <param name="source">The file the part is.</param>
    /// <returns><see langword="true"/> when the element was one of the three and has been read; <see langword="false"/> when the reader is on something else and has not moved.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="source"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public bool TryReadContainer(XmlReader reader, OdfStyleSource source)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _ = IndexOf(source);
        if (OdfNamespaces.IsElement(reader, OdfNamespace.Office, "font-face-decls"))
        {
            ReadFontFaceDecls(reader, source);
            return true;
        }

        if (OdfNamespaces.IsElement(reader, OdfNamespace.Office, "styles"))
        {
            ReadStyles(reader, source);
            return true;
        }

        if (OdfNamespaces.IsElement(reader, OdfNamespace.Office, "automatic-styles"))
        {
            ReadAutomaticStyles(reader, source);
            return true;
        }

        return false;
    }

    /// <summary>Reads the <c>office:font-face-decls</c> element the reader is on into <see cref="FontFaces"/> and moves the reader behind it.</summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="source">The file the part is.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reader"/> is not on <c>office:font-face-decls</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="source"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public void ReadFontFaceDecls(XmlReader reader, OdfStyleSource source)
    {
        ReadContainer(reader, source, "font-face-decls", OdfStyleKind.Common);
    }

    /// <summary>Reads the <c>office:styles</c> element the reader is on (the common and default styles) and moves the reader behind it.</summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="source">The file the part is.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reader"/> is not on <c>office:styles</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="source"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public void ReadStyles(XmlReader reader, OdfStyleSource source)
    {
        ReadContainer(reader, source, "styles", OdfStyleKind.Common);
    }

    /// <summary>Reads the <c>office:automatic-styles</c> element the reader is on and moves the reader behind it.</summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="source">The file the part is; the styles are scoped to it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reader"/> is not on <c>office:automatic-styles</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="source"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public void ReadAutomaticStyles(XmlReader reader, OdfStyleSource source)
    {
        ReadContainer(reader, source, "automatic-styles", OdfStyleKind.Automatic);
    }

    /// <summary>Finds the style an element refers to by name: the automatic style of the element's file, else the common style (spec 23 section 6.2 step 1).</summary>
    /// <param name="family">The family of the reference (a shape names a graphic or presentation style, a paragraph a paragraph style).</param>
    /// <param name="name">The style name; the comparison is ordinal.</param>
    /// <param name="scope">The file that contains the element.</param>
    /// <param name="style">The style, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the style exists.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public bool TryFind(OdfStyleFamily family, string? name, OdfStyleSource scope, out OdfStyle style)
    {
        return TryFind(OdfStyleFamilies.NameOf(family) ?? string.Empty, name, scope, out style);
    }

    /// <summary>Finds the style an element refers to by name, for a family that <see cref="OdfStyleFamily"/> does not list.</summary>
    /// <param name="familyName">The <c>style:family</c> value.</param>
    /// <param name="name">The style name; the comparison is ordinal.</param>
    /// <param name="scope">The file that contains the element.</param>
    /// <param name="style">The style, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the style exists.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="familyName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public bool TryFind(string familyName, string? name, OdfStyleSource scope, out OdfStyle style)
    {
        return TryFindAutomatic(familyName, name, scope, out style) || TryFindCommon(familyName, name, out style);
    }

    /// <summary>Finds the automatic style of a file by name.</summary>
    /// <param name="familyName">The <c>style:family</c> value.</param>
    /// <param name="name">The style name; the comparison is ordinal.</param>
    /// <param name="scope">The file whose automatic styles are searched.</param>
    /// <param name="style">The style, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the file has the automatic style.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="familyName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public bool TryFindAutomatic(string familyName, string? name, OdfStyleSource scope, out OdfStyle style)
    {
        ArgumentNullException.ThrowIfNull(familyName);
        Dictionary<(string Family, string Name), OdfStyle> map = _automatic[IndexOf(scope)];
        style = null!;
        return name is not null && map.TryGetValue((familyName, name), out style!);
    }

    /// <summary>Finds a common style by name: the parent of a style, and the style an automatic style does not hide.</summary>
    /// <param name="familyName">The <c>style:family</c> value.</param>
    /// <param name="name">The style name; the comparison is ordinal.</param>
    /// <param name="style">The style, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the common style exists.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="familyName"/> is <see langword="null"/>.</exception>
    public bool TryFindCommon(string familyName, string? name, out OdfStyle style)
    {
        ArgumentNullException.ThrowIfNull(familyName);
        style = null!;
        return name is not null && _common.TryGetValue((familyName, name), out style!);
    }

    /// <summary>Finds a common style by name.</summary>
    /// <param name="family">The family.</param>
    /// <param name="name">The style name; the comparison is ordinal.</param>
    /// <param name="style">The style, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the common style exists.</returns>
    public bool TryFindCommon(OdfStyleFamily family, string? name, out OdfStyle style)
    {
        return TryFindCommon(OdfStyleFamilies.NameOf(family) ?? string.Empty, name, out style);
    }

    /// <summary>Finds the default style of a family (FR-ODP-050, FR-ODP-056).</summary>
    /// <param name="family">The family.</param>
    /// <param name="style">The default style, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the document has a <c>style:default-style</c> for the family.</returns>
    public bool TryFindDefault(OdfStyleFamily family, out OdfStyle style)
    {
        return TryFindDefault(OdfStyleFamilies.NameOf(family) ?? string.Empty, out style);
    }

    /// <summary>Finds the default style of a family by its <c>style:family</c> value.</summary>
    /// <param name="familyName">The <c>style:family</c> value.</param>
    /// <param name="style">The default style, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the document has a <c>style:default-style</c> for the family.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="familyName"/> is <see langword="null"/>.</exception>
    public bool TryFindDefault(string familyName, out OdfStyle style)
    {
        ArgumentNullException.ThrowIfNull(familyName);
        return _defaults.TryGetValue(familyName, out style!);
    }

    /// <summary>
    /// Finds a named element of the containers that is not a style: the automatic one of the file, else the common one. The name is the
    /// <c>style:name</c>, <c>draw:name</c> or <c>table:name</c> of the element.
    /// </summary>
    /// <param name="ns">The namespace of the element, for example <see cref="OdfNamespace.Draw"/>.</param>
    /// <param name="localName">The local name of the element, for example <c>gradient</c>.</param>
    /// <param name="name">The name; the comparison is ordinal.</param>
    /// <param name="scope">The file that contains the reference.</param>
    /// <param name="resource">The resource, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the resource exists.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public bool TryFindResource(OdfNamespace ns, string localName, string? name, OdfStyleSource scope, out OdfStyleResource resource)
    {
        ArgumentNullException.ThrowIfNull(localName);
        Dictionary<(string Uri, string LocalName, string Name), OdfStyleResource> automatic = _automaticResources[IndexOf(scope)];
        resource = null!;
        string? uri = OdfNamespaces.UriOf(ns);
        return uri is not null
            && name is not null
            && (automatic.TryGetValue((uri, localName, name), out resource!) || _commonResources.TryGetValue((uri, localName, name), out resource!));
    }

    /// <summary>
    /// Finds a named element of a namespace whatever its local name: the one reference that does not say which element it names, such as the
    /// <c>style:data-style-name</c> of a style, which names a <c>number:date-style</c>, a <c>number:time-style</c> or another data style.
    /// </summary>
    /// <param name="ns">The namespace of the element, for example <see cref="OdfNamespace.Number"/>.</param>
    /// <param name="name">The name; the comparison is ordinal.</param>
    /// <param name="scope">The file that contains the reference.</param>
    /// <param name="resource">The first resource of that name, automatic before common, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when a resource exists.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public bool TryFindResource(OdfNamespace ns, string? name, OdfStyleSource scope, out OdfStyleResource resource)
    {
        Dictionary<(string Uri, string Name), OdfStyleResource> automatic = _automaticResourcesByName[IndexOf(scope)];
        resource = null!;
        string? uri = OdfNamespaces.UriOf(ns);
        return uri is not null
            && name is not null
            && (automatic.TryGetValue((uri, name), out resource!) || _commonResourcesByName.TryGetValue((uri, name), out resource!));
    }

    private static int IndexOf(OdfStyleSource source)
    {
        int index = (int)source;
        return index is 0 or 1 ? index : throw new ArgumentOutOfRangeException(nameof(source));
    }

    private static string? NameOfResource(OdfStyleElement element)
    {
        string? name = element.GetAttribute(OdfNamespace.Style, "name") ?? element.GetAttribute(OdfNamespace.Draw, "name") ?? element.GetAttribute(OdfNamespace.Table, "name");
        return string.IsNullOrEmpty(name) ? null : name;
    }

    private DiagnosticLocation? Locate(XmlReader reader, OdfStyleSource source)
    {
        string part = _partPrefix + (source == OdfStyleSource.Styles ? StylesPartName : ContentPartName);
        if (reader is IXmlLineInfo info && info.HasLineInfo())
        {
            return new DiagnosticLocation(PartName: part, Line: info.LineNumber, Column: info.LinePosition);
        }

        return new DiagnosticLocation(PartName: part);
    }

    private void ReadContainer(XmlReader reader, OdfStyleSource source, string containerName, OdfStyleKind containerKind)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _ = IndexOf(source);
        if (!OdfNamespaces.IsElement(reader, OdfNamespace.Office, containerName))
        {
            throw new ArgumentException("The reader must be on office:" + containerName + ".", nameof(reader));
        }

        if (reader.IsEmptyElement)
        {
            _ = reader.Read();
            return;
        }

        bool fontFaces = containerKind == OdfStyleKind.Common && string.Equals(containerName, "font-face-decls", StringComparison.Ordinal);
        int depth = reader.Depth;
        _ = reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Skip();
            }
            else if (fontFaces && OdfNamespaces.IsElement(reader, OdfNamespace.Style, "font-face"))
            {
                DiagnosticLocation? location = Locate(reader, source);
                var element = OdfStyleElement.Read(reader, _scope);
                _ = FontFaces.Add(element, source, location);
            }
            else if (!fontFaces && OdfNamespaces.IsElement(reader, OdfNamespace.Style, "style"))
            {
                ReadStyle(reader, source, containerKind);
            }
            else if (!fontFaces && OdfNamespaces.IsElement(reader, OdfNamespace.Style, "default-style"))
            {
                ReadStyle(reader, source, OdfStyleKind.Default);
            }
            else
            {
                ReadOther(reader, source, containerKind);
            }
        }

        if (!reader.EOF)
        {
            _ = reader.Read();
        }
    }

    private void ReadStyle(XmlReader reader, OdfStyleSource source, OdfStyleKind kind)
    {
        DiagnosticLocation? location = Locate(reader, source);
        var element = OdfStyleElement.Read(reader, _scope);
        string? familyText = element.GetAttribute(OdfNamespace.Style, "family");
        if (string.IsNullOrEmpty(familyText))
        {
            OdfValueSupport.ReportInvalid(_scope, "style:family", location);
            return;
        }

        _ = OdfStyleFamilies.TryParse(familyText, out OdfStyleFamily family);
        string name = string.Empty;
        if (kind != OdfStyleKind.Default)
        {
            string? rawName = element.GetAttribute(OdfNamespace.Style, "name");
            if (!OdfName.TryRead(rawName, _scope, "style:name", location, out name))
            {
                if (rawName is null)
                {
                    OdfValueSupport.ReportInvalid(_scope, "style:name", location);
                }

                return;
            }
        }

        _ = OdfName.TryRead(element.GetAttribute(OdfNamespace.Style, "parent-style-name"), _scope, "style:parent-style-name", location, out string parent);
        var style = new OdfStyle(element, kind, source, family, familyText, name, parent.Length == 0 ? null : parent, _styles.Count, location);
        _styles.Add(style);
        bool added = kind switch
        {
            OdfStyleKind.Default => AddDefault(familyText, style),
            OdfStyleKind.Common => _common.TryAdd((familyText, name), style),
            _ => _automatic[(int)source].TryAdd((familyText, name), style),
        };
        if (!added)
        {
            string key = "duplicate-style:" + kind.ToString() + ":" + source.ToString() + ":" + familyText + ":" + name;
            _scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: key);
        }
    }

    private bool AddDefault(string familyName, OdfStyle style)
    {
        if (!_defaults.TryAdd(familyName, style))
        {
            return false;
        }

        _defaultList.Add(style);
        return true;
    }

    private void ReadOther(XmlReader reader, OdfStyleSource source, OdfStyleKind kind)
    {
        (OdfPreservationCapture? capture, ModelNode? target) = _preservation[(int)source];
        if (OdfPreservationCapture.IsForeign(reader.NamespaceURI) && capture is not null && target is not null)
        {
            capture.CaptureElement(reader, target, PreservedAnchor.PartLevel);
            return;
        }

        DiagnosticLocation? location = Locate(reader, source);
        var element = OdfStyleElement.Read(reader, _scope);
        string? name = NameOfResource(element);
        var resource = new OdfStyleResource(element, name, kind, source, _resources.Count, location);
        _resources.Add(resource);
        if (name is null || element.Namespace == OdfNamespace.Unknown)
        {
            return;
        }

        // The lookup by name alone keeps the first of the elements of a namespace that share a name (a date style and a time style of one name);
        // the lookup that also gives the element name finds each of them.
        bool added;
        if (kind == OdfStyleKind.Automatic)
        {
            added = _automaticResources[(int)source].TryAdd((element.NamespaceUri, element.LocalName, name), resource);
            _ = _automaticResourcesByName[(int)source].TryAdd((element.NamespaceUri, name), resource);
        }
        else
        {
            added = _commonResources.TryAdd((element.NamespaceUri, element.LocalName, name), resource);
            _ = _commonResourcesByName.TryAdd((element.NamespaceUri, name), resource);
        }

        if (!added)
        {
            string key = "duplicate-resource:" + kind.ToString() + ":" + source.ToString() + ":" + element.LocalName + ":" + name;
            _scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: key);
        }
    }
}
