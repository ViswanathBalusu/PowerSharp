// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Layout;

/// <summary>Whose rules tabs, indents, bullets and equal character heights follow where PowerPoint differs from chapter 12.</summary>
internal enum TextLayoutRules
{
    /// <summary>
    /// What PowerPoint does. A hanging indent is also a tab stop. In right-to-left paragraphs left and right tab stops change places. A
    /// right, center or decimal stop beyond the line ends its text at the end of the line. A bullet with a positive indent stays at the
    /// left margin, the text follows a wide bullet directly and a picture bullet is 11/16 of the bullet size high. Equal character height
    /// stretches every glyph from the baseline to the ascent of the line.
    /// </summary>
    PowerPoint = 0,

    /// <summary>The rules as chapter 12 words them.</summary>
    Specification = 1,
}

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// The indents of a paragraph (chapter 12 section 6.11.6, FR-LYT-198): the first line starts at <c>marL + indent</c>, later lines at
/// <c>marL</c>, and all end <c>marR</c> before the end edge. Positions are measured from the start edge of the text area.
/// </summary>
internal static class Indents
{
    private const float Tolerance = 0.01f;

    /// <summary>Gets where the bullet of the first line starts.</summary>
    internal static float BulletStart(LayoutParagraphStyle style, TextLayoutRules rules)
    {
        float indent = rules == TextLayoutRules.PowerPoint ? Math.Min(0, style.IndentPt) : style.IndentPt;
        return Math.Max(0, style.MarginLeftPt + indent);
    }

    /// <summary>Gets the areas of the lines; a bullet moves the start of the first one behind itself.</summary>
    internal static LineAreas Create(LayoutParagraphStyle style, float columnWidth, BulletBox? bullet = null, TextLayoutRules rules = TextLayoutRules.PowerPoint)
    {
        var areas = LineAreas.Create(style, columnWidth);
        if (bullet is not { WidthPt: > 0 })
        {
            return areas;
        }

        float end = bullet.StartPt + bullet.WidthPt;
        float start;
        if (rules == TextLayoutRules.PowerPoint)
        {
            start = Math.Max(Math.Max(0, style.MarginLeftPt + Math.Max(0, style.IndentPt)), end);
        }
        else
        {
            float margin = Math.Max(0, style.MarginLeftPt);
            float size = style.DefaultTabSizePt;
            start = end <= margin + Tolerance ? margin : size > 0 ? MathF.Ceiling((end - Tolerance) / size) * size : end;
        }

        return areas with { First = areas.First with { StartPt = start } };
    }
}
#pragma warning restore PSR003
