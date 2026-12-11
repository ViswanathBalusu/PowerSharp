// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Layers;

/// <summary>
/// The blend mode of a layer (spec 03 section 4.5, FR-DLS-042): the 16 modes of W3C Compositing and Blending Level 1 that
/// combine the layer with its backdrop. The first 11 are separable (per channel), the last 4 non-separable (they work on hue,
/// saturation and luminosity).
/// </summary>
/// <remarks>
/// The numeric values are stable, follow the order of the specification and are stored in the binary encoding of the display
/// list; <see cref="Normal"/> is zero so that the default value is the default mode. New modes would take new numbers.
/// </remarks>
public enum BlendMode
{
    /// <summary>The source replaces the backdrop where it is opaque (source-over without a blend function). The default.</summary>
    Normal = 0,

    /// <summary>Separable: the product of source and backdrop; never lighter.</summary>
    Multiply = 1,

    /// <summary>Separable: the complement of the product of the complements; never darker.</summary>
    Screen = 2,

    /// <summary>Separable: <see cref="HardLight"/> with source and backdrop exchanged.</summary>
    Overlay = 3,

    /// <summary>Separable: the smaller of source and backdrop.</summary>
    Darken = 4,

    /// <summary>Separable: the larger of source and backdrop.</summary>
    Lighten = 5,

    /// <summary>Separable: brightens the backdrop to reflect the source.</summary>
    ColorDodge = 6,

    /// <summary>Separable: darkens the backdrop to reflect the source.</summary>
    ColorBurn = 7,

    /// <summary>Separable: <see cref="Multiply"/> or <see cref="Screen"/>, chosen by the source value.</summary>
    HardLight = 8,

    /// <summary>Separable: a softer version of <see cref="HardLight"/>.</summary>
    SoftLight = 9,

    /// <summary>Separable: the absolute difference of source and backdrop.</summary>
    Difference = 10,

    /// <summary>Separable: like <see cref="Difference"/> with lower contrast.</summary>
    Exclusion = 11,

    /// <summary>Non-separable: the hue of the source with the saturation and luminosity of the backdrop.</summary>
    Hue = 12,

    /// <summary>Non-separable: the saturation of the source with the hue and luminosity of the backdrop.</summary>
    Saturation = 13,

    /// <summary>Non-separable: the hue and saturation of the source with the luminosity of the backdrop.</summary>
    Color = 14,

    /// <summary>Non-separable: the luminosity of the source with the hue and saturation of the backdrop.</summary>
    Luminosity = 15,
}
