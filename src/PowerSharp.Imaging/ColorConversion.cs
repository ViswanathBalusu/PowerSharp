// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging;

/// <summary>What a decoder does with the colour space of the pixels it reads (spec 14 section 3.5, FR-IMG-617).</summary>
public enum ColorConversion
{
    /// <summary>Converts the pixels to sRGB through the embedded profile, or the colour space the file names; the image then has no profile.</summary>
    ToSrgb = 0,

    /// <summary>Leaves the pixels in the source colour space and attaches the embedded profile to the image.</summary>
    KeepProfile = 1,

    /// <summary>Leaves the pixels as stored and ignores any profile.</summary>
    None = 2,
}
