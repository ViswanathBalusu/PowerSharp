// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// A point of an animation in fractions of the slide: motion path coordinates and the points of motion behaviors (spec 20 section
/// 3.2, FR-ANI-068, FR-ANI-230). The values are <see cref="double"/> so that path strings round-trip at full precision.
/// </summary>
/// <remarks>
/// The point attributes of a file (<c>p:by</c>, <c>p:from</c>, <c>p:to</c> and <c>p:rCtr</c>, <c>CT_TLPoint</c>) are percentages in units of
/// 1/100,000, so that 12,500 is 12.5% of the slide, which is the fraction 0.125; <see cref="FromRatios(Ratio, Ratio)"/> and
/// <see cref="ToRatios"/> convert between the two. The text form (<see cref="ToString"/>) does not depend on the culture.
/// </remarks>
/// <param name="X">The position as a fraction of the slide width; 0.25 is a quarter of the width to the right.</param>
/// <param name="Y">The position as a fraction of the slide height; 0.25 is a quarter of the height down.</param>
public readonly record struct SlidePoint(double X, double Y)
{
    /// <summary>Gets the point at the origin, (0, 0). Equal to <see langword="default"/>.</summary>
    public static SlidePoint Zero => default;

    /// <summary>Gets a value indicating whether both coordinates are finite numbers; NaN and the infinities are not valid positions.</summary>
    public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y);

    /// <summary>Creates a point from the percentages of a file attribute pair.</summary>
    /// <param name="x">The horizontal position as a ratio of the slide width; <see cref="Ratio.One"/> is the whole width.</param>
    /// <param name="y">The vertical position as a ratio of the slide height; <see cref="Ratio.One"/> is the whole height.</param>
    /// <returns>The point, whose coordinates are the ratios as fractions.</returns>
    public static SlidePoint FromRatios(Ratio x, Ratio y)
    {
        return new SlidePoint(x.ToFraction(), y.ToFraction());
    }

    /// <summary>Returns the coordinates as the percentages of a file attribute pair, each rounded to the nearest 1/100,000 with ties away from zero.</summary>
    /// <returns>The horizontal and the vertical ratio.</returns>
    /// <exception cref="System.ArgumentOutOfRangeException">A coordinate is NaN or infinite, or does not fit in a ratio.</exception>
    public (Ratio X, Ratio Y) ToRatios()
    {
        return (Ratio.FromFraction(X), Ratio.FromFraction(Y));
    }

    /// <summary>Returns the point as <c>(x, y)</c> with the shortest digits that round-trip each coordinate, independent of the current culture.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"({X}, {Y})");
    }
}
