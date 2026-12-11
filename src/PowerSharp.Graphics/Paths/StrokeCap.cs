// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// The shape drawn at the open ends of a stroked subpath, and at the ends of every dash when
/// <see cref="StrokeStyle.CapsOnDashes"/> is true (spec 03 section 4.4, FR-DLS-026).
/// </summary>
/// <remarks>The numeric values are stable; they are written to the binary display-list encoding and hashed by resource interning.</remarks>
public enum StrokeCap
{
    /// <summary>The stroke ends exactly at the end point (SVG <c>butt</c>). A zero-length subpath draws nothing.</summary>
    Flat = 0,

    /// <summary>The stroke extends half the width beyond the end point with a square end. A zero-length subpath draws an axis-aligned square.</summary>
    Square = 1,

    /// <summary>The stroke ends in a half circle of half the width around the end point. A zero-length subpath draws a circle.</summary>
    Round = 2,
}
