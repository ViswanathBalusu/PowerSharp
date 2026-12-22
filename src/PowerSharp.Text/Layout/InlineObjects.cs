// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>An inline object at its place (FR-LYT-207). Its provider draws it.</summary>
/// <param name="ObjectId">The handle of the object from <see cref="LayoutInline.Object"/>.</param>
/// <param name="ParagraphIndex">The index of the paragraph.</param>
/// <param name="LineIndex">The index of the line in <see cref="TextLayout.Lines"/>.</param>
/// <param name="Bounds">The box from the ascent to the descent of the object, in points in the frame of the layout.</param>
/// <param name="BaselinePt">The position of the baseline that the object stands on.</param>
/// <param name="Scale">The factor on the metrics that the provider gave: the font scale of the autofit.</param>
public sealed record PositionedInlineObject(int ObjectId, int ParagraphIndex, int LineIndex, RectangleF Bounds, float BaselinePt, float Scale);

/// <summary>Places inline objects: one cluster that no line divides, with the width, ascent and descent that the provider gave.</summary>
internal static class InlineObjects
{
    /// <summary>Gets the place of an object.</summary>
    /// <param name="inline">The object.</param>
    /// <param name="left">The left edge.</param>
    /// <param name="baseline">The baseline.</param>
    /// <param name="fontScale">The font scale of the autofit, which also scales objects.</param>
    /// <param name="paragraphIndex">The index of the paragraph.</param>
    /// <param name="lineIndex">The index of the line.</param>
    internal static PositionedInlineObject Place(LayoutInline.Object inline, double left, double baseline, float fontScale, int paragraphIndex, int lineIndex)
    {
        InlineObjectMetrics metrics = inline.Metrics;
        double ascent = (double)metrics.AscentPt * fontScale;
        var bounds = new RectangleF((float)left, (float)(baseline - ascent), metrics.WidthPt * fontScale, (float)(ascent + ((double)metrics.DescentPt * fontScale)));
        return new PositionedInlineObject(inline.ObjectId, paragraphIndex, lineIndex, bounds, (float)baseline, fontScale);
    }
}
#pragma warning restore PSR003
