// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Layout;

/// <summary>A line of a body with its metrics, before it is aligned and its glyphs have their places.</summary>
/// <param name="ParagraphIndex">The index of the paragraph.</param>
/// <param name="Paragraph">The paragraph with its lines.</param>
/// <param name="Line">The line.</param>
/// <param name="Metrics">The vertical metrics.</param>
/// <param name="BeforePt">The space above the line: that before the paragraph for its first line, else 0.</param>
/// <param name="AfterPt">The space below the line: that after the paragraph for its last line, else 0.</param>
/// <param name="Bullet">The bullet of the paragraph for its first line, or <see langword="null"/>.</param>
internal sealed record FlowLine(int ParagraphIndex, BrokenParagraph Paragraph, BrokenLine Line, LineMetrics Metrics, double BeforePt, double AfterPt, BulletBox? Bullet)
{
    /// <summary>Gets or sets the top of the line box from the top of the block, in points.</summary>
    internal double TopPt { get; set; }

    /// <summary>Gets or sets the index of the column.</summary>
    internal int Column { get; set; }

    /// <summary>Gets or sets the space above the line that counts: none at the top of a column.</summary>
    internal double GapPt { get; set; }

    /// <summary>Gets the end of the text when this is the last line.</summary>
    internal double BottomPt => TopPt + Metrics.BottomPt;
}
