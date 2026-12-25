// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Where the text rectangle of a shape lies on the page (FR-SCN-131, spec 24 section 6.2).</summary>
/// <remarks>
/// Text is never mirrored: a horizontal flip only moves its rectangle, and a vertical flip turns it by 180 degrees. The insets, the rotation of the
/// body, vertical and upright text belong to text layout, whose <c>TextLayout.FrameTransform</c> comes before <paramref name="RectangleTransform"/>.
/// </remarks>
/// <param name="Size">The size of the text rectangle before the insets, which is <c>TextLayoutInput.TextRectangle</c>.</param>
/// <param name="RectangleTransform">The matrix from the text rectangle, whose corner is the origin, to the space of the shape matrix. It only turns and moves.</param>
/// <param name="RotationDegrees">The turn of <paramref name="RectangleTransform"/>, from which layout makes upright text; a vertical flip counts as a half turn.</param>
internal readonly record struct TextBoxPlacement(SizeF Size, Matrix3x2 RectangleTransform, float RotationDegrees)
{
    /// <summary>Places the text rectangle of an element.</summary>
    internal static TextBoxPlacement Of(ElementContext element)
    {
        return Create(element.Transform, element.Outline.TextRectangle);
    }

    /// <summary>Places a text rectangle.</summary>
    /// <param name="shape">The matrix of the shape, which only turns, mirrors and moves.</param>
    /// <param name="rectangle">The text rectangle in the local box of the shape.</param>
    internal static TextBoxPlacement Create(Matrix3x2 shape, RectangleF rectangle)
    {
        var size = new SizeF(rectangle.Width, rectangle.Height);
        var center = Vector2.Transform(new Vector2(rectangle.X + (size.Width / 2), rectangle.Y + (size.Height / 2)), shape);

        // The text runs down along the y axis of the shape, wherever its flips and those of its groups have put that; its x axis follows without a mirror.
        var turn = new Matrix3x2(shape.M22, -shape.M21, shape.M21, shape.M22, 0, 0);
        Matrix3x2 transform = Matrix3x2.CreateTranslation(-size.Width / 2, -size.Height / 2) * turn * Matrix3x2.CreateTranslation(center);

        // The matrix has single precision. Rounding brings back angles such as 45 degrees, where upright text changes its rectangle.
        double degrees = Math.Round(DeterministicMath.Atan2(turn.M12, turn.M11) * 180 / Math.PI, 3);
        return new TextBoxPlacement(size, transform, (float)degrees);
    }
}
