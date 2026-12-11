// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// The rule that decides which points are inside a path for filling, clipping and hit testing (spec 03 section 4.2,
/// FR-DLS-020; SVG 1.1 §11.3, ISO 32000-2 §8.5.3.3).
/// </summary>
/// <remarks>The numeric values are stable; they are stored in display-list commands and in the binary encoding.</remarks>
public enum FillRule
{
    /// <summary>A point is inside when the winding number of the path around it is not zero. The default.</summary>
    NonZero = 0,

    /// <summary>A point is inside when a ray from it crosses the path an odd number of times.</summary>
    EvenOdd = 1,
}
