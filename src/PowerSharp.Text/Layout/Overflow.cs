// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>Whether text fits its area, and what is not shown (chapter 12 section 6.12.2, FR-LYT-248).</summary>
/// <param name="Fits">Whether all text is inside the area.</param>
/// <param name="ExcessHeightPt">How much higher the text is than the area; 0 when it is not. For columns it is how much higher the area must be.</param>
/// <param name="ExcessWidthPt">How much wider the widest line is than its column; 0 when none is.</param>
/// <param name="HiddenLineCount">The number of lines that are not laid out because the vertical overflow is clipped or ends with an ellipsis.</param>
/// <param name="FirstHiddenParagraph">The index of the paragraph with the first character that is not shown, or -1.</param>
/// <param name="FirstHiddenOffset">The offset of that character in its paragraph of the presentation, or -1. An ellipsis can also hide the end of the last line.</param>
/// <param name="ClipRectangle">
/// The rectangle in the frame of the layout that glyphs, decorations and bullets are clipped to, or <see langword="null"/>. It reaches far out on the sides that
/// are not clipped.
/// </param>
public sealed record OverflowInfo(bool Fits, float ExcessHeightPt, float ExcessWidthPt, int HiddenLineCount, int FirstHiddenParagraph, int FirstHiddenOffset, RectangleF? ClipRectangle);

/// <summary>The rules for text that does not fit (FR-LYT-243, FR-LYT-244).</summary>
internal static class Overflow
{
    /// <summary>The text at the end of a body that is cut.</summary>
    internal const string EllipsisText = "\u2026";

    // Larger than every slide.
    private const float Far = 100_000;

    /// <summary>Gets the rectangle that text is clipped to: the text rectangle before the insets, on the sides that the box clips.</summary>
    /// <param name="box">The settings.</param>
    /// <param name="rectangle">The size of the text rectangle.</param>
    /// <param name="frame">The matrix from the frame to the text rectangle, without a rotation of the body.</param>
    internal static RectangleF? GetClip(TextBoxSettings box, SizeF rectangle, Matrix3x2 frame)
    {
        ArgumentNullException.ThrowIfNull(box);
        bool across = box.VerticalOverflow != LayoutVerticalOverflow.Overflow;
        bool along = box.HorizontalOverflow == LayoutHorizontalOverflow.Clip;
        if ((!across && !along) || !Matrix3x2.Invert(frame, out Matrix3x2 inverse))
        {
            return null;
        }

        var a = Vector2.Transform(Vector2.Zero, inverse);
        var b = Vector2.Transform(new Vector2(rectangle.Width, rectangle.Height), inverse);
        var from = Vector2.Min(a, b);
        var size = Vector2.Abs(b - a);
        return new RectangleF(along ? from.X : -Far, across ? from.Y : -Far, along ? size.X : 2 * Far, across ? size.Y : 2 * Far);
    }

    /// <summary>Gets how much wider the content of a line is than its area, in points.</summary>
    internal static double GetExcessWidth(BrokenLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        double excess = line.WidthPt - line.OverhangPt - Math.Max(0, line.Area.WidthPt);
        return excess > ColumnLayout.Tolerance ? excess : 0;
    }

    /// <summary>
    /// Ends a line with an ellipsis. When it does not fit, the line ends at the last place where it could break, else between two characters.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="line">The line.</param>
    /// <param name="ellipsis">The ellipsis.</param>
    /// <param name="wrap">Whether the width of the area limits the line.</param>
    /// <param name="opportunities">Where the paragraph can break.</param>
    /// <returns>The line, or the line that was given when not even one character fits before the ellipsis.</returns>
    internal static BrokenLine AddEllipsis(BrokenParagraph paragraph, BrokenLine line, LineHyphen ellipsis, bool wrap, LineBreakOpportunities opportunities)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(ellipsis);
        ArgumentNullException.ThrowIfNull(opportunities);
        int first = line.FirstCluster;
        int count = line.ContentEndCluster - first;
        double[] widths = new double[count + 1];
        for (int i = 0; i < count; i++)
        {
            LayoutCluster cluster = paragraph.Clusters[first + i];
            widths[i + 1] = widths[i] + (cluster.Kind == LayoutClusterKind.Tab ? LineAligner.GetTabWidth(line, first + i) : cluster.AdvancePt);
        }

        double room = line.Area.WidthPt + LineBreaker.WidthTolerance - ellipsis.AdvancePt;
        if (!wrap || widths[count] <= room)
        {
            return End(count, line.EndCluster);
        }

        for (int pass = 0; pass < 2; pass++)
        {
            for (int end = count - 1; end > 0; end--)
            {
                if (pass == 0 && opportunities[paragraph.Clusters[first + end].Start] != LineBreakOpportunity.Allowed)
                {
                    continue;
                }

                int content = end;
                while (content > 0 && paragraph.Clusters[first + content - 1].Kind == LayoutClusterKind.Space)
                {
                    content--;
                }

                if (content > 0 && widths[content] <= room)
                {
                    return End(content, first + end);
                }
            }
        }

        return line;

        BrokenLine End(int content, int endCluster)
        {
            return line with
            {
                End = endCluster > first ? paragraph.Clusters[endCluster - 1].End : line.Start,
                ContentEnd = content > 0 ? paragraph.Clusters[first + content - 1].End : line.Start,
                ContentEndCluster = first + content,
                EndCluster = endCluster,
                WidthPt = (float)(widths[content] + ellipsis.AdvancePt),
                OverhangPt = 0,
                Hyphen = ellipsis,
            };
        }
    }
}
#pragma warning restore PSR003
