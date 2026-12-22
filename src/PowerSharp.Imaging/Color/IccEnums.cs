// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging;

/// <summary>A rendering intent of ICC.1:2022 table 23.</summary>
public enum IccRenderingIntent
{
    /// <summary>Perceptual.</summary>
    Perceptual = 0,

    /// <summary>Media-relative colorimetric.</summary>
    MediaRelativeColorimetric = 1,

    /// <summary>Saturation.</summary>
    Saturation = 2,

    /// <summary>ICC-absolute colorimetric.</summary>
    IccAbsoluteColorimetric = 3,
}

/// <summary>The profile or device class of an ICC profile header (ICC.1:2022 table 18).</summary>
public enum IccProfileClass
{
    /// <summary>A signature that the specification does not define.</summary>
    Other,

    /// <summary>Input device (<c>scnr</c>).</summary>
    Input,

    /// <summary>Display device (<c>mntr</c>).</summary>
    Display,

    /// <summary>Output device (<c>prtr</c>).</summary>
    Output,

    /// <summary>DeviceLink (<c>link</c>).</summary>
    DeviceLink,

    /// <summary>Colour space conversion (<c>spac</c>).</summary>
    ColorSpace,

    /// <summary>Abstract (<c>abst</c>).</summary>
    Abstract,

    /// <summary>Named colour (<c>nmcl</c>).</summary>
    NamedColor,
}

/// <summary>A data colour space or connection space of an ICC profile (ICC.1:2022 table 19).</summary>
public enum IccColorSpace
{
    /// <summary>Another space, such as <c>Luv </c> or <c>HSV </c>.</summary>
    Other,

    /// <summary>Gray.</summary>
    Gray,

    /// <summary>RGB.</summary>
    Rgb,

    /// <summary>CMYK.</summary>
    Cmyk,

    /// <summary>CIELAB.</summary>
    Lab,

    /// <summary>CIEXYZ.</summary>
    Xyz,

    /// <summary>YCbCr.</summary>
    Ycc,

    /// <summary>A space of 2 to 15 colours (<c>2CLR</c> to <c>FCLR</c>); <see cref="IccProfile.ComponentCount"/> gives the number.</summary>
    NColor,
}
