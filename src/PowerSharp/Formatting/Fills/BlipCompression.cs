// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>The compression state of a blip (<c>ST_BlipCompression</c>, <c>a:blip@cstate</c>, FR-FMT-051).</summary>
public enum BlipCompression
{
    /// <summary>The image is not compressed by PowerPoint (<c>none</c>, the schema default).</summary>
    None,

    /// <summary>E-mail quality (<c>email</c>).</summary>
    Email,

    /// <summary>Screen quality (<c>screen</c>).</summary>
    Screen,

    /// <summary>Print quality (<c>print</c>).</summary>
    Print,

    /// <summary>High-quality print (<c>hqprint</c>).</summary>
    HighQualityPrint,
}
