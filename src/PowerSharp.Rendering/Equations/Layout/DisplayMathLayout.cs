// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Equations;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// Places the zones of a math paragraph in the width of its paragraph (chapter 19 §6.6.7, FR-MTH-189, RR-MTH-008): one zone under the other, each by the
/// justification. <c>centerGroup</c> aligns the zones at their left edges and centres the widest.
/// </summary>
internal static class DisplayMathLayout
{
    /// <summary>Places the zones.</summary>
    /// <param name="zones">The boxes of the zones, in their order.</param>
    /// <param name="justification">The justification; a value that is not known counts as <c>centerGroup</c>.</param>
    /// <param name="availableWidthPt">The width of the lines of the paragraph. A zone that is wider starts at the left edge.</param>
    /// <returns>A box as wide as the paragraph, whose baseline is that of the first zone and whose children are the zones.</returns>
    public static MathLayoutBox Layout(IReadOnlyList<MathLayoutBox> zones, MathJustification justification, float availableWidthPt)
    {
        ArgumentNullException.ThrowIfNull(zones);
        if (zones.Count == 0)
        {
            return MathLayoutBox.Empty;
        }

        float widest = 0;
        foreach (MathLayoutBox zone in zones)
        {
            widest = Math.Max(widest, zone.Width);
        }

        float width = Math.Max(widest, availableWidthPt);
        var children = new MathPositionedBox[zones.Count];
        float baseline = 0;
        for (int i = 0; i < zones.Count; i++)
        {
            MathLayoutBox zone = zones[i];
            if (i > 0)
            {
                baseline += zones[i - 1].Descent + zone.Ascent;
            }

            float x = justification switch
            {
                MathJustification.Left => 0,
                MathJustification.Right => width - zone.Width,
                MathJustification.Center => (width - zone.Width) / 2,
                _ => (width - widest) / 2,
            };
            children[i] = new MathPositionedBox(x, baseline, zone);
        }

        return new MathLayoutBox(width, zones[0].Ascent, baseline + zones[^1].Descent, 0, children);
    }
}
