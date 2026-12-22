// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// The rules for the directions of text (chapter 12 section 6.12.4, FR-LYT-246). Vertical text is laid out along horizontal lines in a frame that
/// <see cref="FrameTransform"/> turns. Characters that stand upright are turned back one by one when they are drawn.
/// </summary>
internal static class VerticalLayout
{
    /// <summary>Tells whether lines run from left to right.</summary>
    internal static bool IsHorizontal(LayoutVerticalType type)
    {
        return type == LayoutVerticalType.Horizontal;
    }

    /// <summary>Tells whether the first line is at the bottom of the frame: the frame stacks to the left, but these lines go to the right.</summary>
    internal static bool StacksBackwards(LayoutVerticalType type)
    {
        return type is LayoutVerticalType.MongolianVertical or LayoutVerticalType.WordArtVertical;
    }

    /// <summary>Tells whether every character stands upright in a cell of its own, one below the other.</summary>
    internal static bool IsStacked(LayoutVerticalType type)
    {
        return type is LayoutVerticalType.WordArtVertical or LayoutVerticalType.WordArtVerticalRtl;
    }

    /// <summary>Gives the clusters of an item with stacked characters the height of their cells as advance.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="clusters">The clusters; those from <paramref name="first"/> on belong to the item.</param>
    /// <param name="first">The index of the first cluster of the item.</param>
    /// <param name="cellHeight">The height of a cell in points.</param>
    internal static void StackCells(ItemizedParagraph paragraph, List<LayoutCluster> clusters, int first, float cellHeight)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(clusters);
        for (int i = first; i < clusters.Count; i++)
        {
            LayoutCluster cluster = clusters[i];
            if (!CharacterSpacing.IsInvisible(paragraph.Text.AsSpan(cluster.Start, cluster.Length)))
            {
                clusters[i] = cluster with { AdvancePt = cellHeight + cluster.SpacingPt };
            }
        }
    }

    /// <summary>Gets the height of a cell in points: the font height and some space above it.</summary>
    internal static double GetCellHeight(FontFace? face, double emSize, LayoutCompatibility profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var metrics = FaceLineMetrics.Get(face);
        return (metrics.Ascent + metrics.Descent) * emSize * profile.StackedCellHeight;
    }

    /// <summary>Gets how far the baseline of text that lies along the column is from the center line, when the font height is centered there.</summary>
    internal static double GetCenterToBaseline(LayoutItem item, float fontScale)
    {
        ArgumentNullException.ThrowIfNull(item);
        var metrics = FaceLineMetrics.Get(item.Face);
        return (metrics.Ascent - metrics.Descent) / 2 * item.Style.SizePt * fontScale;
    }

    /// <summary>Gets where the baseline of a character is below the top of its cell.</summary>
    internal static double GetCellBaseline(FontFace? face, double emSize, LayoutCompatibility profile)
    {
        return GetCellHeight(face, emSize, profile) - (FaceLineMetrics.Get(face).Descent * emSize);
    }
}
#pragma warning restore PSR003
