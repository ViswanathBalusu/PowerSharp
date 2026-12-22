// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// Applies the font scale and the line spacing reduction of <c>normAutofit</c> (chapter 12 section 6.13.2, FR-LYT-260, FR-LYT-263). Measured in
/// PowerPoint 16.0 build 20625: font sizes are rounded to whole points, percentages of line spacing are reduced, and everything that is given in
/// points stays as it is: the spacing of lines, paragraphs and characters, indents and tabs.
/// </summary>
internal static class AutofitScaling
{
    // Below 1 % of the line height PowerPoint does not reduce the spacing further.
    private const double MinLineSpacing = 0.01;

    /// <summary>Gets a font size after scaling: whole points, half a point up and at least 1. Without a scale it does not change.</summary>
    /// <param name="sizePt">The font size in points.</param>
    /// <param name="fontScale">The font scale, 1 for none.</param>
    internal static float ScaleSize(float sizePt, float fontScale)
    {
        if (fontScale == 1)
        {
            return sizePt;
        }

        // Sizes are given in hundredths of a point and scales in thousandths of a percent. In whole numbers 20 pt at 77.5 % are exactly 15.5 pt.
        decimal product = Math.Round((decimal)sizePt, 2) * Math.Round((decimal)fontScale, 5);
        return (float)Math.Max(1, Math.Round(product, MidpointRounding.AwayFromZero));
    }

    /// <summary>Gets a line spacing in percent, as a fraction, after the reduction.</summary>
    /// <param name="spacing">The line spacing as a fraction of the line height.</param>
    /// <param name="reduction">The reduction as a fraction, 0 for none.</param>
    internal static double ReduceLineSpacing(double spacing, float reduction)
    {
        return reduction > 0 ? Math.Max(Math.Min(spacing, MinLineSpacing), spacing - reduction) : spacing;
    }

    /// <summary>Gets the scale and the reduction that are in effect; values outside of 1 to 100 % are the nearest of these.</summary>
    internal static (float FontScale, float LineSpacingReduction) GetEffective(LayoutAutofit autofit)
    {
        ArgumentNullException.ThrowIfNull(autofit);
        return autofit.Kind == LayoutAutofitKind.Normal
            ? (float.IsNaN(autofit.FontScale) ? 1 : Math.Clamp(autofit.FontScale, 0.01f, 1), float.IsNaN(autofit.LineSpacingReduction) ? 0 : Math.Clamp(autofit.LineSpacingReduction, 0, 1))
            : (1, 0);
    }
}
#pragma warning restore PSR003
