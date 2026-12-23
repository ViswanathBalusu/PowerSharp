// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>The compression state of a blip (<c>ST_BlipCompression</c>, <c>a:blip@cstate</c>, FR-FMT-051).</summary>
/// <remarks>Maps to ST_BlipCompression (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum BlipCompression
{
    /// <summary>The image is not compressed by PowerPoint (<c>none</c>, the schema default).</summary>
    /// <remarks>A value of ST_BlipCompression (ECMA-376 Part 1).</remarks>
    None,

    /// <summary>E-mail quality (<c>email</c>).</summary>
    /// <remarks>A value of ST_BlipCompression (ECMA-376 Part 1).</remarks>
    Email,

    /// <summary>Screen quality (<c>screen</c>).</summary>
    /// <remarks>A value of ST_BlipCompression (ECMA-376 Part 1).</remarks>
    Screen,

    /// <summary>Print quality (<c>print</c>).</summary>
    /// <remarks>A value of ST_BlipCompression (ECMA-376 Part 1).</remarks>
    Print,

    /// <summary>High-quality print (<c>hqprint</c>).</summary>
    /// <remarks>A value of ST_BlipCompression (ECMA-376 Part 1).</remarks>
    HighQualityPrint,
}
