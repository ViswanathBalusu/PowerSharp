// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Shapes;

/// <summary>How <see cref="Shape.HitTest"/> tells whether a point is on a shape (FR-SHP-057).</summary>
/// <remarks>Hit testing reads the frame of <c>a:xfrm</c> and the paths of <c>a:prstGeom</c> or <c>a:custGeom</c> (ECMA-376 Part 1, DrawingML); it stores nothing.</remarks>
public sealed record HitTestOptions
{
    /// <summary>Gets the options that apply when none are given.</summary>
    public static HitTestOptions Default { get; } = new();

    /// <summary>Gets the width that a thinner line counts as having, so that it can be hit; 3 points by default. A negative value counts as 0.</summary>
    public Length MinimumLineWidth { get; init; } = Length.FromPoints(3);

    /// <summary>
    /// Gets a value indicating whether the inside of a shape without a fill is missed, as by a click in PowerPoint. By default the area that a fill would
    /// have is hit whether or not there is one.
    /// </summary>
    public bool RequiresVisibleFill { get; init; }
}
