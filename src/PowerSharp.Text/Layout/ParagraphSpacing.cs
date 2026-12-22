// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Layout;

/// <summary>The space before and after paragraphs (chapter 12 section 6.11.4, FR-LYT-201).</summary>
internal static class ParagraphSpacing
{
    /// <summary>Gets the space above the first line of a paragraph in points.</summary>
    /// <param name="style">The paragraph style.</param>
    /// <param name="firstLine">The metrics of the first line.</param>
    /// <param name="fontScale">The font scale of the autofit.</param>
    /// <param name="isFirst">Whether the paragraph is the first of the body.</param>
    /// <param name="spaceFirstLast">The <c>spcFirstLastPara</c> of the body.</param>
    /// <param name="profile">The compatibility profile.</param>
    internal static double GetBefore(LayoutParagraphStyle style, in LineMetrics firstLine, float fontScale, bool isFirst, bool spaceFirstLast, LayoutCompatibility profile)
    {
        return isFirst && !Counts(spaceFirstLast, profile) ? 0 : Resolve(style.SpaceBefore, firstLine, fontScale);
    }

    /// <summary>Gets the space below the last line of a paragraph in points; it adds to the space before the next paragraph.</summary>
    /// <param name="style">The paragraph style.</param>
    /// <param name="lastLine">The metrics of the last line.</param>
    /// <param name="fontScale">The font scale of the autofit.</param>
    /// <param name="isLast">Whether the paragraph is the last of the body.</param>
    /// <param name="spaceFirstLast">The <c>spcFirstLastPara</c> of the body.</param>
    /// <param name="profile">The compatibility profile.</param>
    internal static double GetAfter(LayoutParagraphStyle style, in LineMetrics lastLine, float fontScale, bool isLast, bool spaceFirstLast, LayoutCompatibility profile)
    {
        return isLast && !Counts(spaceFirstLast, profile) ? 0 : Resolve(style.SpaceAfter, lastLine, fontScale);
    }

    private static bool Counts(bool spaceFirstLast, LayoutCompatibility profile)
    {
        return spaceFirstLast || !profile.HonorSpaceFirstLastParagraph;
    }

    /// <summary>A percentage is one of the line at 100 % spacing, whatever the line spacing is.</summary>
    private static double Resolve(LayoutSpacing spacing, in LineMetrics line, float fontScale)
    {
        return spacing.IsPoints ? (double)spacing.Value * fontScale : spacing.Value * line.SingleHeightPt;
    }
}
