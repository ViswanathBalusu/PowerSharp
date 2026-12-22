// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>The kinds of content that a <c>p:graphicFrame</c> can hold, as far as its <c>a:graphicData@uri</c> names one (spec 09 section 3.3).</summary>
internal enum GraphicDataKind
{
    /// <summary>A table (<c>…/drawingml/2006/table</c>), owned by chapter 13.</summary>
    Table,

    /// <summary>A chart of the DrawingML chart namespace (<c>…/drawingml/2006/chart</c>), owned by chapter 16.</summary>
    Chart,

    /// <summary>An extended chart (<c>http://schemas.microsoft.com/office/drawing/2014/chartex</c>), owned by chapter 16.</summary>
    ChartEx,

    /// <summary>A SmartArt diagram (<c>…/drawingml/2006/diagram</c>), owned by chapter 18.</summary>
    SmartArt,

    /// <summary>An OLE object (<c>…/presentationml/2006/ole</c>), owned by chapter 15.</summary>
    Ole,

    /// <summary>A legacy drawing (<c>…/drawingml/2006/compatibility</c>), owned by chapter 15; only one whose <c>com:legacyDrawing</c> refers to a VML diagram is a legacy diagram frame.</summary>
    LegacyDiagram,

    /// <summary>A slide zoom (<c>http://schemas.microsoft.com/office/powerpoint/2016/slidezoom</c>), owned by chapter 15.</summary>
    SlideZoom,

    /// <summary>A section zoom (<c>http://schemas.microsoft.com/office/powerpoint/2016/sectionzoom</c>), owned by chapter 15.</summary>
    SectionZoom,

    /// <summary>A summary zoom (<c>http://schemas.microsoft.com/office/powerpoint/2016/summaryzoom</c>), owned by chapter 15.</summary>
    SummaryZoom,

    /// <summary>A 3D model (<c>http://schemas.microsoft.com/office/drawing/2017/model3d</c>), owned by chapter 15.</summary>
    Model3D,
}

/// <summary>
/// Reads the <c>a:graphicData</c> element of a graphic frame for one kind of content (spec 09 section 3.3, SR-SHP-006), or declines it.
/// </summary>
/// <param name="services">The services of the shape-tree read: the context, the recorder and the preserver of the part.</param>
/// <param name="reader">The reader of the part, on the start tag of <c>a:graphicData</c>.</param>
/// <param name="staging">
/// The frame that the dispatcher created for the element: its non-visual properties, its transform and its other children before
/// <c>a:graphic</c> were read into it already, because the URI that selects the kind follows them in the file (spec gap, see
/// <see cref="ShapeTreeReader"/>). A handler that models its content as a subclass of <see cref="GraphicFrame"/> creates that
/// subclass and takes the state of <paramref name="staging"/> over; a handler whose content is not modeled may
/// return <paramref name="staging"/> itself after <see cref="UnknownGraphicFrame.SetContent"/>.
/// </param>
/// <param name="uri">The <c>uri</c> attribute as written.</param>
/// <returns>
/// The frame, with the reader on the end of <c>a:graphicData</c>; or <see langword="null"/> to decline, which the handler may do only
/// before it reads anything, and which makes the dispatcher preserve the element verbatim as <see cref="UnknownGraphicFrame"/>.
/// </returns>
internal delegate GraphicFrame? GraphicDataHandler(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri);

/// <summary>
/// The table of <c>a:graphicData@uri</c> values of spec 09 section 3.3 and the handlers that read each kind of content
/// (SR-SHP-002, SR-SHP-006). The URI part is fixed: it decides which chapter owns a graphic frame. The handlers are registered by the
/// chapters that own the kinds (13, 15, 16, 18); a kind without a handler, like every URI the table does not list, is read as an
/// <see cref="UnknownGraphicFrame"/> that keeps <c>a:graphicData</c> verbatim (FR-SHP-005, SR-SHP-009).
/// </summary>
/// <remarks>
/// A URI in a Strict package (<c>http://purl.oclc.org/ooxml/…</c>) is looked up as its Transitional form, as the names of the elements
/// are; the frame keeps the URI as written. The lookup is ordinal. A table belongs to one load and is not thread-safe while handlers
/// are registered.
/// </remarks>
internal sealed class GraphicDataUriTable
{
    /// <summary>The URI of a table (<see cref="GraphicDataKind.Table"/>).</summary>
    public const string TableUri = "http://schemas.openxmlformats.org/drawingml/2006/table";

