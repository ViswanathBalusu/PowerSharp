// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>The part of the text rectangle inside the insets, in points from the top left corner of the rectangle (FR-LYT-240).</summary>
/// <param name="LeftPt">The left edge.</param>
/// <param name="TopPt">The top edge.</param>
/// <param name="WidthPt">The width, not negative.</param>
/// <param name="HeightPt">The height, not negative.</param>
internal readonly record struct TextArea(double LeftPt, double TopPt, double WidthPt, double HeightPt)
{
    /// <summary>Gets the right edge.</summary>
    internal double RightPt => LeftPt + WidthPt;

    /// <summary>Gets the bottom edge.</summary>
    internal double BottomPt => TopPt + HeightPt;

    /// <summary>Gets the area. Insets that leave nothing give an area without extent in the middle between them, like in PowerPoint.</summary>
    /// <param name="textRectangle">The size of the text rectangle.</param>
    /// <param name="box">The settings with the insets.</param>
    internal static TextArea Get(SizeF textRectangle, TextBoxSettings box)
    {
        ArgumentNullException.ThrowIfNull(box);
        (double left, double width) = Shrink(textRectangle.Width, box.InsetLeftPt, box.InsetRightPt);
        (double top, double height) = Shrink(textRectangle.Height, box.InsetTopPt, box.InsetBottomPt);
        return new TextArea(left, top, width, height);
    }

    private static (double Start, double Length) Shrink(double length, double before, double after)
    {
        double rest = length - before - after;
        return rest >= 0 ? (before, rest) : (before + (rest / 2), 0);
    }
}

/// <summary>Places the block of lines in the text area (chapter 12 section 6.12.1, FR-LYT-241, FR-LYT-242).</summary>
internal static class TextBoxLayout
{
    /// <summary>Gets the top of the block from the top of the area; it is negative when the block is higher than the area and not anchored at the top.</summary>
    /// <param name="anchor">The anchor.</param>
    /// <param name="areaHeight">The height of the area across the lines.</param>
    /// <param name="contentHeight">The height of the block.</param>
    /// <param name="profile">The compatibility profile.</param>
    internal static double GetTop(LayoutAnchor anchor, double areaHeight, double contentHeight, LayoutCompatibility profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        double free = areaHeight - contentHeight;
        return (anchor is LayoutAnchor.Justified or LayoutAnchor.Distributed ? profile.AnchorJustDist : anchor) switch
        {
            LayoutAnchor.Center => free / 2,
            LayoutAnchor.Bottom => free,
            _ => 0,
        };
    }

    /// <summary>
    /// Gets the width of the block that <c>anchorCtr</c> centers: that of the widest line with the margins of its paragraph. The lines are then
    /// aligned in a column of this width.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="width">The width of the area along the lines.</param>
    /// <param name="profile">The compatibility profile.</param>
    internal static double GetBlockWidth(IReadOnlyList<FlowLine> lines, float width, LayoutCompatibility profile)
    {
        ArgumentNullException.ThrowIfNull(lines);
        double result = 0;
        foreach (FlowLine flow in lines)
        {
            BrokenLine line = flow.Line;
            double content = LineAligner.Align(flow.Paragraph, line, width, profile).WidthPt;
            content = line.OverhangPt > 0 ? Math.Min(content, line.Area.WidthPt) : content;
            result = Math.Max(result, line.Area.StartPt + content + (width - line.Area.EndPt));
        }

        return result;
    }
}
#pragma warning restore PSR003
