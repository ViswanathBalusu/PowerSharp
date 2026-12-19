// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>Which rectangle <see cref="Shape.GetSlideBounds"/> measures (spec 09 sections 3.4 and 6.3, FR-SHP-056).</summary>
/// <remarks>The kinds are measured from the transform of the shape (<c>a:xfrm</c>, ECMA-376 Part 1 §20.1.7.6) and of every group around it.</remarks>
public enum BoundsKind
{
    /// <summary>
    /// The unrotated frame on the slide: the local box of the shape, scaled by the groups around it, placed upright and unflipped
    /// about the point where the center of the shape lies. This is the position and size an editor shows for the shape.
    /// </summary>
    Frame = 0,

    /// <summary>The smallest upright rectangle that contains the frame after every rotation and flip, of the shape and of its groups.</summary>
    RotatedFrame = 1,

    /// <summary>
    /// <see cref="RotatedFrame"/> extended by what the shape draws outside its frame: the width of its line, arrowheads and effects,
    /// as far as a component that measures them is present; the same as <see cref="RotatedFrame"/> when none is.
    /// </summary>
    Visual = 2,
}
