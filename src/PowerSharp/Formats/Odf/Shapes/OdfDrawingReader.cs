// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>Reads the drawing elements of a page or a master page into detached shapes (spec 23 section 4.6).</summary>
internal sealed class OdfDrawingReader
{
    private readonly OdfReadContext _document;
    private readonly List<OdfGluePoint> _gluePoints = [];

    /// <summary>Initializes the reader.</summary>
    /// <param name="document">The context of the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public OdfDrawingReader(OdfReadContext document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
    }

    /// <summary>Gets the reader of connectors, which holds those whose ends are not attached yet.</summary>
    public ConnectorReader Connectors { get; } = new();

    /// <summary>Gets the reader of links and actions, which holds the links to pages that are not read yet.</summary>
    public ShapeActionReader Actions { get; } = new();

    /// <summary>Gets the context of the document.</summary>
    public OdfReadContext Document => _document;

    /// <summary>Reads a drawing element.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element when the method returns <see langword="true"/>.</param>
    /// <param name="page">The page.</param>
    /// <param name="items">Receives the shapes.</param>
    /// <returns><see langword="false"/> for an element that is not a drawing element this reader maps; the reader is not moved.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public bool TryRead(XmlReader reader, OdfPageContext page, List<OdfDrawingItem> items)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(items);
        _document.Scope.Cancellation.ThrowIfCancellationRequested();
        object frame = _document.Losses.Enter();
        try
        {
            if (!TryReadElement(reader, page, items))
            {
                return false;
            }
        }
        finally
        {
            _document.Losses.Leave(frame);
        }

        // The images in the text of the shape are shapes in front of it.
        items.AddRange(page.Floating);
        page.Floating.Clear();
        return true;
    }

    private bool TryReadElement(XmlReader reader, OdfPageContext page, List<OdfDrawingItem> items)
    {
        if (OdfNamespaces.IsElement(reader, OdfNamespace.Dr3d, "scene"))
        {
            items.Add(FrameReader.ReadPreserved(reader, page, DiagnosticDescriptors.ThreeDScenePreserved));
            return true;
        }

        if (OdfNamespaces.Identify(reader.NamespaceURI) != OdfNamespace.Draw)
        {
            return false;
        }

        switch (reader.LocalName)
        {
            case "frame":
                items.Add(FrameReader.Read(reader, page, this));
                return true;
            case "g":
                GroupReader.Read(reader, page, this, items);
                return true;
            case "a":
                Actions.ReadLink(reader, page, this, items);
                return true;
            case "connector":
                items.Add(Connectors.Read(reader, page, this));
                return true;
            case "caption":
                items.Add(CaptionReader.Read(reader, page, this));
                return true;
            case "measure":
                items.Add(MeasureConverter.Read(reader, page));
                return true;
            case "control":
                items.Add(FrameReader.ReadPreserved(reader, page, DiagnosticDescriptors.ControlAppletOrFloatingFramePreserved));
                return true;
            case "page-thumbnail":
                items.Add(ReadThumbnail(reader, page));
                return true;
            case "custom-shape":
                items.Add(CustomShapeReader.Read(reader, page, this));
                return true;
            case { } name when BasicShapeReader.Reads(name):
                items.Add(BasicShapeReader.Read(reader, page, this));
                return true;
            default:
                return false;
        }
    }

    /// <summary>Reads the children of a shape: its text, title and description, glue points and event listeners. What nothing maps is preserved with it.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="attributes">The attributes of the element.</param>
    /// <param name="page">The page.</param>
    /// <param name="special">Reads a child first and tells whether it did, or <see langword="null"/>.</param>
    /// <param name="complete">Completes the geometry after the children, and gives the places of the glue points that it has besides the edges, or <see langword="null"/>.</param>
    public void ReadChildren(XmlReader reader, Shape shape, OdfShapeAttributes attributes, OdfPageContext page, Func<XmlReader, bool>? special = null, Func<List<(double X, double Y)>?>? complete = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        OdfTextBodyBuilder? body = null;
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (special is not null && special(child))
            {
                return;
            }

            if (shape is ITextBodyOwner && OdfTextReader.IsTextContent(child))
            {
                body ??= BeginText(attributes, page, this);
                _ = body.TryReadChild(child);
                return;
            }

            ReadChild(child, shape, page);
        });
        if (body is not null)
        {
            TextBody text = body.Complete();
            ShapeFormatMapper.ApplyText(text, shape, attributes, page);
            ((ITextBodyOwner)shape).SetTextBody(text);
        }

        if (complete?.Invoke() is { } places)
        {
            AddGluePlaces(shape, places, page);
        }

        CompleteGluePoints(shape, page);
    }

    // The glue points of an enhanced geometry are counted after the four edges, and its connection sites are in the same order.
    private static void AddGluePlaces(Shape shape, List<(double X, double Y)> places, OdfPageContext page)
    {
        Size2D size = shape.DeclaredTransform?.Extent ?? default;
        for (int i = 0; i < places.Count; i++)
        {
            int number = GluePointMap.DefaultCount + i;
            int? site = shape.DeclaredGeometry is CustomGeometry custom
                ? (number < custom.ConnectionSites.Count ? number : null)
                : GluePointMap.FindNearest(shape.CurrentGeometry, size.Width, size.Height, places[i].X, places[i].Y);
            if (site is { } found)
            {
                page.AddGluePoint(shape, number, found);
            }
        }
    }

    /// <summary>Reads a child of a shape that is not its text.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="page">The page.</param>
    public void ReadChild(XmlReader reader, Shape shape, OdfPageContext page)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(page);
        if (ShapeCommonReader.TryReadChild(reader, shape))
        {
            return;
        }

        if (OdfNamespaces.IsElement(reader, OdfNamespace.Office, "event-listeners"))
        {
            Actions.ReadListeners(reader, shape, page);
            return;
        }

        if (shape is not GroupShape && OdfNamespaces.IsElement(reader, OdfNamespace.Draw, "glue-point") && OdfGluePoint.TryRead(reader, page.Part, shape.DeclaredTransform?.Extent ?? default, out OdfGluePoint point))
        {
            _gluePoints.Add(point);
            if (shape.DeclaredGeometry is CustomGeometry)
            {
                reader.Skip();
                return;
            }
        }
        else if (OdfTextReader.IsTextContent(reader))
        {
            // Producers write an empty paragraph into every line and connector, which have no text in the model.
            if (reader.IsEmptyElement)
            {
                reader.Skip();
                return;
            }

            page.Part.Document.Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, page.Part.Locate(reader), deduplicationKey: "odf.line.text");
        }

        page.Part.Capture.CaptureElement(reader, shape, PreservedAnchor.PartLevel);
    }

    /// <summary>Gives the glue points read since the last call to a shape: as sites of its custom geometry, or as the nearest sites of a preset.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="page">The page.</param>
    public void CompleteGluePoints(Shape shape, OdfPageContext page)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(page);
        if (_gluePoints.Count == 0)
        {
            return;
        }

        if (shape.DeclaredGeometry is CustomGeometry custom)
        {
            int site = custom.ConnectionSites.Count;
            shape.DeclaredGeometry = OdfGluePoint.AddSites(custom, _gluePoints);
            foreach (OdfGluePoint point in _gluePoints)
            {
                page.AddGluePoint(shape, point.Id, site++);
            }
        }
        else
        {
            Size2D size = shape.DeclaredTransform?.Extent ?? default;
            foreach (OdfGluePoint point in _gluePoints)
            {
                if (GluePointMap.FindNearest(shape.CurrentGeometry, size.Width, size.Height, point.X, point.Y) is { } nearest)
                {
                    page.AddGluePoint(shape, point.Id, nearest);
                }
            }
        }

        _gluePoints.Clear();
    }

    /// <summary>Applies the formatting of the styles of an element to a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="attributes">The attributes of the element.</param>
    /// <param name="page">The page.</param>
    internal static void Format(Shape shape, OdfShapeAttributes attributes, OdfPageContext page)
    {
        ShapeActionReader.ApplyLocks(shape, attributes, page.Part);
        ShapeFormatMapper.Apply(shape, attributes, page);
    }

    /// <summary>Starts the text body of a shape with the formatting its placeholder inherits.</summary>
    /// <param name="attributes">The attributes of the shape.</param>
    /// <param name="page">The page.</param>
    /// <param name="drawing">The reader of drawing elements, for the images in the text.</param>
    /// <returns>The builder.</returns>
    internal static OdfTextBodyBuilder BeginText(OdfShapeAttributes attributes, OdfPageContext page, OdfDrawingReader drawing)
    {
        page.Part.InlineImages.Begin(page, drawing);
        // The notes master and the handout master have a style for the notes text only: their other items inherit what a free shape does.
        if (attributes.Placeholder is { } placeholder && !(page.IsNotes && page.IsMaster && placeholder.Type != PlaceholderType.Body))
        {
            // The master declares what its outline styles say, so a placeholder of the master itself starts from them too.
            return page.Part.BeginText(
                attributes.Styles,
                OutlineStyleMapper.StylesOf(page.MasterPage.Name, placeholder.Class),
                PlaceholderReader.InheritedLevels(placeholder.Class, page.MasterPage));
        }

        return page.Part.BeginText(attributes.Styles, null, null);
    }

    /// <summary>Makes the item of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="attributes">The attributes of the element.</param>
    /// <returns>The item.</returns>
    internal static OdfDrawingItem CreateItem(Shape shape, OdfShapeAttributes attributes)
    {
        return new OdfDrawingItem(shape)
        {
            Placeholder = attributes.Placeholder,
            ZIndex = attributes.ZIndex,
            IsLayoutShape = attributes.IsLayoutShape,
            Marker = attributes.Marker,
            Order = attributes.Order,
        };
    }

    // The slide image of a notes page or a handout (FR-ODP-127).
    private OdfDrawingItem ReadThumbnail(XmlReader reader, OdfPageContext page)
    {
        OdfShapeAttributes attributes = ShapeCommonReader.Read(reader, page);
        var shape = new AutoShape();
        ShapeCommonReader.Apply(reader, shape, attributes, page, r => page.IsNotes && r.LocalName == "page-number" && OdfNamespaces.Identify(r.NamespaceURI) == OdfNamespace.Draw);
        shape.Placeholder = new Placeholder(PlaceholderType.SlideImage);
        ReadChildren(reader, shape, attributes, page);
        return CreateItem(shape, attributes);
    }
}
