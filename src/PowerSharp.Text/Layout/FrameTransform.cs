// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Text.Layout;

/// <summary>Computes the matrix from the frame of the layout to the text rectangle (chapter 12 sections 6.12.4 and 6.12.5, FR-LYT-246, FR-LYT-247).</summary>
internal static class FrameTransform
{
    /// <summary>Gets the matrix that turns the lines into their direction and moves the origin of the frame to its corner of the text area.</summary>
    /// <param name="area">The text area.</param>
    /// <param name="type">The direction of the text.</param>
    internal static Matrix3x2 Create(in TextArea area, LayoutVerticalType type)
    {
        return type switch
        {
            LayoutVerticalType.Horizontal => new Matrix3x2(1, 0, 0, 1, (float)area.LeftPt, (float)area.TopPt),

            // The lines run up and stack to the right.
            LayoutVerticalType.Vertical270 => new Matrix3x2(0, -1, 1, 0, (float)area.LeftPt, (float)area.BottomPt),

            // The lines run down and stack to the left.
            _ => new Matrix3x2(0, 1, -1, 0, (float)area.RightPt, (float)area.TopPt),
        };
    }

    /// <summary>
    /// Gets the size of the rectangle that text is laid out in. That of upright text has its sides exchanged when the shape is turned closer to
    /// a quarter than to a half.
    /// </summary>
    internal static SizeF GetRectangle(SizeF textRectangle, TextBoxSettings box)
    {
        ArgumentNullException.ThrowIfNull(box);
        if (!box.Upright || !double.IsFinite(box.ShapeRotationDegrees))
        {
            return textRectangle;
        }

        // From 45 up to 135 degrees, and the same half a turn later.
        double half = box.ShapeRotationDegrees % 180.0;
        half = half < 0 ? half + 180 : half;
        return half is >= 45 and < 135 ? new SizeF(textRectangle.Height, textRectangle.Width) : textRectangle;
    }

    /// <summary>
    /// Adds the rotation of the body, and for upright text the rotation that cancels that of the shape. Both are about the center of the text
    /// rectangle, which stays where it is.
    /// </summary>
    /// <param name="frame">The matrix from the frame to <paramref name="rectangle"/>.</param>
    /// <param name="rectangle">The rectangle of <see cref="GetRectangle"/>.</param>
    /// <param name="textRectangle">The text rectangle of the shape.</param>
    /// <param name="box">The settings with the rotations.</param>
    internal static Matrix3x2 Rotate(Matrix3x2 frame, SizeF rectangle, SizeF textRectangle, TextBoxSettings box)
    {
        ArgumentNullException.ThrowIfNull(box);
        double degrees = (double)box.RotationDegrees - (box.Upright ? box.ShapeRotationDegrees : 0);
        if (!double.IsFinite(degrees) || (degrees == 0 && rectangle == textRectangle))
        {
            return frame;
        }

        // Quarter turns are exact.
        (double sin, double cos) = DeterministicMath.SinCosDegrees(degrees);
        var turn = new Matrix3x2((float)cos, (float)sin, (float)-sin, (float)cos, 0, 0);
        return frame
            * Matrix3x2.CreateTranslation(-rectangle.Width / 2, -rectangle.Height / 2)
            * turn
            * Matrix3x2.CreateTranslation(textRectangle.Width / 2, textRectangle.Height / 2);
    }
}
