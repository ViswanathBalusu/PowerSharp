// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Fractions of font sizes and line spacing.

/// <summary>Finds the font scale and the line spacing reduction at which text fits (chapter 12 section 6.13.1, FR-LYT-261, FR-LYT-262).</summary>
internal static class NormalAutofitSearch
{
    /// <summary>Gets the font scales in the order in which they are tried (<c>AutofitSteps</c>).</summary>
    internal static ReadOnlySpan<float> FontScales => [1, 0.925f, 0.85f, 0.775f, 0.7f, 0.625f, 0.55f, 0.475f, 0.4f, 0.325f, 0.25f];

    /// <summary>Gets the reductions that are tried for each scale but 1, which has none.</summary>
    internal static ReadOnlySpan<float> Reductions => [0, 0.1f, 0.2f];

    /// <summary>Tries the steps in their order.</summary>
    /// <param name="fits">Tells whether the text fits with a font scale and a reduction.</param>
    /// <returns>The first step at which the text fits, else the last one with <c>Fits</c> <see langword="false"/>.</returns>
    internal static (float FontScale, float LineSpacingReduction, bool Fits) Find(Func<float, float, bool> fits)
    {
        ArgumentNullException.ThrowIfNull(fits);
        foreach (float scale in FontScales)
        {
            foreach (float reduction in scale == 1 ? Reductions[..1] : Reductions)
            {
                if (fits(scale, reduction))
                {
                    return (scale, reduction, true);
                }
            }
        }

        return (FontScales[^1], Reductions[^1], false);
    }
}
#pragma warning restore PSR003
