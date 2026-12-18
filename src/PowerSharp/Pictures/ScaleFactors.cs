// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Pictures;

/// <summary>
/// A horizontal and a vertical scale as <see cref="Ratio"/> values (100,000 is 100 percent): the size of a picture frame
/// relative to the natural size of the visible part of its image (spec 14 section 3.3, FR-IMG-006). The default value is
/// zero on both axes; <see cref="Identity"/> is 100 percent on both.
/// </summary>
/// <param name="Width">The horizontal scale.</param>
/// <param name="Height">The vertical scale.</param>
public readonly record struct ScaleFactors(Ratio Width, Ratio Height)
{
    /// <summary>The scale of 100 percent on both axes: the picture is shown at its natural size.</summary>
    public static readonly ScaleFactors Identity = new(Ratio.One, Ratio.One);
}
