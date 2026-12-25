// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Objects;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Scene;

/// <summary>The colors of the textures of the ink effects, authored by the PowerSharp team (RR-MED-012). No value is taken from a product.</summary>
internal static class InkEffectBaseColors
{
    // The base color, a light one, a dark one and what else the texture has.
    private static readonly ColorF[] s_bronze = [Rgb(0xA0642D), Rgb(0xD39A62), Rgb(0x6B3F17), Rgb(0xF3D3AC)];
    private static readonly ColorF[] s_galaxy = [Rgb(0x2E2A72), Rgb(0x8C7AE6), Rgb(0x0E0C2E), Rgb(0xFFFFFF), Rgb(0xF29BD4)];
    private static readonly ColorF[] s_gold = [Rgb(0xC9A227), Rgb(0xF4DE85), Rgb(0x8A6B0F), Rgb(0xFFF8DC)];
    private static readonly ColorF[] s_lava = [Rgb(0xD1431F), Rgb(0xF9A03F), Rgb(0x3A0D06), Rgb(0x6E1606)];
    private static readonly ColorF[] s_ocean = [Rgb(0x1F77B4), Rgb(0xD5F3F4), Rgb(0x0B3C6E), Rgb(0x7FD3E0)];
    private static readonly ColorF[] s_rainbowGlitter = [Rgb(0x8E5BD1), Rgb(0xF2C14E), Rgb(0x2CA58D), Rgb(0xE8505B), Rgb(0x3F8EFC), Rgb(0xF58FC4), Rgb(0xFFFFFF)];
    private static readonly ColorF[] s_roseGold = [Rgb(0xC77D7A), Rgb(0xF0C2B8), Rgb(0x8F4E50), Rgb(0xFFEDE8)];
    private static readonly ColorF[] s_silver = [Rgb(0xA8ADB4), Rgb(0xE4E7EB), Rgb(0x6D7178), Rgb(0xFFFFFF)];
    private static readonly ColorF[] s_none = [Rgb(0x000000), Rgb(0x000000)];

    /// <summary>Gets the colors of an effect, the base color first; at least two.</summary>
    internal static ReadOnlySpan<ColorF> Of(InkEffect effect)
    {
        return effect switch
        {
            InkEffect.Bronze => s_bronze,
            InkEffect.Galaxy => s_galaxy,
            InkEffect.Gold => s_gold,
            InkEffect.Lava => s_lava,
            InkEffect.Ocean => s_ocean,
            InkEffect.RainbowGlitter => s_rainbowGlitter,
            InkEffect.RoseGold => s_roseGold,
            InkEffect.Silver => s_silver,
            _ => s_none,
        };
    }

    private static ColorF Rgb(int value)
    {
        return new ColorF(((value >> 16) & 0xFF) / 255f, ((value >> 8) & 0xFF) / 255f, (value & 0xFF) / 255f, 1f);
    }
}
