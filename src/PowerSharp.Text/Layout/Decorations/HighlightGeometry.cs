// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>The band of a highlight (FR-LYT-297).</summary>
internal static class HighlightGeometry
{
    /// <summary>
    /// Adds the band behind a stretch of a line. PowerPoint ends it where the descent of the line ends and makes it as high as the
    /// ascent and descent of the fonts, whatever the line spacing adds; chapter 12 covers the line box.
    /// </summary>
    /// <param name="path">The path that receives the rectangle.</param>
    /// <param name="left">Where the stretch starts.</param>
    /// <param name="right">Where it ends.</param>
    /// <param name="line">The line.</param>
    /// <param name="fontHeightPt">The largest ascent plus descent, by the metrics of the fonts, of the text of the line.</param>
    /// <param name="rules">Whose rule applies.</param>
    internal static void Add(PathBuilder path, float left, float right, LayoutLine line, double fontHeightPt, TextLayoutRules rules)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!(right > left))
        {
            return;
        }

        float bottom = rules == TextLayoutRules.PowerPoint ? line.BaselinePt + line.DescentPt : line.Bounds.Bottom;
        float top = rules == TextLayoutRules.PowerPoint ? bottom - (float)fontHeightPt : line.Bounds.Top;
        UnderlineGeometry.Box(path, left, right, top, bottom);
    }
}
#pragma warning restore PSR003
