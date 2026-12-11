// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The orientation of a slide size (spec 07 FR-DOM-080). It is derived from the width and height, never stored:
/// <see cref="SlideSize.Orientation"/> is <see cref="Portrait"/> when the height exceeds the width.
/// </summary>
public enum SlideOrientation
{
    /// <summary>The width is at least the height; a square size is landscape.</summary>
    Landscape,

    /// <summary>The height exceeds the width.</summary>
    Portrait,
}
