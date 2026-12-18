// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Layers;

namespace PowerSharp.Export.Pdf.Transparency;

/// <summary>
/// Maps the blend modes of the display list to the names of the <c>/BM</c> entry of an ExtGState (spec 27 FR-PDF-093, ISO 32000-2 section
/// 11.3.5, the standard separable and non-separable blend modes): the 16 modes of <see cref="BlendMode"/> map one to one to the names
/// <c>Normal</c>, <c>Multiply</c>, <c>Screen</c>, <c>Overlay</c>, <c>Darken</c>, <c>Lighten</c>, <c>ColorDodge</c>, <c>ColorBurn</c>,
/// <c>HardLight</c>, <c>SoftLight</c>, <c>Difference</c>, <c>Exclusion</c>, <c>Hue</c>, <c>Saturation</c>, <c>Color</c> and <c>Luminosity</c>.
/// </summary>
/// <remarks>
/// <c>/Compatible</c>, which ISO 32000-2 keeps as a synonym of <c>Normal</c>, is never written, and neither is an array of names: a mode has one name.
/// </remarks>
internal static class BlendModeMap
{
    /// <summary>The number of blend modes, and so of names.</summary>
    public const int Count = 16;

    /// <summary>Gets the PDF name of a blend mode, without the solidus.</summary>
    /// <param name="mode">The blend mode.</param>
    /// <returns>The name as ASCII bytes, for example <c>Multiply</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not one of the 16 defined modes.</exception>
    public static ReadOnlySpan<byte> NameOf(BlendMode mode)
    {
        return mode switch
        {
            BlendMode.Normal => "Normal"u8,
            BlendMode.Multiply => "Multiply"u8,
            BlendMode.Screen => "Screen"u8,
            BlendMode.Overlay => "Overlay"u8,
            BlendMode.Darken => "Darken"u8,
            BlendMode.Lighten => "Lighten"u8,
            BlendMode.ColorDodge => "ColorDodge"u8,
            BlendMode.ColorBurn => "ColorBurn"u8,
            BlendMode.HardLight => "HardLight"u8,
            BlendMode.SoftLight => "SoftLight"u8,
            BlendMode.Difference => "Difference"u8,
            BlendMode.Exclusion => "Exclusion"u8,
            BlendMode.Hue => "Hue"u8,
            BlendMode.Saturation => "Saturation"u8,
            BlendMode.Color => "Color"u8,
            BlendMode.Luminosity => "Luminosity"u8,
            _ => throw new ArgumentOutOfRangeException(
                nameof(mode),
                string.Create(CultureInfo.InvariantCulture, $"{(int)mode}"),
                "The blend mode is not one of the 16 defined modes."),
        };
    }
}
