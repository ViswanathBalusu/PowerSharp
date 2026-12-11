// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics.Paints;

/// <summary>A single color (spec 03 section 4.3, FR-DLS-030).</summary>
/// <remarks>The color has straight alpha, like every <see cref="ColorF"/> of the display list; backends premultiply it themselves.</remarks>
public sealed class SolidPaint : Paint
{
    /// <summary>Creates a solid paint.</summary>
    /// <param name="color">The color, with straight alpha. Components outside [0, 1] are kept as given.</param>
    /// <exception cref="ArgumentOutOfRangeException">A component of <paramref name="color"/> is NaN or infinite.</exception>
    public SolidPaint(ColorF color)
    {
        PaintChecks.RequireFinite(color, nameof(color));
        Color = color;
    }

    /// <summary>Gets the color, with straight alpha.</summary>
    public ColorF Color { get; }

    /// <inheritdoc/>
    public override PaintKind Kind => PaintKind.Solid;

    /// <inheritdoc/>
    public override bool Equals(Paint? other)
    {
        return other is SolidPaint paint && (ReferenceEquals(this, paint) || Color.Equals(paint.Color));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(PaintKind.Solid, Color);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return "SolidPaint " + PaintChecks.Format(Color);
    }
}
