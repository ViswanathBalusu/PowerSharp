// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Scene;

/// <summary>What the parts of an element get: the shape, its place and the state of the page.</summary>
internal sealed class ElementContext
{
    private Matrix3x2? _transform;
    private SizeF _size;
    private ShapeOutline? _outline;
    private EffectiveShapeFormat? _format;
    private LineProperties? _line;
    private Matrix3x2? _projection;
    private bool _hasProjection;

    internal ElementContext(PageBuildState page, Shape shape)
    {
        Page = page;
        Shape = shape;

        // A shape of a damaged file can be without a ref of its own; its content then belongs to the page.
        Ref = ElementRef.TryOf(shape, out ElementRef? reference) ? reference.ToString() : page.PageElement;
    }

    /// <summary>A shape with a look for a moment of a transition.</summary>
    internal ElementContext(PageBuildState page, Shape shape, ElementLook? look)
        : this(page, shape)
    {
        Look = look;
        if (look is not null)
        {
            _transform = look.Transform;
            _size = look.Size;
        }
    }

    /// <summary>A shape that is drawn for a part of another element, for example a shape of a SmartArt drawing: it has a given place.</summary>
    /// <param name="page">The page.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="elementRef">The ref of what it is drawn for.</param>
    /// <param name="transform">The matrix from its box to the page.</param>
    /// <param name="size">The size of the box in points.</param>
    /// <param name="hasOwnCamera">Whether the camera of its own formatting looks at it.</param>
    internal ElementContext(PageBuildState page, Shape shape, string elementRef, Matrix3x2 transform, SizeF size, bool hasOwnCamera = false)
    {
        Page = page;
        Shape = shape;
        Ref = elementRef;
        _transform = transform;
        _size = size;

        // A drawing is laid out as a whole, so a shape of it is mostly not seen by a camera of its own.
        _hasProjection = !hasOwnCamera;
    }

    /// <summary>A shape on a chart, which has a ref of its own and a place that the chart gives.</summary>
    internal ElementContext(PageBuildState page, Shape shape, Matrix3x2 transform, SizeF size)
        : this(page, shape)
    {
        _transform = transform;
        _size = size;
    }

    /// <summary>A shape of a diagram that stands in the scene of the diagram.</summary>
    internal ElementContext(PageBuildState page, Shape shape, string elementRef, Matrix3x2 transform, SizeF size, DiagramScene diagram, Length? z)
        : this(page, shape, elementRef, transform, size)
    {
        Diagram = diagram;
        _projection = diagram.GetProjection(z);
    }

    internal PageBuildState Page { get; }

    internal DisplayListBuilder Builder => Page.Builder;

    /// <summary>Gets the shape. A shape of the layout or master is itself, not the slide, the source of its inherited values.</summary>
    internal Shape Shape { get; }

    /// <summary>Gets the look that the shape has in place of its own, or <see langword="null"/>.</summary>
    internal ElementLook? Look { get; }

    /// <summary>Gets the scene in which the shape stands with the others of its diagram, or <see langword="null"/>.</summary>
    internal DiagramScene? Diagram { get; }

    /// <summary>Gets or sets the picture that a picture frame shows in place of its own for a time in a video, or <see langword="null"/>.</summary>
    internal PictureFill? Picture { get => field ?? Look?.Picture; set; }

    /// <summary>Gets or sets a value indicating whether an equation of the text could not be drawn by its renderer.</summary>
    internal bool HasMissingEquation { get; set; }

    /// <summary>Gets or sets a value indicating whether the text is in a picture that is drawn already, so that its glyph runs only keep it searchable.</summary>
    internal bool IsTextInvisible { get; set; }

    /// <summary>Gets the canonical ref of the shape.</summary>
    internal string Ref { get; }

    /// <summary>Gets or sets what the parts of the element do for the structure of the page; the structure tagger sets it.</summary>
    internal ElementStructure Structure { get; set; }

    /// <summary>Gets the place of the first structure element of the shape in the reading order, or <see langword="null"/> for the drawing order.</summary>
    internal int? ReadingIndex => Page.ReadingOrder.Find(Shape);

    /// <summary>Gets the text that the shape shows: its own, or the prompt text of an empty placeholder (FR-SCN-044).</summary>
    internal TextBody? TextBody => PlaceholderFilter.GetShownText(Shape, Page);

    /// <summary>Gets the fill, line and effects after inheritance, with the styles of the page that is drawn. Their colors are resolved with <see cref="PageBuildState.Colors"/>.</summary>
    internal EffectiveShapeFormat Format => _format ??= GetFormat();

    /// <summary>Gets the line of <see cref="Format"/>; every property but the sketch has a value, and the join is the one that is drawn.</summary>
    internal LineProperties Line => _line ??= GetLine(Shape, Format.Line);

    /// <summary>Gets the matrix, in points, from the local box of the shape to the current space.</summary>
    internal Matrix3x2 Transform
    {
        get
        {
            _transform ??= Page.Components.Transforms.GetShapeTransform(Shape, out _size);
            return _transform.Value;
        }
    }

    /// <summary>Gets the size of the local box in points; its corner is the origin.</summary>
    internal SizeF Size
    {
        get
        {
            _ = Transform;
            return _size;
        }
    }

    /// <summary>
    /// Gets what the camera of the 3D formatting makes of the place that <see cref="Transform"/> gives, or <see langword="null"/> when it changes nothing. The
    /// matrix is around everything that the element draws; only bounds and metrics have to add it.
    /// </summary>
    internal Matrix3x2? Projection
    {
        get
        {
            if (!_hasProjection)
            {
                _projection = Shape is AutoShape or Connector or PictureFrame ? AffineCameraProjector.GetProjection(Shape, Format, Transform, Size) : null;
                _hasProjection = true;
            }

            return _projection;
        }
    }

    /// <summary>Gets the geometry in points of the local box, evaluated once for the fill, the line and the text.</summary>
    internal ShapeOutline Outline => _outline ??= Look?.Geometry is { } geometry
        ? ShapeOutline.Of(geometry, Size, Page.CancellationToken)
        : ShapeOutline.Of(Shape, Size, Page.Request.Caches.Outlines, Page.CancellationToken);

    /// <summary>Gets the bounds of the element on the page, for the metrics and the structure.</summary>
    internal VisualBounds Bounds => field ??= VisualBounds.Of(this);

    /// <summary>Gets the layout of a table with rows and columns.</summary>
    internal TableScene Table => field ??= TableSceneBuilder.CreateScene(this, (Table)Shape);

    /// <summary>Gets the shapes of the SmartArt diagram of a frame, laid out once for the drawing and the bounds.</summary>
    internal System.Collections.Generic.IReadOnlyList<DrawnShape> SmartArt => field ??= SmartArtSceneBuilder.GetShapes(this);

    private EffectiveShapeFormat GetFormat()
    {
        EffectiveShapeFormat format = Look?.Format ?? Shape.GetEffectiveFormat(Page.Request.Source);
        return Page.Animation is { } animation ? animation.Recolor(this, format) : format;
    }

    /// <summary>Gets the line of a shape as it is drawn.</summary>
    internal static LineProperties GetLine(Shape shape, EffectiveLine line)
    {
        return PresetJoins.Apply(shape, new LineProperties(
            line.Width.Value,
            line.Cap.Value,
            line.Compound.Value,
            line.Alignment.Value,
            line.Fill.Value,
            line.Dash.Value,
            line.Join.Value,
            line.Head.Value,
            line.Tail.Value,
            line.Sketch.Value));
    }
}
