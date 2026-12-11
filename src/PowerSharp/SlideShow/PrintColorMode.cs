// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The color mode of printing (<c>p:prnPr@clrMode</c>, <c>ST_PrintColorMode</c> of ECMA-376 part 1 section 19.7, spec 07
/// FR-DOM-266, SR-DOM-102). The members map one to one to the schema tokens; the default is <see cref="Color"/>.
/// </summary>
public enum PrintColorMode
{
    /// <summary>Pure black and white (<c>bw</c>).</summary>
    BlackAndWhite = 0,

    /// <summary>Shades of gray (<c>gray</c>).</summary>
    Grayscale = 1,

    /// <summary>Full color (<c>clr</c>).</summary>
    Color = 2,
}
