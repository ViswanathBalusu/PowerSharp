// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;

#pragma warning disable PSR003 // Lengths and angles are float points and radians of the display list (spec 03 section 4.5, IR-DLS-008), not Length values.
namespace PowerSharp.Graphics.Effects;

/// <summary>
/// A shadow cast inside the content (spec 03 section 4.5, FR-DLS-043): the inverse of the content's alpha, filled with a
/// color, blurred and offset along a direction, composited inside the content's alpha.
/// </summary>
public sealed record InnerShadowEffect : Effect
{
    /// <summary>Creates an inner shadow and validates every value.</summary>
    /// <param name="color">The shadow color, with straight alpha; its alpha is the opacity of the shadow and is in [0, 1].</param>
    /// <param name="blurRadius">The blur radius in page points; not negative.</param>
    /// <param name="distance">The offset of the shadow along <paramref name="direction"/> in page points; not negative.</param>
    /// <param name="direction">The direction of the offset in radians, from the positive x axis toward the positive y axis; finite.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside the range given for it.</exception>
    public InnerShadowEffect(ColorF color, float blurRadius, float distance, float direction)
    {
        EffectChecks.RequireColor(color, nameof(color));
        EffectChecks.RequireNonNegative(blurRadius, nameof(blurRadius));
        EffectChecks.RequireNonNegative(distance, nameof(distance));
        EffectChecks.RequireFinite(direction, nameof(direction));
        Color = color;
        BlurRadius = blurRadius;
        Distance = distance;
        Direction = direction;
    }

    /// <summary>Gets the shadow color, with straight alpha.</summary>
    public ColorF Color { get; }

    /// <summary>Gets the blur radius in page points.</summary>
    public float BlurRadius { get; }

    /// <summary>Gets the offset of the shadow in page points.</summary>
    public float Distance { get; }

    /// <summary>Gets the direction of the offset in radians, from the positive x axis toward the positive y axis.</summary>
    public float Direction { get; }

    /// <inheritdoc/>
    public override EffectKind Kind => EffectKind.InnerShadow;

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>InnerShadowEffect color (0, 0, 0, 0.5), blur 4, distance 3, direction 0.78</c>.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"InnerShadowEffect color {PaintChecks.Format(Color)}, blur {BlurRadius}, distance {Distance}, direction {Direction}");
    }
}
