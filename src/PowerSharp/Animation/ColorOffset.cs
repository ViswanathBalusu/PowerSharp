// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// The offset that a color behavior adds to a color (<c>p:animClr/p:by</c>, spec 20 section 3.5, FR-ANI-065, SR-ANI-065): per channel of
/// the RGB color space (<see cref="RgbOffset"/>) or of the HSL color space (<see cref="HslOffset"/>), the two choices of the schema.
/// </summary>
/// <remarks>
/// The kinds are the two choices of the schema, so only the model of this library derives from this type. Both are immutable records
/// with value equality. The values are kept exactly as created or read: a channel may be negative to darken, and nothing is clamped
/// before the engine applies the offset.
/// </remarks>
[ModelHierarchy]
public abstract record ColorOffset
{
    private protected ColorOffset()
    {
    }
}

/// <summary>An offset in the RGB color space (<c>p:rgb@r</c>, <c>@g</c> and <c>@b</c>, <c>ST_FixedPercentage</c>).</summary>
/// <param name="Red">The change of the red channel as a ratio of the channel range; <see cref="Ratio.One"/> is the whole range.</param>
/// <param name="Green">The change of the green channel as a ratio of the channel range.</param>
/// <param name="Blue">The change of the blue channel as a ratio of the channel range.</param>
public sealed record RgbOffset(Ratio Red, Ratio Green, Ratio Blue) : ColorOffset;

/// <summary>An offset in the HSL color space (<c>p:hsl@h</c>, <c>@s</c> and <c>@l</c>).</summary>
/// <param name="Hue">The change of the hue (<c>ST_Angle</c>), which may be negative or span several turns.</param>
/// <param name="Saturation">The change of the saturation as a ratio of its range (<c>ST_FixedPercentage</c>).</param>
/// <param name="Luminance">The change of the luminance as a ratio of its range (<c>ST_FixedPercentage</c>).</param>
public sealed record HslOffset(Angle Hue, Ratio Saturation, Ratio Luminance) : ColorOffset;
