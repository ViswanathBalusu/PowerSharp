// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Themes;

public sealed partial class EffectiveTheme
{
    /// <summary>
    /// Finds the scheme color name whose color on this page is closest to a color by CIEDE2000 (FR-THM-127), so that a literal color
    /// can be replaced with a theme reference.
    /// </summary>
    /// <param name="color">The color to look for.</param>
    /// <returns>
    /// The name, one of <c>bg1</c> to <c>folHlink</c>, and its distance. Of names at the same distance the first in the order
    /// <c>bg1</c>, <c>tx1</c>, <c>bg2</c>, <c>tx2</c>, <c>accent1</c> to <c>accent6</c>, <c>hlink</c>, <c>folHlink</c> wins
    /// (<see cref="ColorMetrics.NearestSchemeColor"/>).
    /// </returns>
    public (SchemeColor Slot, double DeltaE) NearestSlot(ColorF color)
    {
        return ColorMetrics.NearestSchemeColor(color, this);
    }
}
