// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

/// <summary>
/// Character spacing (<c>spc</c>, chapter 12 section 6.11.3, FR-LYT-193): the space after every cluster of a run, its last one included.
/// White space that hangs at the end of a line is not part of the width of the line, so its spacing is not either.
/// </summary>
internal static class CharacterSpacing
{
    /// <summary>Gets the space after a cluster in points.</summary>
    /// <param name="item">The item of the cluster.</param>
    /// <param name="cluster">The text of the cluster. A cluster of several characters, such as a ligature that the script requires, has one space.</param>
    /// <param name="fontScale">The font scale of the autofit.</param>
    /// <returns>The space; 0 for tabs, line breaks, objects and characters that never show.</returns>
    internal static float Get(LayoutItem item, ReadOnlySpan<char> cluster, float fontScale)
    {
        if (item.Kind != LayoutItemKind.Text || item.Style.SpacingPt == 0 || IsInvisible(cluster))
        {
            return 0;
        }

        return item.Style.SpacingPt * fontScale;
    }

    private static bool IsInvisible(ReadOnlySpan<char> cluster)
    {
        for (int i = 0; i < cluster.Length;)
        {
            if (!CoreUnicode.IsDefaultIgnorableCodePoint(GraphemeEnumerator.Decode(cluster, i, out int length)))
            {
                return false;
            }

            i += length;
        }

        return true;
    }
}