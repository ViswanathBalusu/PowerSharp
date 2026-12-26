// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Places the shapes of a slide on the page of one shape: a matrix follows that from the shape to the slide.</summary>
/// <param name="slide">The places on the slide.</param>
/// <param name="source">The slide.</param>
/// <param name="toPage">The matrix from the slide to the page; it turns and moves.</param>
internal sealed class ShapePageTransforms(IGroupTransformSource slide, SlideBase source, Matrix3x2 toPage) : IGroupTransformSource
{
    /// <summary>Gets the matrix that takes the own rotation of a shape back, around its center on the slide (FR-SCN-388).</summary>
    internal static Matrix3x2 GetUpright(Shape shape, IGroupTransformSource slide)
    {
        ShapeFrame frame = RotationSupport.GetRenderedFrame(shape, shape.GetEffectiveFrame().Value);
        Matrix3x2 onSlide = slide.GetShapeTransform(shape, out SizeF size);

        // A shape is flipped, then turned, then placed by its groups. Groups that mirror it turn it the other way on the slide.
        bool isMirrored = onSlide.GetDeterminant() < 0;
        bool groupsMirror = isMirrored != (frame.FlipHorizontal != frame.FlipVertical);
        (double sin, double cos) = frame.Rotation.SinCos();
        if (!groupsMirror)
        {
            sin = -sin;
        }

        var center = Vector2.Transform(new Vector2(size.Width / 2, size.Height / 2), onSlide);
        return Matrix3x2.CreateTranslation(-center) * new Matrix3x2((float)cos, (float)sin, (float)-sin, (float)cos, 0, 0) * Matrix3x2.CreateTranslation(center);
    }

    /// <summary>Gets the matrix from the slide to the space of the frame of a shape.</summary>
    internal static Matrix3x2 GetOwnSpace(Shape shape, IGroupTransformSource slide)
    {
        return Matrix3x2.Invert(slide.GetShapeTransform(shape, out _), out Matrix3x2 toShape) ? toShape : Matrix3x2.Identity;
    }

    public Matrix3x2 GetGroupTransform(GroupShape group)
    {
        return slide.GetGroupTransform(group);
    }

    public Matrix3x2 GetShapeTransform(Shape shape, out SizeF size)
    {
        Matrix3x2 onSlide = slide.GetShapeTransform(shape, out size);

        // Shapes that are made for a part of an element have a place in that element, not on the slide.
        if (!IsOnSlide(shape))
        {
            return onSlide;
        }

        Matrix3x2 matrix = onSlide * toPage;
        return new Matrix3x2(Snap(matrix.M11), Snap(matrix.M12), Snap(matrix.M21), Snap(matrix.M22), matrix.M31, matrix.M32);
    }

    // Only groups place shapes on the slide. A shape of a SmartArt drawing is attached to its frame, whose transform has the page in it already.
    private bool IsOnSlide(Shape shape)
    {
        for (ModelNode? node = shape.Parent; node is not null; node = node.Parent)
        {
            if (node is Shape and not GroupShape)
            {
                return false;
            }

            if (node is SlideBase)
            {
                return ReferenceEquals(node, source);
            }
        }

        return false;
    }

    // Turning forth and back leaves a rounding error, and an upright shape is drawn more simply than one that is turned a little.
    private static float Snap(float value)
    {
        float whole = MathF.Round(value);
        return Math.Abs(value - whole) < 1e-6f ? whole : value;
    }
}
