// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>Colors of EMF+ (ARGB) and GDI (COLORREF).</summary>
internal static class EmfColor
{
    /// <summary>Gets an EmfPlusARGB value ([MS-EMFPLUS] section 2.2.2.1): blue in the lowest byte, alpha in the highest.</summary>
    public static uint ToArgb(ColorF color)
    {
        Rgba32 c = color.ToRgba8();
        return ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
    }

    /// <summary>Gets a ColorRef ([MS-WMF] section 2.2.2.8): red in the lowest byte; the alpha is lost.</summary>
    public static uint ToColorRef(ColorF color)
    {
        Rgba32 c = color.ToRgba8();
        return ((uint)c.B << 16) | ((uint)c.G << 8) | c.R;
    }

    /// <summary>Gets a color whose alpha is multiplied by an opacity.</summary>
    public static ColorF WithOpacity(ColorF color, float opacity)
    {
        return opacity == 1f ? color : color with { A = color.A * opacity };
    }

    /// <summary>Tells whether a color covers what is under it.</summary>
    public static bool IsOpaque(ColorF color)
    {
        return color.ToRgba8().A == byte.MaxValue;
    }

    /// <summary>Tells whether a color changes what is under it.</summary>
    public static bool IsVisible(ColorF color)
    {
        return color.ToRgba8().A != 0;
    }
}
