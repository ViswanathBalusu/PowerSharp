// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// The kind of a <see cref="Paint"/>: one value for each sealed paint class (spec 03 section 4.3, FR-DLS-030).
/// </summary>
/// <remarks>
/// The numeric values are stable; they are stored in the binary encoding of the display list. <see cref="Solid"/> is zero so
/// that the default value is the simplest paint.
/// </remarks>
public enum PaintKind
{
    /// <summary>A single color: <see cref="SolidPaint"/>.</summary>
    Solid = 0,

    /// <summary>A gradient along an axis: <see cref="LinearGradientPaint"/>.</summary>
    LinearGradient = 1,

    /// <summary>A gradient between two circles: <see cref="RadialGradientPaint"/>.</summary>
    RadialGradient = 2,

    /// <summary>A gradient from a focus rectangle out to bounds: <see cref="RectGradientPaint"/>.</summary>
    RectGradient = 3,

    /// <summary>A gradient from a focus rectangle out to the boundary of a shape: <see cref="ShapeGradientPaint"/>.</summary>
    ShapeGradient = 4,

    /// <summary>A repeated tile of a sub-list or of an image: <see cref="PatternPaint"/>.</summary>
    Pattern = 5,

    /// <summary>An image that is placed or tiled: <see cref="ImagePaint"/>.</summary>
    Image = 6,

    /// <summary>A gradient that sweeps around a center by angle: <see cref="SweepGradientPaint"/>.</summary>
    SweepGradient = 7,
}
