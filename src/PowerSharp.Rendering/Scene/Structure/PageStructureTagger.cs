// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>The structure of pages that show slides as pictures: notes pages and handouts (FR-SCN-409).</summary>
internal static class PageStructureTagger
{
    /// <summary>Gets the alternate text of the picture of a slide: "Slide N: title", or "Slide N" without a title.</summary>
    internal static string Describe(Slide slide)
    {
        string number = FormattableString.Invariant($"Slide {slide.Number}");
        return StructureContext.GetTitle(slide) is { } title ? number + ": " + title : number;
    }

    /// <summary>Opens the figure of a slide on a handout. Its content has no structure of its own.</summary>
    /// <param name="page">The page.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="place">Where the slide is on the page.</param>
    internal static EmissionScope OpenSlide(PageBuildState page, Slide slide, RectangleF place)
    {
        DisplayListBuilder builder = page.Builder;
        var scope = EmissionScope.Open(builder);
        if (page.Options.Structure == StructureMode.Tagged)
        {
            builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.Figure, alternateText: Describe(slide), boundingBox: place)));
        }

        return scope;
    }
}
