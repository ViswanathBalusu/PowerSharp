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
/// <param name="Vertical"><see langword="true"/> for vertical text: advances come from the vertical metrics (<c>vmtx</c> or its fallback).</param>
/// <remarks>
/// The script, language system, feature settings and variation coordinates of chapter 12 section 3.4 join the request with the
/// stages that use them (T12.04.02, T12.04.06 and the variable-font support of section 4.13).
/// </remarks>
public readonly record struct ShapingRequest(FontFace Face, float EmSize, TextDirection Direction, bool Vertical);
