// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Xps;

/// <summary>How much of a font is embedded.</summary>
public enum XpsFontEmbedding
{
    /// <summary>The used glyphs.</summary>
    Subset,

    /// <summary>The whole font.</summary>
    Full,
}

/// <summary>How synthetic bold is written.</summary>
public enum XpsSyntheticBold
{
    /// <summary>Glyphs with a stroked outline.</summary>
    GlyphsWithOutlineStroke,

    /// <summary>The style simulation of XPS.</summary>
    StyleSimulation,
}

/// <summary>The font options of an XPS export (spec 28 section 3.3). They apply to text, which this version does not write yet.</summary>
public sealed record XpsFontOptions
{
    /// <summary>Gets how much of a font is embedded.</summary>
    public XpsFontEmbedding Embedding { get; init; } = XpsFontEmbedding.Subset;

    /// <summary>Gets a value indicating whether fonts are obfuscated; restricted fonts always are.</summary>
    public bool Obfuscate { get; init; } = true;

    /// <summary>Gets what happens to a font that may not be embedded.</summary>
    public RestrictedFontHandling Restricted { get; init; } = RestrictedFontHandling.Outline;

    /// <summary>Gets how synthetic bold is written.</summary>
    public XpsSyntheticBold SyntheticBold { get; init; } = XpsSyntheticBold.GlyphsWithOutlineStroke;

    /// <summary>Checks the values.</summary>
    /// <exception cref="ArgumentException">A value is not defined.</exception>
    public void Validate()
    {
        XpsExportOptions.Require(Enum.IsDefined(Embedding), nameof(Embedding), "The embedding is not defined.");
        XpsExportOptions.Require(Enum.IsDefined(Restricted), nameof(Restricted), "The handling is not defined.");
        XpsExportOptions.Require(Enum.IsDefined(SyntheticBold), nameof(SyntheticBold), "The synthetic bold mode is not defined.");
    }
}
