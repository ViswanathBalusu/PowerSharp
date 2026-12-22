// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Shapes;

// The recalculation of the frame (spec 09 section 6.11, FR-SHP-205, T09.09.04).
public sealed partial class GroupShape
{
    /// <summary>
    /// Fits the frame of the group around its shapes: the frame and the child space become the union of the rotated bounds of the shapes. No shape moves on the slide, and the rotation and the flips of the
    /// group stay (FR-SHP-205). Use it after shapes of the group were moved, added or removed.
    /// </summary>
    /// <remarks>The groups around this one keep their frames. A group without shapes stays as it is. It is one change of the presentation.</remarks>
    /// <exception cref="System.ArgumentOutOfRangeException">The bounds are outside the coordinates of the format.</exception>
    public void RecalculateBounds()
    {
        if (Shapes.Count == 0)
        {
            return;
        }

        Rect2D union = ShapeTree.GetUnion(Shapes);
        Rect2D space = EffectiveFrameResolver.Default.GetChildSpace(this);
        ShapeTransform transform = GetLocalToSlideTransform();
        double scaleX = ShapePose.Scale(transform.LocalWidth, space.Width);
        double scaleY = ShapePose.Scale(transform.LocalHeight, space.Height);

        // The center of the union, through the group onto the page, is the center of the new frame.
        (double x, double y) = transform.TransformPoint(
            (union.X.Emu + (union.Width.Emu / 2.0) - space.X.Emu) * scaleX,
            (union.Y.Emu + (union.Height.Emu / 2.0) - space.Y.Emu) * scaleY);
        ShapeFrame frame = (ShapePose.Of(this) with { CenterX = x, CenterY = y, Width = union.Width.Emu * scaleX, Height = union.Height.Emu * scaleY }).ToFrameIn(ParentGroup);
        DeclaredGroupTransform = new DeclaredGroupTransform(
            frame.Offset,
            frame.Extent,
            union.Location,
            union.Size,
            _groupTransform?.Rotation,
            _groupTransform?.FlipHorizontal,
            _groupTransform?.FlipVertical);
    }
}
