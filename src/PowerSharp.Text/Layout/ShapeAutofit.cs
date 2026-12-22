// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>What the autofit of a body gave (chapter 12 section 6.13).</summary>
/// <param name="Kind">The kind of the autofit.</param>
/// <param name="FontScale">The font scale that the layout has: the declared one, or the one that was found for changed text.</param>
/// <param name="LineSpacingReduction">The reduction of line spacing in percent that goes with it, as a fraction.</param>
public sealed record AutofitResult(LayoutAutofitKind Kind, float FontScale, float LineSpacingReduction)
{
    /// <summary>Gets the width of the text rectangle that fits the text with its insets, or <see langword="null"/> when the width of the shape does not follow the text.</summary>
    public float? RequiredWidthPt { get; init; }

    /// <summary>Gets the height of the text rectangle that fits the text with its insets, or <see langword="null"/> when the height of the shape does not follow the text.</summary>
    public float? RequiredHeightPt { get; init; }

    /// <summary>
    /// Gets the point of the shape that stays when it is resized, as fractions of its width and height: 0 is the left or top edge, 1 the right or
    /// bottom edge. Shapes that are rotated keep their center instead.
    /// </summary>
    public PointF FixedPoint { get; init; }
}

/// <summary>Computes the size of a shape that follows its text (<c>spAutoFit</c>, chapter 12 section 6.13.3, FR-LYT-264).</summary>
internal static class ShapeAutofit
{
    /// <summary>Computes the size that the text needs.</summary>
    /// <param name="input">The input of the layout.</param>
    /// <param name="lines">All lines.</param>
    /// <param name="grid">The columns.</param>
    /// <param name="wrap">Whether lines break by themselves; else the shape follows the width of the lines too.</param>
    /// <param name="profile">The compatibility profile.</param>
    internal static AutofitResult Compute(TextLayoutInput input, IReadOnlyList<FlowLine> lines, ColumnGrid grid, bool wrap, LayoutCompatibility profile)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(lines);
        TextBoxSettings box = input.Box;
        bool horizontal = VerticalLayout.IsHorizontal(box.VerticalType);

        // The size along the lines and across them, with the insets on these sides.
        float insetsAlong = horizontal ? box.InsetLeftPt + box.InsetRightPt : box.InsetTopPt + box.InsetBottomPt;
        float insetsAcross = horizontal ? box.InsetTopPt + box.InsetBottomPt : box.InsetLeftPt + box.InsetRightPt;
        float across = (float)(ColumnLayout.FillAll(lines, grid.Count, 0).HeightPt + insetsAcross);
        float? along = wrap ? null : (float)(GetWidth(lines, grid.WidthPt) + insetsAlong);

        // Where the first line and the start of the lines are, from the top left corner of the frame.
        float fixedAcross = GetFraction(box.Anchor, profile);
        float fixedAlong = wrap || input.Paragraphs.Count == 0 ? 0 : GetFraction(input.Paragraphs[0].Style);
        PointF point = box.VerticalType switch
        {
            LayoutVerticalType.Horizontal => new PointF(fixedAlong, fixedAcross),
            LayoutVerticalType.Vertical270 => new PointF(fixedAcross, 1 - fixedAlong),
            _ => new PointF(VerticalLayout.StacksBackwards(box.VerticalType) ? fixedAcross : 1 - fixedAcross, fixedAlong),
        };

        // Upright text in a shape on its side: the text rectangle of the shape has the other sides.
        bool exchanged = FrameTransform.GetRectangle(new SizeF(1, 2), box).Width != 1;
        return new AutofitResult(LayoutAutofitKind.Shape, 1, 0)
        {
            RequiredWidthPt = horizontal != exchanged ? along : across,
            RequiredHeightPt = horizontal != exchanged ? across : along,
            FixedPoint = point,
        };
    }

    private static double GetWidth(IReadOnlyList<FlowLine> lines, double width)
    {
        double result = 0;
        foreach (FlowLine flow in lines)
        {
            BrokenLine line = flow.Line;
            result = Math.Max(result, line.Area.StartPt + (line.WidthPt - line.OverhangPt) + (width - line.Area.EndPt));
        }

        return result;
    }

    private static float GetFraction(LayoutAnchor anchor, LayoutCompatibility profile)
    {
        return (anchor is LayoutAnchor.Justified or LayoutAnchor.Distributed ? profile.AnchorJustDist : anchor) switch
        {
            LayoutAnchor.Center => 0.5f,
            LayoutAnchor.Bottom => 1,
            _ => 0,
        };
    }

    private static float GetFraction(LayoutParagraphStyle style)
    {
        return style.Alignment switch
        {
            LayoutAlignment.Left => 0,
            LayoutAlignment.Right => 1,
            _ => 0.5f,
        };
    }
}
#pragma warning restore PSR003
