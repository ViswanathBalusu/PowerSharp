// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <summary>How fine the element markers of a page are (FR-SCN-500, FR-SCN-501). Every level includes the coarser ones.</summary>
public enum ElementMarkerLevel
{
    /// <summary>A marker around everything that a shape draws.</summary>
    Shape = 0,

    /// <summary>Also markers around the paragraphs of texts, with refs such as <c>slide:257/shape:4/text/para:0</c>.</summary>
    Paragraph = 1,

    /// <summary>
    /// Also markers around the glyphs of runs and around equations, with refs such as <c>slide:257/shape:4/text/para:0/run:1</c>. Text of one run that is
    /// drawn in pieces, on several lines for example, has a marker for each. Highlights, underlines and strikethroughs, which runs can share, belong to
    /// the paragraph.
    /// </summary>
    Run = 2,
}
