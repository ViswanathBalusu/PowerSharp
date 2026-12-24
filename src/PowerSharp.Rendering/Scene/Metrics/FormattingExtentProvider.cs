// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Effects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Reports how far the outline, the line, the arrowheads and the effects of a shape reach out of its box, for <see cref="BoundsKind.Visual"/>
/// (FR-SHP-056, FR-FMT-134). It measures as <see cref="VisualBounds"/> does for the elements of a page.
/// </summary>
internal sealed class FormattingExtentProvider : IVisualExtentProvider
{
    private const double EmuPerPoint = 12_700;

    private FormattingExtentProvider()
    {
    }

    /// <summary>Gets the provider; it has no state, so that registering it twice does nothing.</summary>
    internal static FormattingExtentProvider Instance { get; } = new();

    /// <inheritdoc/>
    public void AddExtents(Shape shape, VisualExtents extents)
    {
        if (shape is GroupShape group)
        {
            foreach (Shape child in group.Shapes)
            {
                if (!child.IsHidden)
                {
                    Rect2D bounds = child.GetSlideBounds(BoundsKind.Visual);
                    extents.IncludeSlide(new EvaluatedRect(bounds.Left.Emu, bounds.Top.Emu, bounds.Right.Emu, bounds.Bottom.Emu));
                }
            }
        }

        // The formats of tables, charts and other frames belong to their content, not to the shape.
        if (shape is not (AutoShape or Connector or PictureFrame))
        {
            return;
        }

        Matrix3x2 transform = SlideSpaceTransforms.Instance.GetShapeTransform(shape, out SizeF size);
        var outline = ShapeOutline.Of(shape, size);
        if (!outline.Whole.IsEmpty)
        {
            extents.IncludeLocal(ToEmu(outline.Whole.Bounds));
        }

        EffectiveShapeFormat format = shape.GetEffectiveFormat();
        float outset = 0;
        if (format.Line.IsVisible && outline.Paths.Any(static path => path.IsStroked && !path.Path.IsEmpty))
        {
            LineProperties line = ElementContext.GetLine(shape, format.Line);
            (outset, float around) = VisualBounds.GetLineReach(shape, line);
            extents.IncludeLocal(ToEmu(outline.Whole.Bounds.Inflate(around, around)));
            foreach (RectangleF arrowhead in VisualBounds.GetArrowheads(outline, line, Matrix3x2.Identity))
            {
                extents.IncludeLocal(ToEmu(arrowhead));
            }
        }

        if (ThreeDEmitter.GetContourReach(shape, format) is > 0 and var contour)
        {
            extents.IncludeLocal(ToEmu(outline.Whole.Bounds.Inflate(outset + contour, outset + contour)));
        }

        if (AffineCameraProjector.GetDepth(shape, format, size) is { } depth)
        {
            extents.IncludeLocal(ToEmu(outline.Whole.Bounds.Inflate(outset, outset).Offset(depth.X, depth.Y)));
        }

        if (EffectDagMapper.ToList(format.Effects.Value) is { IsEmpty: false } effects && shape.Tree?.Parent is SlideBase page)
        {
            EvaluatedRect content = extents.SlideBounds;
            var points = RectangleF.FromEdges(ToPoints(content.Left), ToPoints(content.Top), ToPoints(content.Right), ToPoints(content.Bottom));
            extents.IncludeSlide(ToEmu(EffectLayerPlanner.GetBounds(points, effects, page.GetEffectiveTheme(), new EffectPlacement(transform, size, outset))));
        }

        if (AffineCameraProjector.GetProjection(shape, format, transform, size) is { } view)
        {
            // The box of the shape stays among its extents, as for a shape whose outline does not fill it.
            EvaluatedRect plain = extents.SlideBounds;
            extents.IncludeSlide(ToEmu(AffineCameraProjector.Project(RectangleF.FromEdges(ToPoints(plain.Left), ToPoints(plain.Top), ToPoints(plain.Right), ToPoints(plain.Bottom)), view)));
        }
    }

    private static EvaluatedRect ToEmu(RectangleF bounds)
    {
        return new EvaluatedRect(bounds.X * EmuPerPoint, bounds.Y * EmuPerPoint, bounds.Right * EmuPerPoint, bounds.Bottom * EmuPerPoint);
    }

    private static float ToPoints(double emu)
    {
        return (float)(emu / EmuPerPoint);
    }
}
