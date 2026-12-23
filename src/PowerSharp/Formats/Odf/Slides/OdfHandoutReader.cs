// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Slides;

/// <summary>Reads <c>style:handout-master</c> into the handout master (FR-ODP-322).</summary>
/// <remarks>
/// The handout master of the model has no slide images: how many slides a page holds is a print setting there. The thumbnails are therefore preserved with
/// the master, and their number is <see cref="SlidesPerPage"/>, which the settings reader uses when the document prints handouts. The page size is that of
/// the notes, for which the model has one size; the notes master sets it when the document has both.
/// </remarks>
internal sealed class OdfHandoutReader
{
    private readonly OdfDrawingReader _drawing;
    private readonly OdfReadContext _document;
    private readonly LayerMapper _layers;

    /// <summary>Initializes the reader.</summary>
    /// <param name="drawing">The reader of drawing elements.</param>
    /// <param name="layers">The layers of the document.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfHandoutReader(OdfDrawingReader drawing, LayerMapper layers)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(layers);
        _drawing = drawing;
        _document = drawing.Document;
        _layers = layers;
    }

    /// <summary>Gets the number of slides on a handout page: the number of thumbnails, or 0 when the document has no handout master.</summary>
    public int SlidesPerPage { get; private set; }

    /// <summary>Reads the element.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="part">The part that holds it.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void Read(XmlReader reader, OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(part);
        DiagnosticLocation? location = part.Locate(reader);
        var master = new HandoutMaster(_document.Presentation);
        string? layoutName = OdfNamespaces.GetAttribute(reader, OdfNamespace.Style, "page-layout-name");
        if (OdfPageLayouts.ReadSize(_document, OdfPageLayouts.Find(_document, layoutName, location), location, OdfPageLayouts.IsNotesExtent) is { } size)
        {
            _document.Presentation.LoadNotesSize(size);
        }

        string? styleName = OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "style-name");
        _ = part.Names.Record(master, OdfNamespace.Draw, "style-name", styleName);
        _ = part.Names.Record(master, OdfNamespace.Style, "page-layout-name", layoutName);
        _ = part.Names.Record(
            master, OdfNamespace.Presentation, "presentation-page-layout-name", OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "presentation-page-layout-name"));
        _ = part.Capture.CaptureAttributes(reader, master, static r => OdfNamespaces.Identify(r.NamespaceURI) switch
        {
            OdfNamespace.Draw => r.LocalName == "style-name",
            OdfNamespace.Style => r.LocalName == "page-layout-name",
            OdfNamespace.Presentation => r.LocalName == "presentation-page-layout-name",
            _ => false,
        });
        var pageStyle = new DrawingPageStyleReader(part);
        pageStyle.ApplyBackground(master, pageStyle.Resolve(styleName, location), _document.Presentation.NotesSize, location);

        // A handout has no outline styles: its frames inherit nothing.
        var noStyles = new OdfMasterPage { Name = string.Empty, DisplayName = string.Empty };
        var context = new OdfPageContext(part, noStyles, isMaster: true, _layers, master) { IsNotes = true };
        var items = new List<OdfDrawingItem>();
        int thumbnails = 0;
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (OdfNamespaces.IsElement(child, OdfNamespace.Draw, "page-thumbnail"))
            {
                thumbnails++;
                part.Capture.CaptureElement(child, master, PreservedAnchor.PartLevel);
            }
            else if (!_drawing.TryRead(child, context, items))
            {
                part.Capture.CaptureElement(child, master, PreservedAnchor.PartLevel);
            }
        });
        SlidesPerPage = thumbnails;
        OdfDrawingItem.SortByZIndex(items);
        _ = _document.Presentation.SetHandoutMaster(master);
        var seen = new HashSet<PlaceholderType>();
        foreach (OdfDrawingItem item in items)
        {
            if (item.Placeholder is { } frame)
            {
                if (frame.Type is not (PlaceholderType.Body or PlaceholderType.SlideImage) && OdfNotesPlaceholders.TryGetMasterIndex(frame.Type, out _) && seen.Add(frame.Type))
                {
                    item.Shape.Placeholder = new Placeholder(frame.Type, IndexOf(frame.Type));
                }
                else
                {
                    PlaceholderReader.ReportUnmatched(part.Scope, frame.Class, frame.Location);
                    item.Shape.Placeholder = null;
                }
            }

            OdfLayoutSynthesis.Attach(master, item.Shape);
        }
    }

    private static uint? IndexOf(PlaceholderType type)
    {
        return type switch
        {
            PlaceholderType.DateTime => 1,
            PlaceholderType.Footer => 2,
            PlaceholderType.SlideNumber => 3,
            _ => null,
        };
    }
}
