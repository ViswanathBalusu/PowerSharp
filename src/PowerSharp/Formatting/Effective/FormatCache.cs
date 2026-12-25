// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Formatting;

/// <summary>
/// The effective formatting of shapes and pages, cached until the presentation changes (FR-FMT-208, FR-ARC-031). Readers of one version share one snapshot and any number of threads
/// can read at once (NFR-FMT-007); a detached node is computed every time.
/// </summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class FormatCache
{
    private static readonly EffectiveGroup<Shape, EffectiveShapeFormat> s_shape = new("EffectiveShapeFormat", static shape => FormatResolver.Resolve(FormatQuery.Of(shape, null)));
    private static readonly EffectiveGroup<SlideBase, EffectiveBackground> s_background = new("EffectiveBackground", BackgroundResolution.Resolve);

    internal static EffectiveShapeFormat Get(Shape shape, SlideBase? page)
    {
        // A shape seen from another page (a layout shape drawn on a slide) takes its theme from that page, so it is not cached.
        return page is null || ReferenceEquals(page, shape.FindAncestor<SlideBase>())
            ? s_shape.Get(shape)
            : FormatResolver.Resolve(FormatQuery.Of(shape, page));
    }

    internal static EffectiveBackground Get(SlideBase page)
    {
        return s_background.Get(page);
    }
}