    /// <summary>The URI of a chart (<see cref="GraphicDataKind.Chart"/>).</summary>
    public const string ChartUri = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    /// <summary>The URI of an extended chart (<see cref="GraphicDataKind.ChartEx"/>).</summary>
    public const string ChartExUri = "http://schemas.microsoft.com/office/drawing/2014/chartex";

    /// <summary>The URI of a SmartArt diagram (<see cref="GraphicDataKind.SmartArt"/>).</summary>
    public const string SmartArtUri = "http://schemas.openxmlformats.org/drawingml/2006/diagram";

    /// <summary>The URI of an OLE object (<see cref="GraphicDataKind.Ole"/>).</summary>
    public const string OleUri = "http://schemas.openxmlformats.org/presentationml/2006/ole";

    /// <summary>The URI of a legacy drawing (<see cref="GraphicDataKind.LegacyDiagram"/>).</summary>
    public const string LegacyDiagramUri = "http://schemas.openxmlformats.org/drawingml/2006/compatibility";

    /// <summary>The URI of a slide zoom (<see cref="GraphicDataKind.SlideZoom"/>).</summary>
    public const string SlideZoomUri = "http://schemas.microsoft.com/office/powerpoint/2016/slidezoom";

    /// <summary>The URI of a section zoom (<see cref="GraphicDataKind.SectionZoom"/>).</summary>
    public const string SectionZoomUri = "http://schemas.microsoft.com/office/powerpoint/2016/sectionzoom";

    /// <summary>The URI of a summary zoom (<see cref="GraphicDataKind.SummaryZoom"/>).</summary>
    public const string SummaryZoomUri = "http://schemas.microsoft.com/office/powerpoint/2016/summaryzoom";

    /// <summary>The URI of a 3D model (<see cref="GraphicDataKind.Model3D"/>).</summary>
    public const string Model3DUri = "http://schemas.microsoft.com/office/drawing/2017/model3d";

    private const string StrictOleUri = "http://purl.oclc.org/ooxml/officeDocument/oleObject";
    private const string StrictDrawingPrefix = "http://purl.oclc.org/ooxml/drawingml/";
    private const string StrictPresentationPrefix = "http://purl.oclc.org/ooxml/presentationml/";
    private const string TransitionalDrawingPrefix = "http://schemas.openxmlformats.org/drawingml/2006/";
    private const string TransitionalPresentationPrefix = "http://schemas.openxmlformats.org/presentationml/2006/";

    private readonly Dictionary<GraphicDataKind, GraphicDataHandler> _handlers = [];

    // The compatibility vocabulary exists in Transitional only, so it has no Strict form. The one of an OLE object does not follow the rule: PowerPoint
    // 16.0 writes the officeDocument URI in a Strict package and refuses to open one that has the presentationml URI.
    internal static string ToStrictUri(string uri)
    {
        if (string.Equals(uri, LegacyDiagramUri, StringComparison.Ordinal))
        {
            return uri;
        }

        if (string.Equals(uri, OleUri, StringComparison.Ordinal))
        {
            return StrictOleUri;
        }

        if (uri.StartsWith(TransitionalDrawingPrefix, StringComparison.Ordinal))
        {
            return string.Concat(StrictDrawingPrefix, uri.AsSpan(TransitionalDrawingPrefix.Length));
        }

        return uri.StartsWith(TransitionalPresentationPrefix, StringComparison.Ordinal)
            ? string.Concat(StrictPresentationPrefix, uri.AsSpan(TransitionalPresentationPrefix.Length))
            : OoxmlNamespaces.ToStrict(uri);
    }

