// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>What changes places when a slide is mirrored (FR-ANI-237).</summary>
public enum MirrorAxis
{
    /// <summary>Left and right change places, as for a deck in a language that is written from right to left.</summary>
    Horizontal = 0,

    /// <summary>Top and bottom change places.</summary>
    Vertical = 1,
}
