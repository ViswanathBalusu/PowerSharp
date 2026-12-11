// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paths;

/// <summary>The shape drawn where two segments of a stroked subpath meet (spec 03 section 4.4, FR-DLS-026).</summary>
/// <remarks>The numeric values are stable; they are written to the binary display-list encoding and hashed by resource interning.</remarks>
public enum StrokeJoin
{
    /// <summary>
    /// The outer edges are extended until they meet; when the ratio 1 / sin(θ / 2) of the miter length to the stroke width
    /// exceeds <see cref="StrokeStyle.MiterLimit"/>, the join is drawn as <see cref="Bevel"/> instead.
    /// </summary>
    Miter = 0,

    /// <summary>A circular arc of half the stroke width around the join point.</summary>
    Round = 1,

    /// <summary>The outer corners are connected by a straight line.</summary>
    Bevel = 2,
}
