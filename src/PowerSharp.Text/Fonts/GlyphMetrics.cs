// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// The metrics of one glyph in font units, for horizontal or vertical text (chapter 12 section 3.3; <see cref="FontFace.GetGlyphMetrics"/>).
/// </summary>
/// <param name="Advance">The advance width from <c>hmtx</c> for horizontal text, or the advance height from <c>vmtx</c> (or its fallback) for vertical text.</param>
/// <param name="SideBearing">The left side bearing from <c>hmtx</c>, or the top side bearing from <c>vmtx</c> (or its fallback) for vertical text.</param>
/// <param name="OriginY">For vertical text the y coordinate of the vertical origin in the coordinate system of the outline (<c>VORG</c>, or the top of the bounds plus the top side bearing, or the typographic ascender); 0 for horizontal text.</param>
/// <param name="Bounds">
/// The control box of the glyph: the smallest rectangle around all its points, on- and off-curve, with y up (<see cref="RectangleF.Top"/> is
/// the lowest y). For TrueType outlines it is the box the glyph header states; for CFF outlines it is computed from the charstring. The
/// default rectangle for a glyph without contours.
/// </param>
/// <param name="IsVertical"><see langword="true"/> when the values are for vertical text.</param>
public readonly record struct GlyphMetrics(int Advance, int SideBearing, int OriginY, RectangleF Bounds, bool IsVertical);
