// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <summary>The colors that pages are drawn in (spec 24 section 4.14).</summary>
public enum OutputColorMode
{
    /// <summary>The colors of the document.</summary>
    Color = 0,

    /// <summary>Shades of gray, chosen per shape by its black-and-white setting.</summary>
    Grayscale = 1,

    /// <summary>Black and white, chosen per shape by its black-and-white setting.</summary>
    BlackAndWhite = 2,
}
