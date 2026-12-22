// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Conversion;

/// <summary>
/// Extracts the text of a slide in reading order (spec 34 section 6.6, FR-LOW-123): title and centered title first, then by row
/// band (2% of the slide height), horizontal position (mirrored when the presentation is right to left), top and z-order. Each
/// shape or group child is one item, placed by its bounds on the slide.
/// </summary>
internal static class ReadingOrderExtractor
{
    // Row bands are floor(top / (0.02 × height)), computed exactly as floor(top × 50 / height).
    private const long BandsPerHeight = 50;

    internal static string ExtractShapeText(Slide slide, TraversalSources sources)
    {
        Presentation presentation = slide.Presentation!;
        long height = presentation.SlideSize.Height.Emu;
        bool rightToLeft = presentation.Settings.EffectiveRightToLeft;
        var items = new List<Item>();
        foreach (ShapeItem item in PresentationTraversal.Shapes(slide))
        {
            if (sources.ParagraphsOf(item.Shape) is not { } paragraphs || DocumentOrderExtractor.GetShapeText(paragraphs) is not { } text)
            {
                continue;
            }

            Rect2D bounds = item.Shape.GetSlideBounds();
            long top = bounds.Y.Emu;
            (long band, long remainder) = Math.DivRem(top * BandsPerHeight, height);
            if (remainder < 0)
            {
                band--;
            }

            bool title = item.Shape.Placeholder is { Type: PlaceholderType.Title or PlaceholderType.CenteredTitle };
            long horizontal = rightToLeft ? -bounds.Right.Emu : bounds.X.Emu;
            items.Add(new Item(title ? 0 : 1, band, horizontal, top, items.Count, text));
        }

        // The z-order index makes every key unique, so the unstable sort is deterministic.
        items.Sort(static (a, b) => (a.Group, a.Band, a.Horizontal, a.Top, a.Order).CompareTo((b.Group, b.Band, b.Horizontal, b.Top, b.Order)));
        var joiner = new ShapeTextJoiner();
        foreach (Item item in items)
        {
            joiner.Add(item.Text);
        }

        return joiner.Build();
    }

    private readonly record struct Item(int Group, long Band, long Horizontal, long Top, int Order, string Text);
}
