// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Export.Pdf;

/// <summary>The font settings of a PDF export (spec 27 section 3.4).</summary>
public sealed record PdfFontOptions
{
    /// <summary>Gets whether fonts are embedded with the glyphs that the document shows or in full. The default is <see cref="PdfFontEmbedding.Subset"/>.</summary>
    public PdfFontEmbedding Embedding { get; init; } = PdfFontEmbedding.Subset;

    /// <summary>
    /// Gets a value that tells whether common fonts are embedded also for text that is all ASCII. The default is <see langword="true"/>. With
    /// <see langword="false"/> such text names the font without embedding it, which PDF/A, PDF/UA and WTPDF do not allow (FR-PDF-201).
    /// </summary>
    public bool EmbedCommonFontsForAscii { get; init; } = true;

    /// <summary>Gets the font families that count as common besides the built-in ones, compared without regard to case. The default is empty.</summary>
    public IReadOnlyList<string> AdditionalCommonFamilies { get; init; } = [];

    /// <summary>Gets what is done with text in a font whose license does not allow embedding. The default is <see cref="RestrictedFontHandling.Outline"/>.</summary>
    public RestrictedFontHandling Restricted { get; init; } = RestrictedFontHandling.Outline;

    /// <summary>Gets how bold and oblique styles are drawn that the font does not have. The default is <see cref="SyntheticStyleRendering.TextOperators"/>.</summary>
    public SyntheticStyleRendering SyntheticStyles { get; init; } = SyntheticStyleRendering.TextOperators;

    /// <summary>Gets a value that tells whether color glyphs, such as emoji, are drawn in color. The default is <see langword="true"/>.</summary>
    public bool ColorGlyphs { get; init; } = true;

    internal void Validate()
    {
        PdfOptionChecks.Defined(Embedding, nameof(Embedding));
        PdfOptionChecks.Defined(Restricted, nameof(Restricted));
        PdfOptionChecks.Defined(SyntheticStyles, nameof(SyntheticStyles));
        PdfOptionChecks.NotNull(AdditionalCommonFamilies, nameof(AdditionalCommonFamilies));
        foreach (string family in AdditionalCommonFamilies)
        {
            if (string.IsNullOrWhiteSpace(family))
            {
                throw new ArgumentException("A font family must have a name.", nameof(AdditionalCommonFamilies));
            }
        }
    }
}

/// <summary>How a font program is embedded (spec 27 FR-PDF-184, FR-PDF-185).</summary>
public enum PdfFontEmbedding
{
    /// <summary>The program holds the glyphs that the document shows.</summary>
    Subset = 0,

    /// <summary>The program is complete.</summary>
    Full = 1,
}

/// <summary>What is done with text in a font that may not be embedded (spec 27 FR-PDF-195).</summary>
public enum RestrictedFontHandling
{
    /// <summary>The glyphs are drawn as filled outlines; the text stays searchable (FR-PDF-197).</summary>
    Outline = 0,

    /// <summary>The glyphs are drawn as an image with invisible text in another font over it.</summary>
    Raster = 1,

    /// <summary>The export fails with <c>PS2717</c>.</summary>
    Error = 2,
}

/// <summary>How bold and oblique styles are drawn that the font does not have (spec 27 FR-PDF-205).</summary>
public enum SyntheticStyleRendering
{
    /// <summary>As text with a stroke or a slanted text matrix.</summary>
    TextOperators = 0,

    /// <summary>As filled outlines.</summary>
    Outlines = 1,

    /// <summary>As an image with invisible text over it.</summary>
    Raster = 2,
}
