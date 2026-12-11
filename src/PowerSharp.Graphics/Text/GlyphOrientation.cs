// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Text;

/// <summary>The direction in which a glyph run advances (spec 03 section 4.7, FR-DLS-064).</summary>
/// <remarks>The numeric values are stable; they are stored in the binary encoding.</remarks>
public enum GlyphOrientation
{
    /// <summary>The glyphs advance along the baseline to the right (+x of page space); the usual case.</summary>
    Horizontal = 0,

    /// <summary>The glyphs advance down the column (+y of page space), as in vertical East Asian text.</summary>
    Vertical = 1,
}
