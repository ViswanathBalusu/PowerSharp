// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>
/// One shadow of a preset shadow, relative to the distance, direction and color of the <c>a:prstShdw</c> element. The blur radius is
/// always zero, the vertical skew is always zero and the shadow never rotates with the shape, so they are not members.
/// </summary>
/// <param name="DistanceFactor">The offset as a multiple of the element's distance; a negative factor points against the element's direction.</param>
/// <param name="ScaleX">The horizontal scale in 1/100,000.</param>
/// <param name="ScaleY">The vertical scale in 1/100,000; a negative scale mirrors the shadow.</param>
/// <param name="SkewX">The horizontal skew in 1/60,000 degree.</param>
/// <param name="Alignment">The anchor of scale and skew.</param>
/// <param name="IsLightened">Whether the shadow has the lightened color of the second copy instead of the element's color.</param>
/// <remarks>Maps to <c>a:prstShdw</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal readonly record struct PresetShadowLayer(int DistanceFactor, int ScaleX, int ScaleY, int SkewX, RectAlignment Alignment, bool IsLightened);

/// <summary>
/// The team-authored expansion of the 20 preset shadows into outer shadows (FR-FMT-123, spec 10 section 6.13, ADR-0006 section 4). The
/// element supplies distance (default 0), direction (default 0) and color; the table supplies everything else.
/// </summary>
/// <remarks>
/// <para>
/// Measured on 2026-12-18 with PowerPoint 16.0 build 20625 (32-bit, Office Home &amp; Business 2019) from a deck the team wrote
/// (<c>tools/corpus-decks/GeneratePresetShadowDeck.cs</c>). PowerPoint keeps <c>a:prstShdw</c> on save and draws it. The scales, the
/// shear and the anchors were fitted to the edges of red shadows of two rectangles of different proportions (60 by 30 and 40 by 80 pt, at 4
/// pixels per point), then each preset was rendered beside its expansion at 4 pixels per point.
/// </para>
/// <para>
/// Residual error: the presets with one shadow are equal to their expansion in every pixel of every case (offset, turned by 30 and 70 degrees,
/// flipped, outlined, half-transparent fill). The presets with two shadows (<c>shdw13</c>, <c>shdw17</c>, <c>shdw18</c>) are equal in every
/// pixel where all edges lie on pixel boundaries; with slanted edges up to 0.9 percent of the pixels differ, by at most 60 of 255, all on
/// the shape's own outline, because the reference draws the shape twice to carry two <c>a:outerShdw</c> elements. The lightened color
/// can differ by 1 of 255 when the element's color has transforms: PowerPoint rounds the resolved color to 8 bits before it lightens it.
/// </para>
/// <para>
/// What the renders cannot settle: the skew is the angle whose tangent is cos 30 degrees, confirmed to 0.002 degree; the alignment of a shadow that is
/// neither scaled nor mirrored, and the horizontal half of the alignment of a shadow with full width, have no visible effect and are the
/// schema default <see cref="RectAlignment.Bottom"/>. Presets with the same row draw the same pixels.
/// </para>
/// </remarks>
internal static class PresetShadowTable
{
    private const int Full = 100_000;
    private const int Half = 50_000;

    // atan(cos 30 degrees) = 40.893395 degrees: the sheared edge of shdw3 moves by 0.8660 of the shape's height.
    private const int Skew = 2_453_604;

    private static readonly PresetShadowLayer s_drop = new(1, Full, Full, 0, RectAlignment.Bottom, IsLightened: false);

    private static readonly PresetShadowLayer[] s_single = [s_drop];
    private static readonly PresetShadowLayer[] s_backLeft = [s_drop with { ScaleY = Half, SkewX = Skew }];
    private static readonly PresetShadowLayer[] s_backRight = [s_drop with { ScaleY = Half, SkewX = -Skew }];
    private static readonly PresetShadowLayer[] s_frontLeft = [s_drop with { ScaleY = -Half, SkewX = Skew }];
    private static readonly PresetShadowLayer[] s_frontRight = [s_drop with { ScaleY = -Half, SkewX = -Skew }];

    // The lightened copy on the opposite side of the shape.
    private static readonly PresetShadowLayer[] s_opposite = [s_drop with { DistanceFactor = -1, IsLightened = true }, s_drop];

