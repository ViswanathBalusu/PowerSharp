// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>A text body that a page shows, kept for scene metrics and links.</summary>
/// <param name="Ref">The canonical ref of the shape.</param>
/// <param name="Body">The text.</param>
/// <param name="Layout">Its layout; every body is laid out once for a page.</param>
/// <param name="Transform">The matrix from the frame of the layout to the space of the shape matrix.</param>
/// <param name="Available">The place that the text may take, in the frame of the layout.</param>
/// <param name="Links">The hyperlinks.</param>
internal sealed record SceneText(string Ref, TextBody Body, TextLayout Layout, Matrix3x2 Transform, RectangleF Available, IReadOnlyList<TextLinkArea> Links)
{
    /// <summary>Gets the lines that are shown, or <see langword="null"/> for all: a page can have a part of a text.</summary>
    internal LineRange? Lines { get; init; }

    /// <summary>Gets what the camera of the shape makes of the place of the text, see <see cref="ElementContext.Projection"/>.</summary>
    internal Matrix3x2? Projection { get; init; }
}

/// <summary>Neighboring lines of a layout.</summary>
/// <param name="First">The index of the first.</param>
/// <param name="Count">Their number.</param>
internal readonly record struct LineRange(int First, int Count)
{
    internal bool Contains(int line)
    {
        return line >= First && line < First + Count;
    }
}

/// <summary>Where a hyperlink of a text is (FR-SCN-147).</summary>
/// <param name="Hyperlink">The hyperlink that a click follows.</param>
/// <param name="Paragraph">The index of the paragraph.</param>
/// <param name="Start">Where the linked text starts in the paragraph, as the layout counts.</param>
/// <param name="Length">Its length.</param>
/// <param name="Rectangles">The line boxes of the text, in the frame of the layout.</param>
internal sealed record TextLinkArea(Hyperlink Hyperlink, int Paragraph, int Start, int Length, IReadOnlyList<RectangleF> Rectangles)
{
    /// <summary>Gets the boxes of the linked text on a line.</summary>
    internal IReadOnlyList<RectangleF> GetRectangles(TextLayout layout, int line)
    {
        LayoutLine own = layout.Lines[line];
        int from = Math.Max(Start, own.Start);
        int to = Math.Min(Start + Length, own.Start + own.Length);
        return own.ParagraphIndex == Paragraph && to > from ? layout.GetRangeRectangles(Paragraph, from, to - from) : [];
    }
}
