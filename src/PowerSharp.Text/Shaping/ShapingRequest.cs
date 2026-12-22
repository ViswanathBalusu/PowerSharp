// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Shaping;

/// <summary>The direction of a shaping item: the parity of its resolved bidi embedding level (chapter 12 sections 3.4 and 6.10).</summary>
public enum TextDirection
{
    /// <summary>An even bidi level: the glyphs run from left to right.</summary>
    LeftToRight = 0,

    /// <summary>An odd bidi level: the glyphs run from right to left, and mirrored characters are mirrored (chapter 12 section 6.8).</summary>
    RightToLeft = 1,
}

/// <summary>
/// What <see cref="TextShaper.Shape"/> shapes a text item with (chapter 12 section 3.4, FR-LYT-140): one face, one size, one direction
/// and one writing mode. The layout splits a paragraph into items so that each item has one value of each.
/// </summary>
/// <param name="Face">The font face. Every glyph of the result is a glyph of this face; characters it does not map become glyph 0 (font fallback happens before shaping, chapter 12 section 6.4).</param>
/// <param name="EmSize">The font size in points, positive and finite. Positions are in font units whatever the size; the size is for size-dependent features (the kerning threshold of FR-LYT-145).</param>
/// <param name="Direction">The direction of the item, from the parity of its bidi level.</param>
/// <param name="Script">
/// The script of the item, which chooses the OpenType script of the font (FR-LYT-144); <see cref="ScriptTag.Unspecified"/> takes the
/// script of the first character of the item whose Script is not Common, Inherited or Unknown.
/// </param>
/// <param name="Language">
/// The language of the item, which chooses the language system of the font (FR-LYT-144); <see cref="LanguageSystemTag.Default"/> uses
/// the default language system of the script.
/// </param>
/// <param name="Vertical"><see langword="true"/> for vertical text: advances come from the vertical metrics (<c>vmtx</c> or its fallback), and the plan has <c>vert</c> and <c>vrt2</c>.</param>
/// <param name="Features">The ligature, small caps and kerning settings of the run (T12.04.06); the default value is the plain run.</param>
/// <remarks>
/// Chapter 12 section 3.4 lists <see cref="Features"/> before the writing mode; it comes last here so that requests written without it
/// keep their meaning.
/// </remarks>
public readonly record struct ShapingRequest(FontFace Face, float EmSize, TextDirection Direction, ScriptTag Script, LanguageSystemTag Language, bool Vertical, FeatureSettings Features = default)
{
    /// <summary>
    /// Gets the variation instance of a variable face (FR-LYT-151): it selects feature variations and gives the advances and positions
    /// their deltas. The default value is the default instance.
    /// </summary>
    public VariationCoordinates Coordinates { get; init; }
}