    // Indexed by PresetShadowKind; the layers of a preset are in drawing order, the rear one first.
    private static readonly PresetShadowLayer[][] s_layers =
    [
        /* shdw1  */ s_single,
        /* shdw2  */ s_single,
        /* shdw3  */ s_backLeft,
        /* shdw4  */ s_backRight,
        /* shdw5  */ s_single,
        /* shdw6  */ s_single,
        /* shdw7  */ s_frontLeft,
        /* shdw8  */ s_frontRight,
        /* shdw9  */ [s_drop with { ScaleX = 75_000, ScaleY = 75_000, Alignment = RectAlignment.TopLeft }],
        /* shdw10 */ [s_drop with { ScaleX = 125_000, ScaleY = 125_000, Alignment = RectAlignment.BottomRight }],
        /* shdw11 */ s_backLeft,
        /* shdw12 */ s_backRight,
        /* shdw13 */ [s_drop with { DistanceFactor = 2, IsLightened = true }, s_drop],
        /* shdw14 */ s_single,
        /* shdw15 */ s_frontLeft,
        /* shdw16 */ s_frontRight,
        /* shdw17 */ s_opposite,
        /* shdw18 */ s_opposite,
        /* shdw19 */ [s_drop with { ScaleY = Half }],
        /* shdw20 */ [s_drop with { ScaleY = -Full }],
    ];

    // The lightened copy has 102 (40 percent of 255) added to each 8-bit sRGB component of the resolved color, clamped to 255; alpha stays. The offset
    // transforms work in linear light, so gamma and invGamma around them make the sum one of encoded components. PowerPoint draws this
    // chain exactly like the second copy of shdw13 (checked with seven colors, with scheme, lumMod, shade and alpha among them).
    private static readonly ColorTransform[] s_lighten =
    [
        ColorTransform.Gamma(),
        ColorTransform.RedOffset(new Ratio(40_000)),
        ColorTransform.GreenOffset(new Ratio(40_000)),
        ColorTransform.BlueOffset(new Ratio(40_000)),
        ColorTransform.InverseGamma(),
    ];

    /// <summary>Gets the table row of a preset: its shadows in drawing order, the rear one first.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns>One or two shadows; none for <see cref="PresetShadowKind.Unknown"/> and undefined values.</returns>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    internal static ReadOnlySpan<PresetShadowLayer> GetLayers(PresetShadowKind preset)
    {
        return (uint)preset < (uint)s_layers.Length ? s_layers[(int)preset] : [];
    }

    /// <summary>Expands a preset shadow into the outer shadows that draw it, with the distance, direction and color of the element applied.</summary>
    /// <param name="shadow">The preset shadow.</param>
    /// <returns>
    /// One or two outer shadows in drawing order, the rear one first. Empty for <see cref="PresetShadowKind.Unknown"/>, which has no
    /// definition. A shadow with distance 0 is still visible when it is scaled, skewed or behind a transparent fill.
    /// </returns>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    internal static IReadOnlyList<OuterShadow> Expand(PresetShadow shadow)
    {
        ArgumentNullException.ThrowIfNull(shadow);
        ReadOnlySpan<PresetShadowLayer> layers = GetLayers(shadow.Preset);
        var result = new OuterShadow[layers.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            PresetShadowLayer layer = layers[i];
            result[i] = new OuterShadow(
                layer.IsLightened ? shadow.Color.WithTransforms([.. shadow.Color.Transforms, .. s_lighten]) : shadow.Color,
                Length.Zero,
                ScaleDistance(shadow.Distance, Math.Abs(layer.DistanceFactor)),
                layer.DistanceFactor < 0 ? (shadow.Direction.Normalize() + Angle.Half).Normalize() : shadow.Direction,
                new Ratio(layer.ScaleX),
                new Ratio(layer.ScaleY),
                new Angle(layer.SkewX),
                Angle.Zero,
                layer.Alignment,
                RotateWithShape: false);
        }

        return result;
    }

    // The record keeps any distance, so the product saturates instead of overflowing.
    private static Length ScaleDistance(Length distance, int factor)
    {
        return new Length(long.CreateSaturating((Int128)distance.Emu * factor));
    }
}
