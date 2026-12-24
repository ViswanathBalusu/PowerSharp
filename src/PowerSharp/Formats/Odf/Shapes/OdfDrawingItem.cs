// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>What a drawing element with a <c>presentation:class</c> says about the placeholder it is (FR-ODP-087).</summary>
/// <param name="Class">The class.</param>
/// <param name="Type">The placeholder type of table 5.2; a title is a centered title only once its layout is known.</param>
/// <param name="Bounds">The box of the element, or <see langword="null"/> when it has no valid one.</param>
/// <param name="UserTransformed">Whether the user moved or sized the element, so that its box is its own.</param>
/// <param name="IsEmpty">Whether the element is an empty placeholder (<c>presentation:placeholder</c>).</param>
/// <param name="Styles">The style names of the element.</param>
/// <param name="Location">Where the element is, or <see langword="null"/>.</param>
internal sealed record OdfPlaceholderFrame(
    string Class,
    PlaceholderType Type,
    Rect2D? Bounds,
    bool UserTransformed,
    bool IsEmpty,
    OdfShapeStyleRefs Styles,
    DiagnosticLocation? Location);

/// <summary>A shape read from a page or a master page, detached, with what decides where it goes.</summary>
internal sealed class OdfDrawingItem
{
    /// <summary>Initializes an item.</summary>
    /// <param name="shape">The detached shape.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public OdfDrawingItem(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        Shape = shape;
    }

    /// <summary>Gets the shape.</summary>
    public Shape Shape { get; }

    /// <summary>Gets or sets what the element says about the placeholder it is, or <see langword="null"/> for an ordinary shape.</summary>
    public OdfPlaceholderFrame? Placeholder { get; set; }

    /// <summary>Gets or sets the <c>draw:z-index</c>, or <see langword="null"/> when the document order applies.</summary>
    public int? ZIndex { get; set; }

    /// <summary>Gets or sets a value indicating whether a master page marks the shape as one of its layout (<c>ps:layout-shape</c>, FR-ODP-089).</summary>
    public bool IsLayoutShape { get; set; }

    /// <summary>Gets the placeholder of the model that PowerSharp wrote the element for (<c>ps:placeholder</c>, FR-ODP-089), or <see langword="null"/>.</summary>
    public Placeholder? Marker { get; init; }

    /// <summary>Gets the place of the shape among those of its master or layout (<c>ps:order</c>, FR-ODP-089), or <see langword="null"/>.</summary>
    public int? Order { get; init; }

    /// <summary>Puts items in paint order: by <c>draw:z-index</c> when every item has one that is its own, otherwise in document order (FR-ODP-110).</summary>
    /// <param name="items">The items, in document order; the list is sorted in place.</param>
    public static void SortByZIndex(List<OdfDrawingItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var seen = new HashSet<int>();
        foreach (OdfDrawingItem item in items)
        {
            if (item.ZIndex is not { } index || !seen.Add(index))
            {
                return;
            }
        }

        items.Sort(static (left, right) => left.ZIndex!.Value.CompareTo(right.ZIndex!.Value));
    }
}

/// <summary>What the readers of drawing elements know about the page they are on.</summary>
internal sealed class OdfPageContext
{
    private readonly Dictionary<(Shape Shape, int Id), int> _gluePoints = [];
    private long _shapes;

    /// <summary>Initializes the context.</summary>
    /// <param name="part">The part that holds the page.</param>
    /// <param name="masterPage">The master page whose outline styles the placeholders inherit, or the master page itself.</param>
    /// <param name="isMaster">Whether the page is a master page.</param>
    /// <param name="layers">The layers of the document.</param>
    /// <param name="extras">The node that keeps what belongs to the page and to no shape.</param>
    /// <exception cref="ArgumentNullException">A reference is <see langword="null"/>.</exception>
    public OdfPageContext(OdfPartContext part, OdfMasterPage masterPage, bool isMaster, LayerMapper layers, ModelNode extras)
    {
        ArgumentNullException.ThrowIfNull(extras);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(masterPage);
        ArgumentNullException.ThrowIfNull(layers);
        Part = part;
        MasterPage = masterPage;
        IsMaster = isMaster;
        Layers = layers;
        Extras = extras;
    }

    /// <summary>Gets the node that keeps what belongs to the page and to no shape.</summary>
    public ModelNode Extras { get; }

    /// <summary>Gets or sets how many groups are around the element that is read.</summary>
    public int GroupDepth { get; set; }

    /// <summary>Gets the shapes that came out of the text of the shape being read; they follow it on the page.</summary>
    public List<OdfDrawingItem> Floating { get; } = [];

    /// <summary>Records which connection site a glue point of a shape became.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="id">The number of the glue point.</param>
    /// <param name="site">The site.</param>
    public void AddGluePoint(Shape shape, int id, int site)
    {
        _ = _gluePoints.TryAdd((shape, id), site);
    }

    /// <summary>Finds the connection site of a glue point.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="id">The number of the glue point.</param>
    /// <param name="site">The site.</param>
    /// <returns><see langword="true"/> when the shape has the glue point.</returns>
    public bool TryFindGluePoint(Shape shape, int id, out int site)
    {
        return _gluePoints.TryGetValue((shape, id), out site);
    }

    /// <summary>Gets the part.</summary>
    public OdfPartContext Part { get; }

    /// <summary>Gets the master page.</summary>
    public OdfMasterPage MasterPage { get; }

    /// <summary>Gets a value indicating whether the page is a master page.</summary>
    public bool IsMaster { get; }

    /// <summary>Gets a value indicating whether the page is a notes page, the notes master or the handout master.</summary>
    public bool IsNotes { get; init; }

    /// <summary>Gets the layers of the document.</summary>
    public LayerMapper Layers { get; }

    /// <summary>Counts a shape of the page against the limits and registers its identifiers.</summary>
    /// <param name="reader">The reader, on the start tag of the element.</param>
    /// <param name="shape">The shape.</param>
    /// <exception cref="ResourceLimitExceededException">The page has more shapes than <see cref="ResourceLimits.MaxShapesPerSlide"/> (PS0511).</exception>
    public void RegisterShape(XmlReader reader, Shape shape)
    {
        CountShape(Part.Locate(reader));
        Part.Document.Losses.SetElement(shape);
        _ = Part.ShapeIds.RegisterAttributes(reader, shape, Part.PartName);
    }

    /// <summary>Counts a shape of the page against the limits and registers identifiers that were read before the shape was known.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="xmlId">The <c>xml:id</c>, or <see langword="null"/>.</param>
    /// <param name="drawId">The <c>draw:id</c>, or <see langword="null"/>.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException">The page has more shapes than <see cref="ResourceLimits.MaxShapesPerSlide"/> (PS0511).</exception>
    public void RegisterShape(Shape shape, string? xmlId, string? drawId, DiagnosticLocation? location)
    {
        CountShape(location);
        Part.Document.Losses.SetElement(shape);
        if (!string.IsNullOrWhiteSpace(xmlId))
        {
            _ = Part.ShapeIds.Register(OdfIdKind.XmlId, xmlId, shape, location);
        }

        if (!string.IsNullOrWhiteSpace(drawId))
        {
            _ = Part.ShapeIds.Register(OdfIdKind.DrawId, drawId, shape, location);
        }
    }

    private void CountShape(DiagnosticLocation? location)
    {
        Part.Scope.Cancellation.ThrowIfCancellationRequested();
        _shapes++;
        long limit = Part.Scope.Limits.MaxShapesPerSlide;
        if (_shapes > limit)
        {
            Part.Scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxShapesPerSlide, limit, _shapes, location);
        }
    }
}
