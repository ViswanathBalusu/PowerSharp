// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;

#pragma warning disable PSR003 // Lengths and angles are float points and radians of the display list (spec 03 section 4.5, IR-DLS-008), not Length values.
namespace PowerSharp.Graphics.Effects;

/// <summary>
/// A shadow cast outside the content (spec 03 section 4.5, FR-DLS-043): the content's alpha, filled with a color, blurred,
/// scaled and skewed about an alignment anchor of the content bounds and offset along a direction, drawn below the content.
/// </summary>
/// <remarks>
/// The defaults of the optional arguments are those of the DrawingML <c>a:outerShdw</c> element: scale 1, skew 0, alignment
/// <see cref="EffectAlignment.Bottom"/> and rotation with the shape. The blur radius is the radius of a Gaussian blur with
/// sigma = radius / 2. Scale factors may be negative and mirror the shadow; skew angles are radians.
/// </remarks>
public sealed record OuterShadowEffect : Effect
{
    /// <summary>Creates an outer shadow and validates every value.</summary>
    /// <param name="color">The shadow color, with straight alpha; its alpha is the opacity of the shadow and is in [0, 1].</param>
    /// <param name="blurRadius">The blur radius in page points; not negative, 0 for a hard shadow.</param>
    /// <param name="distance">The offset of the shadow along <paramref name="direction"/> in page points; not negative.</param>
    /// <param name="direction">The direction of the offset in radians, from the positive x axis toward the positive y axis; finite.</param>
    /// <param name="scaleX">The horizontal scale factor about the anchor; finite and not zero.</param>
    /// <param name="scaleY">The vertical scale factor about the anchor; finite and not zero.</param>
    /// <param name="skewX">The horizontal skew angle in radians; finite.</param>
    /// <param name="skewY">The vertical skew angle in radians; finite.</param>
    /// <param name="alignment">The anchor of scale and skew on the content bounds.</param>
    /// <param name="rotateWithShape"><see langword="true"/> when the shadow rotates with the shape it belongs to.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside the range given for it, or <paramref name="alignment"/> is not defined.</exception>
    public OuterShadowEffect(
        ColorF color,
        float blurRadius,
        float distance,
        float direction,
        float scaleX = 1f,
        float scaleY = 1f,
        float skewX = 0f,
        float skewY = 0f,
        EffectAlignment alignment = EffectAlignment.Bottom,
        bool rotateWithShape = true)
    {
        EffectChecks.RequireColor(color, nameof(color));
        EffectChecks.RequireNonNegative(blurRadius, nameof(blurRadius));
        EffectChecks.RequireNonNegative(distance, nameof(distance));
        EffectChecks.RequireFinite(direction, nameof(direction));
        EffectChecks.RequireNonZero(scaleX, nameof(scaleX));
        EffectChecks.RequireNonZero(scaleY, nameof(scaleY));
        EffectChecks.RequireFinite(skewX, nameof(skewX));
        EffectChecks.RequireFinite(skewY, nameof(skewY));
        EffectChecks.RequireDefined(alignment, nameof(alignment));
        Color = color;
        BlurRadius = blurRadius;
        Distance = distance;
        Direction = direction;
        ScaleX = scaleX;
        ScaleY = scaleY;
        SkewX = skewX;
        SkewY = skewY;
        Alignment = alignment;
        RotateWithShape = rotateWithShape;
    }

    /// <summary>Gets the shadow color, with straight alpha.</summary>
    public ColorF Color { get; }

    /// <summary>Gets the blur radius in page points.</summary>
    public float BlurRadius { get; }

    /// <summary>Gets the offset of the shadow in page points.</summary>
    public float Distance { get; }

    /// <summary>Gets the direction of the offset in radians, from the positive x axis toward the positive y axis.</summary>
    public float Direction { get; }

    /// <summary>Gets the horizontal scale factor about the anchor.</summary>
    public float ScaleX { get; }

    /// <summary>Gets the vertical scale factor about the anchor.</summary>
    public float ScaleY { get; }

    /// <summary>Gets the horizontal skew angle in radians.</summary>
    public float SkewX { get; }

    /// <summary>Gets the vertical skew angle in radians.</summary>
    public float SkewY { get; }

    /// <summary>Gets the anchor of scale and skew on the content bounds.</summary>
    public EffectAlignment Alignment { get; }

    /// <summary>Gets a value that tells whether the shadow rotates with the shape it belongs to.</summary>
    public bool RotateWithShape { get; }

    /// <inheritdoc/>
    public override EffectKind Kind => EffectKind.OuterShadow;

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>OuterShadowEffect color (0, 0, 0, 0.5), blur 4, distance 3, direction 0.78, scale (1, 1), skew (0, 0), Bottom, rotate True</c>.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"OuterShadowEffect color {PaintChecks.Format(Color)}, blur {BlurRadius}, distance {Distance}, direction {Direction}, scale ({ScaleX}, {ScaleY}), skew ({SkewX}, {SkewY}), {Alignment}, rotate {RotateWithShape}");
    }
}
