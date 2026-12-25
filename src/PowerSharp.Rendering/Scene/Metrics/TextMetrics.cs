// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering;

#pragma warning disable PSR003 // Page points and font sizes in points, as in the rest of the metrics (spec 24 section 3.3).

/// <summary>How the text of an element fits its place (FR-SCN-451), from the layout that is drawn.</summary>
/// <param name="ContentBounds">The box around the lines, in page points.</param>
/// <param name="AvailableBounds">The box that the text may take, the text rectangle inside of the insets, in page points.</param>
/// <param name="OverflowPoints">How much higher the text is than its place, in points across the lines; 0 when it fits.</param>
/// <param name="OverflowLines">The number of lines that reach out of the place, those that are not drawn included.</param>
/// <param name="LineCount">The number of lines, those that are not drawn included.</param>
/// <param name="MinFontSize">
/// The smallest font size in points, after autofit; 0 without glyphs. Superscripts, subscripts and small capitals count with the size of their run.
/// </param>
/// <param name="FontScaleApplied">The font scale of the autofit, 1 for none.</param>
public sealed record TextMetrics(
    RectangleF ContentBounds, RectangleF AvailableBounds, float OverflowPoints, int OverflowLines, int LineCount, float MinFontSize, float FontScaleApplied);
