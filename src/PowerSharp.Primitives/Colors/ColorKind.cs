// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// The color model a <see cref="ColorSpec"/> declares (FR-CORE-130): one member for each of the six DrawingML
/// color choice elements of <c>EG_ColorChoice</c> and <see cref="Unknown"/> for anything else.
/// </summary>
public enum ColorKind
{
    /// <summary>An sRGB color of three 8-bit components (<c>a:srgbClr</c>).</summary>
    Srgb,

    /// <summary>A linear-light color of three percentages (<c>a:scrgbClr</c>).</summary>
    ScRgb,

    /// <summary>A hue, saturation and luminance color (<c>a:hslClr</c>).</summary>
    Hsl,

    /// <summary>A reference to a slot of the theme color scheme (<c>a:schemeClr</c>).</summary>
    Scheme,

    /// <summary>A reference to a system color (<c>a:sysClr</c>).</summary>
    System,

    /// <summary>A named preset color (<c>a:prstClr</c>).</summary>
    Preset,

    /// <summary>A color model that is not one of the six above; the raw token is kept in <see cref="ColorSpec.UnknownToken"/>.</summary>
    Unknown,
}
