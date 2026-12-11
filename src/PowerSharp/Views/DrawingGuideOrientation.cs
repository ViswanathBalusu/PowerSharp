// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The orientation of a drawing guide (<c>orient</c> of <c>p:guide</c> and <c>p15:guide</c>, <c>ST_Direction</c> of ECMA-376
/// part 1 section 19.7, spec 07 section 4.13, FR-DOM-245). A vertical guide is a vertical line, so its position is a
/// distance from the left edge of the slide; the schema default is <see cref="Vertical"/>.
/// </summary>
public enum DrawingGuideOrientation
{
    /// <summary>A vertical line at a distance from the left edge (<c>vert</c>).</summary>
    Vertical = 0,

    /// <summary>A horizontal line at a distance from the top edge (<c>horz</c>).</summary>
    Horizontal = 1,
}
