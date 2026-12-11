// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Text;

/// <summary>
/// How one glyph of a vertical glyph run stands in its column (spec 03 section 4.7, FR-DLS-064): upright, or turned a quarter
/// turn clockwise.
/// </summary>
/// <remarks>
/// <para>
/// East Asian text in a vertical column keeps ideographs upright and turns Latin letters, digits and similar sideways. The text
/// engine decides per glyph and records it here, so every backend draws the same. Glyphs of a horizontal run are always
/// <see cref="Upright"/>, which for them only means that they are not turned.
/// </para>
/// <para>The numeric values are stable; they are stored in the binary encoding.</para>
/// </remarks>
public enum VerticalGlyphForm
{
    /// <summary>The glyph is drawn without turning: its up direction is page-up (-y).</summary>
    Upright = 0,

    /// <summary>
    /// The glyph is turned 90 degrees clockwise as seen on the page about its pen position, so that its baseline runs down the
    /// column (+y) and its up direction points to the right (+x).
    /// </summary>
    Rotated90 = 1,
}
