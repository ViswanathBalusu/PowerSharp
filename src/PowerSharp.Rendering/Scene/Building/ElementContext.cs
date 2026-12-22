// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>What the parts of an element get: the shape, its place and the state of the page.</summary>
internal sealed class ElementContext
{
    private Matrix3x2? _transform;
    private SizeF _size;
    private ShapeOutline? _outline;

    internal ElementContext(PageBuildState page, Shape shape)
    {
        Page = page;
        Shape = shape;

        // A shape of a damaged file can be without a ref of its own; its content then belongs to the page.
        Ref = ElementRef.TryOf(shape, out ElementRef? reference) ? reference.ToString() : page.PageElement;
    }

    internal PageBuildState Page { get; }

    internal DisplayListBuilder Builder => Page.Builder;

    /// <summary>Gets the shape. A shape of the layout or master is itself, not the slide, the source of its inherited values.</summary>
    internal Shape Shape { get; }

    /// <summary>Gets the canonical ref of the shape.</summary>
    internal string Ref { get; }

    /// <summary>Gets the text that the shape shows: its own, or the prompt text of an empty placeholder (FR-SCN-044).</summary>
    internal TextBody? TextBody => PlaceholderFilter.GetShownText(Shape, Page);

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

    /// <summary>Gets the geometry in points of the local box, evaluated once for the fill, the line and the text.</summary>
    internal ShapeOutline Outline => _outline ??= ShapeOutline.Of(Shape, Size, Page.CancellationToken);
}
