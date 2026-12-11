// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The orientation of a placeholder (<c>p:ph@orient</c>, <c>ST_Direction</c> of ECMA-376 part 1 section 19.7, spec 07 section
/// 4.6, FR-DOM-100, SR-DOM-032). The default is <see cref="Horizontal"/>.
/// </summary>
public enum PlaceholderOrientation
{
    /// <summary>The placeholder is laid out horizontally (<c>horz</c>).</summary>
    Horizontal = 0,

    /// <summary>The placeholder is laid out vertically (<c>vert</c>).</summary>
    Vertical = 1,
}
