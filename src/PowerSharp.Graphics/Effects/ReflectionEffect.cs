// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

#pragma warning disable PSR003 // Lengths and angles are float points and radians of the display list (spec 03 section 4.5, IR-DLS-008), not Length values.
namespace PowerSharp.Graphics.Effects;

/// <summary>
/// A mirrored, fading copy of the content (spec 03 section 4.5, FR-DLS-043): the content scaled and skewed about an alignment
/// anchor of the content bounds, offset along a direction, blurred, and multiplied by a linear alpha ramp along the fade
/// direction; drawn below the content.
/// </summary>
/// <remarks>
/// The defaults of the optional arguments are those of the DrawingML <c>a:reflection</c> element: scale 1, skew 0, alignment
/// <see cref="EffectAlignment.Bottom"/> and rotation with the shape; a mirrored reflection is expressed with a negative
/// <see cref="ScaleY"/> (DrawingML presets use -1). The ramp goes from <see cref="StartOpacity"/> at <see cref="StartPosition"/>
/// to <see cref="EndOpacity"/> at <see cref="EndPosition"/>, where the positions are fractions of the reflection's extent
/// along <see cref="FadeDirection"/>; no order of the two positions is required.
/// </remarks>
public sealed record ReflectionEffect : Effect
{
    /// <summary>Creates a reflection and validates every value.</summary>
    /// <param name="blurRadius">The blur radius in page points; not negative.</param>
    /// <param name="startOpacity">The opacity of the reflection at <paramref name="startPosition"/>, in [0, 1].</param>
    /// <param name="endOpacity">The opacity of the reflection at <paramref name="endPosition"/>, in [0, 1].</param>
    /// <param name="startPosition">The position of the start of the alpha ramp as a fraction of the extent, in [0, 1].</param>
    /// <param name="endPosition">The position of the end of the alpha ramp as a fraction of the extent, in [0, 1].</param>
    /// <param name="distance">The offset of the reflection along <paramref name="direction"/> in page points; not negative.</param>
    /// <param name="direction">The direction of the offset in radians, from the positive x axis toward the positive y axis; finite.</param>
    /// <param name="fadeDirection">The direction of the alpha ramp in radians, from the positive x axis toward the positive y axis; finite.</param>
    /// <param name="scaleX">The horizontal scale factor about the anchor; finite and not zero.</param>
    /// <param name="scaleY">The vertical scale factor about the anchor; finite and not zero, negative to mirror.</param>
    /// <param name="skewX">The horizontal skew angle in radians; finite.</param>
    /// <param name="skewY">The vertical skew angle in radians; finite.</param>
    /// <param name="alignment">The anchor of scale and skew on the content bounds.</param>
    /// <param name="rotateWithShape"><see langword="true"/> when the reflection rotates with the shape it belongs to.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside the range given for it, or <paramref name="alignment"/> is not defined.</exception>
    public ReflectionEffect(
        float blurRadius,
        float startOpacity,
        float endOpacity,
        float startPosition,
        float endPosition,
        float distance,
        float direction,
        float fadeDirection,
        float scaleX = 1f,
        float scaleY = 1f,
        float skewX = 0f,
        float skewY = 0f,
        EffectAlignment alignment = EffectAlignment.Bottom,
        bool rotateWithShape = true)
    {
        EffectChecks.RequireNonNegative(blurRadius, nameof(blurRadius));
        EffectChecks.RequireUnit(startOpacity, nameof(startOpacity));
        EffectChecks.RequireUnit(endOpacity, nameof(endOpacity));
        EffectChecks.RequireUnit(startPosition, nameof(startPosition));
        EffectChecks.RequireUnit(endPosition, nameof(endPosition));
        EffectChecks.RequireNonNegative(distance, nameof(distance));
        EffectChecks.RequireFinite(direction, nameof(direction));
        EffectChecks.RequireFinite(fadeDirection, nameof(fadeDirection));
        EffectChecks.RequireNonZero(scaleX, nameof(scaleX));
        EffectChecks.RequireNonZero(scaleY, nameof(scaleY));
        EffectChecks.RequireFinite(skewX, nameof(skewX));
        EffectChecks.RequireFinite(skewY, nameof(skewY));
        EffectChecks.RequireDefined(alignment, nameof(alignment));
        BlurRadius = blurRadius;
        StartOpacity = startOpacity;
        EndOpacity = endOpacity;
        StartPosition = startPosition;
        EndPosition = endPosition;
        Distance = distance;
        Direction = direction;
        FadeDirection = fadeDirection;
        ScaleX = scaleX;
        ScaleY = scaleY;
        SkewX = skewX;
        SkewY = skewY;
        Alignment = alignment;
        RotateWithShape = rotateWithShape;
    }

    /// <summary>Gets the blur radius in page points.</summary>
    public float BlurRadius { get; }

    /// <summary>Gets the opacity of the reflection at <see cref="StartPosition"/>.</summary>
    public float StartOpacity { get; }

    /// <summary>Gets the opacity of the reflection at <see cref="EndPosition"/>.</summary>
    public float EndOpacity { get; }

    /// <summary>Gets the position of the start of the alpha ramp as a fraction of the extent.</summary>
    public float StartPosition { get; }

    /// <summary>Gets the position of the end of the alpha ramp as a fraction of the extent.</summary>
    public float EndPosition { get; }

    /// <summary>Gets the offset of the reflection in page points.</summary>
    public float Distance { get; }

    /// <summary>Gets the direction of the offset in radians, from the positive x axis toward the positive y axis.</summary>
    public float Direction { get; }

    /// <summary>Gets the direction of the alpha ramp in radians, from the positive x axis toward the positive y axis.</summary>
    public float FadeDirection { get; }

    /// <summary>Gets the horizontal scale factor about the anchor.</summary>
    public float ScaleX { get; }

    /// <summary>Gets the vertical scale factor about the anchor; negative when the reflection is mirrored.</summary>
    public float ScaleY { get; }

    /// <summary>Gets the horizontal skew angle in radians.</summary>
    public float SkewX { get; }

    /// <summary>Gets the vertical skew angle in radians.</summary>
    public float SkewY { get; }

    /// <summary>Gets the anchor of scale and skew on the content bounds.</summary>
    public EffectAlignment Alignment { get; }

    /// <summary>Gets a value that tells whether the reflection rotates with the shape it belongs to.</summary>
    public bool RotateWithShape { get; }

    /// <inheritdoc/>
    public override EffectKind Kind => EffectKind.Reflection;

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>ReflectionEffect blur 0.5, opacity 0.5 to 0, position 0 to 0.9, distance 0, direction 0, fade 1.57, scale (1, -1), skew (0, 0), Bottom, rotate True</c>.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"ReflectionEffect blur {BlurRadius}, opacity {StartOpacity} to {EndOpacity}, position {StartPosition} to {EndPosition}, distance {Distance}, direction {Direction}, fade {FadeDirection}, scale ({ScaleX}, {ScaleY}), skew ({SkewX}, {SkewY}), {Alignment}, rotate {RotateWithShape}");
    }
}
