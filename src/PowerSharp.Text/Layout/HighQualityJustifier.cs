// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Unicode;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// Lets the letters of a justified line take a part of its space (FR-LYT-204), so that the spaces between the words stay narrower. Space that is left
/// when the letters have reached their bounds goes to the gaps of <see cref="Justifier"/>.
/// </summary>
internal static class HighQualityJustifier
{
    /// <summary>How much a word space grows before the letters help, as a part of its width: the stretch with which <see cref="LineBreakingMode.Optimal"/> judges a line.</summary>
    internal const double SpaceStretch = 0.5;

    /// <summary>How much the advance of a glyph grows at most, as a part of it.</summary>
    internal const double MaxAdvanceStretch = 0.02;

    /// <summary>How much the space between two letters grows at most, in em.</summary>
    internal const double MaxLetterSpacingEm = 0.03;

    /// <summary>Computes the space that the letters of a line take.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="start">The first cluster that may move.</param>
    /// <param name="end">The index after the last cluster of the content.</param>
    /// <param name="wanted">The space to take in points.</param>
    /// <param name="spaces">Receives the space after each cluster, from <paramref name="start"/> on.</param>
    /// <returns>The space that is taken, at most <paramref name="wanted"/>.</returns>
    internal static double Take(BrokenParagraph paragraph, int start, int end, double wanted, Span<double> spaces)
    {
        spaces.Clear();
        if (wanted <= 0)
        {
            return 0;
        }

        // Space goes between two letters of a word only: after its last letter it would widen the gap between the words.
        double most = 0;
        int letter = -1;
        for (int i = start; i < end; i++)
        {
            LayoutCluster cluster = paragraph.Clusters[i];
            LayoutItem item = paragraph.Paragraph.Items[cluster.ItemIndex];
            if (cluster.Kind == LayoutClusterKind.Text && CharacterSpacing.IsInvisible(paragraph.Paragraph.Text.AsSpan(cluster.Start, cluster.Length)))
            {
                continue;
            }

            if (!IsLetter(paragraph, cluster, item))
            {
                letter = -1;
                continue;
            }

            if (letter >= 0)
            {
                LayoutCluster before = paragraph.Clusters[letter];
                double em = paragraph.Paragraph.Items[before.ItemIndex].GetEmSize(paragraph.FontScale);
                double space = (Math.Max(0, before.AdvancePt - before.SpacingPt) * MaxAdvanceStretch) + (em * MaxLetterSpacingEm);
                spaces[letter - start] = space;
                most += space;
            }

            letter = i;
        }

        if (most <= wanted)
        {
            return most;
        }

        double part = wanted / most;
        foreach (ref double space in spaces)
        {
            space *= part;
        }

        return wanted;
    }

    /// <summary>Tells whether space may stand beside a cluster: not in scripts whose letters join, and not in the cells of vertical text.</summary>
    private static bool IsLetter(BrokenParagraph paragraph, LayoutCluster cluster, LayoutItem item)
    {
        return Justifier.IsPlainText(paragraph, cluster)
            && item.Orientation is LayoutItemOrientation.Horizontal or LayoutItemOrientation.Sideways
            && item.Script is UnicodeScript.Latin or UnicodeScript.Greek or UnicodeScript.Cyrillic or UnicodeScript.Armenian or UnicodeScript.Georgian or UnicodeScript.Common or UnicodeScript.Inherited;
    }
}
#pragma warning restore PSR003
