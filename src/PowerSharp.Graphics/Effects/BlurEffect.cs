// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

#pragma warning disable PSR003 // Lengths are float points of the display list (spec 03 section 4.5, IR-DLS-008), not Length values.
namespace PowerSharp.Graphics.Effects;

/// <summary>
/// A Gaussian blur of the content (spec 03 section 4.5, FR-DLS-043), with sigma = radius / 2 evaluated to 3 sigma.
/// </summary>
public sealed record BlurEffect : Effect
{
    /// <summary>Creates a blur and validates the radius.</summary>
    /// <param name="radius">The blur radius in page points; not negative.</param>
    /// <param name="growBounds"><see langword="true"/> when the blurred result may extend beyond the content bounds (the bounds of the layer grow by 3 sigma); <see langword="false"/> when it is clipped to them.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="radius"/> is negative, NaN or infinite.</exception>
    public BlurEffect(float radius, bool growBounds)
    {
        EffectChecks.RequireNonNegative(radius, nameof(radius));
        Radius = radius;
        GrowBounds = growBounds;
    }

    /// <summary>Gets the blur radius in page points.</summary>
    public float Radius { get; }

    /// <summary>Gets a value that tells whether the blurred result extends beyond the content bounds.</summary>
    public bool GrowBounds { get; }

    /// <inheritdoc/>
    public override EffectKind Kind => EffectKind.Blur;

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>BlurEffect radius 6, grow True</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"BlurEffect radius {Radius}, grow {GrowBounds}");
    }
}