    // The Strict form of a graphic-data URI drops the year segment of the Transitional one (.../drawingml/table for .../drawingml/2006/table); a
    // namespace of the shared table maps as it is.
    internal static string ToTransitionalUri(string uri)
    {
        if (string.Equals(uri, StrictOleUri, StringComparison.Ordinal))
        {
            return OleUri;
        }

        if (uri.StartsWith(StrictDrawingPrefix, StringComparison.Ordinal))
        {
            return string.Concat(TransitionalDrawingPrefix, uri.AsSpan(StrictDrawingPrefix.Length));
        }

        if (uri.StartsWith(StrictPresentationPrefix, StringComparison.Ordinal))
        {
            return string.Concat(TransitionalPresentationPrefix, uri.AsSpan(StrictPresentationPrefix.Length));
        }

        return OoxmlNamespaces.ToTransitional(uri);
    }

    /// <summary>Gets the kind that a URI names.</summary>
    /// <param name="uri">The <c>a:graphicData@uri</c>, Transitional or Strict.</param>
    /// <param name="kind">The kind, or <c>default</c> when the URI is not one of spec 09 section 3.3.</param>
    /// <returns><see langword="true"/> when the URI names a kind.</returns>
    public static bool TryGetKind(string? uri, out GraphicDataKind kind)
    {
        kind = default;
        if (string.IsNullOrEmpty(uri))
        {
            return false;
        }

        string normalized = ToTransitionalUri(uri);
        switch (normalized)
        {
            case TableUri:
                kind = GraphicDataKind.Table;
                return true;
            case ChartUri:
                kind = GraphicDataKind.Chart;
                return true;
            case ChartExUri:
                kind = GraphicDataKind.ChartEx;
                return true;
            case SmartArtUri:
                kind = GraphicDataKind.SmartArt;
                return true;
            case OleUri:
                kind = GraphicDataKind.Ole;
                return true;
            case LegacyDiagramUri:
                kind = GraphicDataKind.LegacyDiagram;
                return true;
            case SlideZoomUri:
                kind = GraphicDataKind.SlideZoom;
                return true;
            case SectionZoomUri:
                kind = GraphicDataKind.SectionZoom;
                return true;
            case SummaryZoomUri:
                kind = GraphicDataKind.SummaryZoom;
                return true;
            case Model3DUri:
                kind = GraphicDataKind.Model3D;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Gets the URI that the writer gives to a kind (Transitional).</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The URI.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="GraphicDataKind"/>.</exception>
    public static string GetUri(GraphicDataKind kind)
    {
        return kind switch
        {
            GraphicDataKind.Table => TableUri,
            GraphicDataKind.Chart => ChartUri,
            GraphicDataKind.ChartEx => ChartExUri,
            GraphicDataKind.SmartArt => SmartArtUri,
            GraphicDataKind.Ole => OleUri,
            GraphicDataKind.LegacyDiagram => LegacyDiagramUri,
            GraphicDataKind.SlideZoom => SlideZoomUri,
            GraphicDataKind.SectionZoom => SectionZoomUri,
            GraphicDataKind.SummaryZoom => SummaryZoomUri,
            GraphicDataKind.Model3D => Model3DUri,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a graphic data kind."),
        };
    }

    /// <summary>Registers the handler of a kind; the chapter that owns the kind calls it once.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>This table, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="GraphicDataKind"/>.</exception>
    /// <exception cref="InvalidOperationException">A handler is registered for the kind already.</exception>
    public GraphicDataUriTable Register(GraphicDataKind kind, GraphicDataHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _ = GetUri(kind);
        if (!_handlers.TryAdd(kind, handler))
        {
            throw new InvalidOperationException("A handler for " + kind + " is registered already.");
        }

        return this;
    }

    /// <summary>Gets the handler for a URI.</summary>
    /// <param name="uri">The <c>a:graphicData@uri</c> as written.</param>
    /// <param name="handler">The handler, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the URI names a kind that has a handler; every other URI is preserved as an unknown graphic frame.</returns>
    public bool TryGetHandler(string? uri, [NotNullWhen(true)] out GraphicDataHandler? handler)
    {
        if (TryGetKind(uri, out GraphicDataKind kind) && _handlers.TryGetValue(kind, out handler))
        {
            return true;
        }

        handler = null;
        return false;
    }
}
