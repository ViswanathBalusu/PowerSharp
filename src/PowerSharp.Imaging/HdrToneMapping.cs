// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging;

/// <summary>How a decoder maps an HDR source (PQ or HLG transfer) to SDR sRGB (spec 14 section 3.5, FR-IMG-220).</summary>
public enum HdrToneMapping
{
    /// <summary>The BT.2390 EETF, using the mastering display and content light level metadata when the file has them.</summary>
    Bt2390 = 0,

    /// <summary>Clips the values above the SDR range without a roll-off.</summary>
    Clip = 1,
}
