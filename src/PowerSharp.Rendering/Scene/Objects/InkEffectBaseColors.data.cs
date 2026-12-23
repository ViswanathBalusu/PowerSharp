// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Objects;

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Scene;

// Team-authored base colors of the ink effects, and the accents that their textures scatter over them (RR-MED-012). No value is taken from a product.
internal static class InkEffectBaseColors
{
    internal static (ColorF Base, ColorF Light, ColorF Dark) Of(InkEffect effect)
    {
        return effect switch
        {
            InkEffect.Bronze => (Rgb(0xA0642D), Rgb(0xD39A62), Rgb(0x6B3F17)),
            InkEffect.Galaxy => (Rgb(0x2E2A72), Rgb(0x8C7AE6), Rgb(0x0E0C2E)),
            InkEffect.Gold => (Rgb(0xC9A227), Rgb(0xF4DE85), Rgb(0x8A6B0F)),
            InkEffect.Lava => (Rgb(0xD1431F), Rgb(0xF9A03F), Rgb(0x6E1606)),
            InkEffect.Ocean => (Rgb(0x1F77B4), Rgb(0x7FD3E0), Rgb(0x0B3C6E)),
            InkEffect.RainbowGlitter => (Rgb(0x8E5BD1), Rgb(0xF2C14E), Rgb(0x2CA58D)),
            InkEffect.RoseGold => (Rgb(0xC77D7A), Rgb(0xF0C2B8), Rgb(0x8F4E50)),
            InkEffect.Silver => (Rgb(0xA8ADB4), Rgb(0xE4E7EB), Rgb(0x6D7178)),
            _ => (Rgb(0x000000), Rgb(0x000000), Rgb(0x000000)),
        };
    }

    private static ColorF Rgb(int value)
    {
        return new ColorF(((value >> 16) & 0xFF) / 255f, ((value >> 8) & 0xFF) / 255f, (value & 0xFF) / 255f, 1f);
    }
}
