// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// A loaded SVG document: the element tree of an SVG file or SVGZ file, read safely from bytes (spec 14 section 4.21, FR-IMG-500,
/// FR-IMG-501, FR-IMG-523, FR-IMG-525). Interpretation into a display list builds on the tree and is added by later tasks.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Load"/> parses with <c>XmlReader</c> with DTD processing on, so that the internal entities of Illustrator and Inkscape
/// files expand, and with no resolver, so that nothing external is ever fetched; the characters that entities may produce and the size of
/// the document are limited, and a gzip-compressed document (SVGZ) is inflated under the limits of chapter 05.
/// </para>
/// <para>
/// The tree has the elements of the SVG namespace only, recognized by local name; a root <c>svg</c> without a namespace is accepted
/// (PS1410) and its descendants without a namespace count as SVG. Elements of other namespaces are skipped with their subtrees; scripts,
/// event attributes, animation, <c>foreignObject</c> (PS1410), <c>cursor</c>, <c>view</c> and SVG fonts are dropped. An element's
/// <c>href</c> is the SVG 2 attribute when the element has one and the <c>xlink:href</c> value otherwise. The first element with a given
/// <c>id</c> owns it. A document is immutable once loaded and safe to read from several threads (NFR-IMG-012).
/// </para>
/// <para>
/// A document that is damaged after its root element began (a truncated file, an XML error) keeps the elements read so far and reports
/// PS1402; one without a usable root element fails with <see cref="ImageDecodeException"/>, so that the caller can fall back to the raster
/// image of the reference (RR-IMG-013).
/// </para>
/// </remarks>
public sealed class SvgDocument
{
    private readonly Dictionary<string, SvgElement> _ids;

    internal SvgDocument(SvgElement root, Dictionary<string, SvgElement> ids, int elementCount, bool wasCompressed, bool hadSvgNamespace, bool isPartial)
    {
        Root = root;
        _ids = ids;
        ElementCount = elementCount;
        WasCompressed = wasCompressed;
        HadSvgNamespace = hadSvgNamespace;
        IsPartial = isPartial;
    }

    /// <summary>Gets the root <c>svg</c> element.</summary>
    internal SvgElement Root { get; }

    /// <summary>Gets the number of elements in the tree, the root included.</summary>
    internal int ElementCount { get; }

    /// <summary>Gets a value that tells whether the document came gzip-compressed (SVGZ).</summary>
    internal bool WasCompressed { get; }

    /// <summary>Gets a value that tells whether the root element was in the SVG namespace; <see langword="false"/> for a root accepted without a namespace.</summary>
    internal bool HadSvgNamespace { get; }

    /// <summary>Gets a value that tells whether the tree is cut short: the data was damaged, or a limit dropped part of the document.</summary>
    internal bool IsPartial { get; }

    /// <summary>
    /// Loads an SVG or SVGZ document from its bytes (FR-IMG-500).
    /// </summary>
    /// <param name="data">The bytes of the document: XML in any encoding that the XML declaration or the byte order mark states, or a gzip stream of it.</param>
    /// <param name="options">The options.</param>
    /// <param name="ct">The token that cancels the load; it is looked at every few hundred nodes, so cancellation takes effect within 100 ms (FR-IMG-704).</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ImageDecodeException">The data is empty, is not well-formed XML before the root element ends its start tag, has a root element that is not <c>svg</c>, or is a gzip stream that holds nothing (PS1402).</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The document is larger than <c>MaxXmlPartBytes</c> or inflates beyond the decompression limits, or a limit was exceeded and
    /// <see cref="ImageLimits.Action"/> is <c>Fail</c> (PS1416, PS0511).
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static SvgDocument Load(ReadOnlySpan<byte> data, SvgLoadOptions options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        return SvgLoader.Load(data, options, ct);
    }

    /// <summary>Gets the element that owns an <c>id</c>: the first element in document order with that value (task T14.06.01).</summary>
    /// <param name="id">The identifier, without <c>#</c>.</param>
    /// <returns>The element, or <see langword="null"/> when no element has the identifier.</returns>
    internal SvgElement? GetElementById(string id)
    {
        return _ids.TryGetValue(id, out SvgElement? element) ? element : null;
    }
}
