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
    /// Also markers around the runs and equations of each line, with refs such as <c>slide:257/shape:4/text/para:0/run:1</c>. A line is drawn run by run from
    /// left to right, each with its highlights, glyphs, underlines, strikethroughs and links. Text of one run that is drawn in pieces, on several lines for
    /// example, has a marker for each.
    /// </summary>
    Run = 2,

    /// <summary>
    /// Also markers around words, everything between two word boundaries that is not white space, with the range in the paragraph:
    /// <c>slide:257/shape:4/text/para:0@6..11</c>. A word of two runs has a marker in each.
    /// </summary>
    Word = 3,

    /// <summary>Also markers around letters with their accents and around spaces, with refs as for words. A ligature belongs to its first letter.</summary>
    Letter = 4,
}
