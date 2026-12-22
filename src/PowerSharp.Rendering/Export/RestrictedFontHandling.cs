// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Export;

/// <summary>What a fixed-layout export does with a font that may not be embedded (spec 27 section 3.4, spec 28 section 3.3).</summary>
public enum RestrictedFontHandling
{
    /// <summary>The glyphs are drawn as outlines.</summary>
    Outline,

    /// <summary>The glyphs are drawn as a raster image.</summary>
    Raster,

    /// <summary>The export fails.</summary>
    Error,
}
