// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>Why a line ends (FR-LYT-313).</summary>
public enum LineEndReason
{
    /// <summary>The paragraph ends.</summary>
    ParagraphEnd = 0,

    /// <summary>The next word does not fit.</summary>
    Opportunity = 1,

    /// <summary>The text has a line break there.</summary>
    LineBreak = 2,

    /// <summary>A word is wider than the line and is divided (FR-LYT-195).</summary>
    Emergency = 3,

    /// <summary>The paragraph goes on in the next column. A word that is divided there is still <see cref="Emergency"/>.</summary>
    ColumnEnd = 4,

    /// <summary>A tab or the text after it does not fit, so that the line ends at the tab.</summary>
    Tab = 5,
}

/// <summary>A line of a <see cref="TextLayout"/>.</summary>
/// <param name="ParagraphIndex">The index of the paragraph in <see cref="TextLayoutInput.Paragraphs"/>.</param>
/// <param name="Start">The offset of the first character in the paragraph of the presentation.</param>
/// <param name="Length">The number of UTF-16 code units, with the white space and the line break at the end.</param>
/// <param name="Bounds">The box: the width of the content without the white space at its end, and the height of the line.</param>
/// <param name="BaselinePt">The position of the baseline; with a <c>fontAlgn</c> other than the baseline, the line on which the text is aligned.</param>
/// <param name="AscentPt">How far the text reaches above <paramref name="BaselinePt"/>.</param>
/// <param name="DescentPt">How far the text reaches below <paramref name="BaselinePt"/>.</param>
/// <param name="EndReason">Why the line ends.</param>
public sealed record LayoutLine(int ParagraphIndex, int Start, int Length, RectangleF Bounds, float BaselinePt, float AscentPt, float DescentPt, LineEndReason EndReason)
{
    /// <summary>Gets the width of the line divided by the width that its content has without justification: 1 when the line is not justified.</summary>
    public float JustificationRatio { get; init; } = 1;
}
#pragma warning restore PSR003
