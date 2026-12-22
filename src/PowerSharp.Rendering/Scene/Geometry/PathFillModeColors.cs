// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Makes the colors of a fill darker or lighter for one path of a geometry (FR-SCN-092, spec 24 section 6.4).</summary>
/// <remarks>
/// PowerPoint blends the encoded sRGB values with black or white, 40 percent for <c>darken</c> and <c>lighten</c> and 50/255 for the weaker modes,
/// and keeps alpha. This was measured with five solid colors, a transparent one and a gradient; it is not the <c>shade</c> and <c>tint</c>
/// of color transforms, which work in linear light.
/// </remarks>
internal static class PathFillModeColors
{
    private const float Strong = 0.4f;
    private const float Weak = 50f / 255;

    internal static ColorF Apply(ColorF color, PathFillMode mode)
    {
        return mode switch
        {
            PathFillMode.Darken => Blend(color, 0, Strong),
            PathFillMode.DarkenLess => Blend(color, 0, Weak),
            PathFillMode.Lighten => Blend(color, 1, Strong),
            PathFillMode.LightenLess => Blend(color, 1, Weak),
            _ => color,
        };
    }

    private static ColorF Blend(ColorF color, float target, float amount)
    {
        return new ColorF(Mix(color.R), Mix(color.G), Mix(color.B), color.A);

        float Mix(float value)
        {
            return value + ((target - value) * amount);
        }
    }
}