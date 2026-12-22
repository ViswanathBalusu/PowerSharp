// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging;

/// <summary>Where the palette of a quantization comes from (spec 14 section 3.5).</summary>
public enum QuantizerKind
{
    /// <summary>Wu's quantizer builds a palette from the colours of the image (FR-IMG-590).</summary>
    Wu,

    /// <summary>A fixed palette: the one of the caller, or the 216 web colours and 40 grays (FR-IMG-591).</summary>
    Fixed,
}
