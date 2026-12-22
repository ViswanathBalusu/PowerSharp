// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>What the structure of a page is decided from (spec 24 section 6.17).</summary>
internal static class StructureContext
{
    /// <summary>Gets the title of the structure element of a page: the slide title on one line, else "Slide N" (FR-SCN-403).</summary>
    internal static string PageTitle(PageBuildRequest request)
    {
        SlideBase source = request.Source;
        if (source.GetTitle() is { } title && !string.IsNullOrWhiteSpace(title))
        {
            return title.ReplaceLineEndings(" ").Replace('\v', ' ');
        }

        int number = source is Slide slide ? slide.Number : request.Page.Index + 1;
        return FormattableString.Invariant($"Slide {number}");
    }

    /// <summary>
    /// Tells whether a shape belongs to the layout or master of the page. It is drawn inside an artifact, which holds no structure
    /// elements (FR-SCN-405).
    /// </summary>
    internal static bool IsInherited(Shape shape, PageBuildState page)
    {
        return shape.FindAncestor<SlideBase>() is { } owner && !ReferenceEquals(owner, page.Request.Source);
    }
}
