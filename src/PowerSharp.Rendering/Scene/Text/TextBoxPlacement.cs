// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Scene;

/// <summary>Where the text of a shape lies on the page (FR-SCN-131, FR-SCN-132, spec 24 section 6.2).</summary>
/// <remarks>
/// Text is never mirrored: a horizontal flip only moves its rectangle, and a vertical flip turns it by 180 degrees. The insets, the anchor and the
/// wrapping are part of the input of text layout, which takes them from the same effective values.
/// </remarks>
/// <param name="Size">
/// The size of the text rectangle before the insets, which is <c>TextLayoutInput.TextRectangle</c>. Width and height of vertical text are not exchanged here,
/// because layout does it.
/// </param>
/// <param name="RectangleTransform">The matrix from the text rectangle, whose corner is the origin, to the space of the shape matrix. It only turns and moves.</param>
/// <param name="FrameTransform">
/// The matrix from the frame that lines are laid out in to the same space: <paramref name="RectangleTransform"/> after the rotation of the body and of vertical
/// text. The frame of vertical text is as wide as the rectangle is high.
/// </param>
internal readonly record struct TextBoxPlacement(SizeF Size, Matrix3x2 RectangleTransform, Matrix3x2 FrameTransform)
{
    /// <summary>Places the text that an element shows (<see cref="ElementContext.TextBody"/>), or returns <see langword="null"/> when it has none.</summary>
    internal static TextBoxPlacement? Of(ElementContext element)
    {
        return element.TextBody is { } body ? Create(element.Transform, element.Outline.TextRectangle, body.GetEffective()) : null;
    }

    /// <summary>Places a text rectangle.</summary>
    /// <param name="shape">The matrix of the shape, which only turns, mirrors and moves.</param>
    /// <param name="rectangle">The text rectangle in the local box of the shape.</param>
    /// <param name="properties">The effective properties of the body.</param>
    internal static TextBoxPlacement Create(Matrix3x2 shape, RectangleF rectangle, EffectiveTextBodyProperties properties)
    {
        return Create(shape, rectangle, properties.VerticalType, properties.Rotation.Degrees, properties.Upright);
    }

    internal static TextBoxPlacement Create(Matrix3x2 shape, RectangleF rectangle, VerticalTextKind vertical, double rotationDegrees, bool isUpright)
    {
        var size = new SizeF(rectangle.Width, rectangle.Height);
        var center = Vector2.Transform(new Vector2(rectangle.X + (size.Width / 2), rectangle.Y + (size.Height / 2)), shape);

        // The text runs down along the y axis of the shape, wherever its flips and those of its groups have put that; its x axis follows without a mirror.
        var turn = new Matrix3x2(shape.M22, -shape.M21, shape.M21, shape.M22, 0, 0);
        if (isUpright)
        {
            // A shape that is turned closer to a quarter than to a half has an upright rectangle with the sides exchanged.
            if (IsNearQuarterTurn(turn))
            {
                size = new SizeF(size.Height, size.Width);
            }

            turn = Matrix3x2.Identity;
        }

        Matrix3x2 rectangleTransform = Around(size, turn, center);
        int quarters = vertical switch
        {
            VerticalTextKind.Horizontal or VerticalTextKind.Unknown => 0,
            VerticalTextKind.Vertical270 => 3,
            _ => 1,
        };
        if (quarters == 0 && rotationDegrees == 0)
        {
            return new TextBoxPlacement(size, rectangleTransform, rectangleTransform);
        }

        SizeF frame = quarters == 0 ? size : new SizeF(size.Height, size.Width);
        return new TextBoxPlacement(size, rectangleTransform, Around(frame, Rotation(rotationDegrees + (quarters * 90)) * turn, center));
    }

    private static Matrix3x2 Around(SizeF size, Matrix3x2 turn, Vector2 center)
    {
        return Matrix3x2.CreateTranslation(-size.Width / 2, -size.Height / 2) * turn * Matrix3x2.CreateTranslation(center);
    }

    private static Matrix3x2 Rotation(double degrees)
    {
        // Quarter turns are exact.
        (double sin, double cos) = double.SinCosPi(degrees / 180);
        return new Matrix3x2((float)cos, (float)sin, (float)-sin, (float)cos, 0, 0);
    }

    private static bool IsNearQuarterTurn(Matrix3x2 turn)
    {
        // From 45 up to 135 degrees, and the same half a turn later. The tolerance is a hundredth of a degree.
        double degrees = double.Atan2Pi(turn.M12, turn.M11) * 180;
        double half = degrees < 0 ? degrees + 180 : degrees;
        return half is >= 44.99 and < 134.99;
    }
}