// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// Digits that stand side by side in one cell of vertical text, for runs with <c>kumimoji</c> (FR-LYT-211). A longer run of digits takes several
/// cells; the profile says how many digits a cell has.
/// </summary>
internal static class TateChuYoko
{
    /// <summary>Tells whether a character can stand in a cell with others.</summary>
    internal static bool IsDigit(char c)
    {
        return char.IsAsciiDigit(c);
    }

    /// <summary>Joins the clusters of a run of digits to one cluster for each cell, which no line divides.</summary>
    /// <param name="clusters">The clusters; those from <paramref name="first"/> on are the digits, one for each cluster.</param>
    /// <param name="first">The index of the first digit.</param>
    /// <param name="cellHeight">The height of a cell in points.</param>
    /// <param name="max">The most digits of a cell.</param>
    internal static void JoinCells(List<LayoutCluster> clusters, int first, float cellHeight, int max)
    {
        int write = first;
        for (int read = first; read < clusters.Count; read += max)
        {
            int count = Math.Min(max, clusters.Count - read);
            LayoutCluster last = clusters[read + count - 1];
            clusters[write++] = clusters[read] with
            {
                Length = last.End - clusters[read].Start,
                GlyphCount = last.GlyphStart + last.GlyphCount - clusters[read].GlyphStart,
                AdvancePt = cellHeight,
                SpacingPt = 0,
            };
        }

        clusters.RemoveRange(write, clusters.Count - write);
    }

    /// <summary>Gets the height of a cell in points: what the line advances by.</summary>
    internal static double GetCellHeight(FontFace face, float emSize, LayoutCompatibility profile)
    {
        FontMetrics metrics = face.Metrics;
        int units = metrics.TypoAscender - metrics.TypoDescender + metrics.TypoLineGap;
        return profile.TateChuYokoCell == TateChuYokoCell.Em || units <= 0 ? emSize : (double)units * emSize / metrics.UnitsPerEm;
    }

    /// <summary>Gets where the baseline of the digits is below the top of their cell: the font height stands in the middle.</summary>
    internal static double GetBaseline(FontFace face, float emSize, double cellHeight)
    {
        var metrics = FaceLineMetrics.Get(face);
        return ((cellHeight - ((metrics.Ascent + metrics.Descent) * emSize)) / 2) + (metrics.Ascent * emSize);
    }
}
#pragma warning restore PSR003
