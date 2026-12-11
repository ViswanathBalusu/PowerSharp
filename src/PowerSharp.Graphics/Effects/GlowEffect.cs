// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;

#pragma warning disable PSR003 // Lengths are float points of the display list (spec 03 section 4.5, IR-DLS-008), not Length values.
namespace PowerSharp.Graphics.Effects;

/// <summary>
/// A colored halo around the content (spec 03 section 4.5, FR-DLS-043): the content's alpha grown by the radius, filled with
/// a color, blurred and drawn below the content.
/// </summary>
public sealed record GlowEffect : Effect
{
    /// <summary>Creates a glow and validates every value.</summary>
    /// <param name="color">The glow color, with straight alpha; its alpha is the opacity of the glow and is in [0, 1].</param>
    /// <param name="radius">The radius in page points by which the glow extends beyond the content; not negative.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside the range given for it.</exception>
    public GlowEffect(ColorF color, float radius)
    {
        EffectChecks.RequireColor(color, nameof(color));
        EffectChecks.RequireNonNegative(radius, nameof(radius));
        Color = color;
        Radius = radius;
    }

    /// <summary>Gets the glow color, with straight alpha.</summary>
    public ColorF Color { get; }

    /// <summary>Gets the radius in page points by which the glow extends beyond the content.</summary>
    public float Radius { get; }

    /// <inheritdoc/>
    public override EffectKind Kind => EffectKind.Glow;

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>GlowEffect color (1, 0.5, 0, 0.4), radius 8</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"GlowEffect color {PaintChecks.Format(Color)}, radius {Radius}");
    }
}
