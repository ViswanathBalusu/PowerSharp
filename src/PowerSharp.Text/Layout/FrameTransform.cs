// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;

namespace PowerSharp.Text.Layout;

/// <summary>Computes the matrix from the frame of the layout to the text rectangle (chapter 12 sections 6.12.4 and 6.12.5).</summary>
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
}
