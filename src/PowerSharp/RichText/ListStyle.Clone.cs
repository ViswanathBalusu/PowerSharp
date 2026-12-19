// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

// The clone of a list style (T11.29.02, FR-TXT-010).
public sealed partial class ListStyle
{
    /// <summary>
    /// Creates a detached deep copy: the default level, every declared level and the preserved content of the list style, which the copy
    /// owns, so that no node is shared with this list style.
    /// </summary>
    /// <param name="map">What the copy translates for another part or presentation, or <see langword="null"/> to copy as it is.</param>
    /// <returns>The copy, which has no owner.</returns>
    internal ListStyle Clone(TextCloneMap? map)
    {
        var copy = new ListStyle();
        copy.CopyFrom(this, map);
        return copy;
    }

    /// <summary>
    /// Makes this list style, which declares nothing yet and has not been handed out (the list style of a body that is being cloned), hold
    /// deep copies of the levels and preserved content of <paramref name="source"/>. Records nothing, as for any node being built.
    /// </summary>
    /// <param name="source">The list style to copy.</param>
    /// <param name="map">What the copy translates, or <see langword="null"/> to copy as it is.</param>
    internal void CopyFrom(ListStyle source, TextCloneMap? map)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source._defaultLevel is { } defaultLevel)
        {
            _ = SetChild(ref _defaultLevel, TextCloning.CloneParagraphProperties(defaultLevel, map));
        }

        for (int level = 0; level < LevelCount; level++)
        {
            if (source._levels[level] is { } declared)
            {
                _ = SetChildAt(_levels, level, TextCloning.CloneParagraphProperties(declared, map));
            }
        }

        TextCloning.CopyPreserved(source, this, map);
    }
}
