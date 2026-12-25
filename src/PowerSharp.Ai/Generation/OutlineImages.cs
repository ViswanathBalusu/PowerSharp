// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Builder;

namespace PowerSharp.Ai.Generation;

/// <summary>Finds and takes out the pictures of an outline.</summary>
internal static class OutlineImages
{
    /// <summary>Lists the slides of an outline with their places, those of the sections included.</summary>
    internal static IEnumerable<(string Pointer, OutlineSlide Slide)> SlidesOf(DeckOutline outline)
    {
        return outline.Slides.Select(static (slide, i) => ("/slides/" + FeatureSettings.Number(i), slide))
            .Concat(outline.Sections.SelectMany(static (section, s) => section.Slides.Select((slide, i) => ("/sections/" + FeatureSettings.Number(s) + "/slides/" + FeatureSettings.Number(i), slide))));
    }

    /// <summary>Lists the pictures of a slide with their places.</summary>
    internal static IEnumerable<(string Pointer, OutlineImage Image)> ImagesOf(string pointer, OutlineSlide slide)
    {
        return new (string Pointer, OutlineImage? Image)[] { (pointer + "/image", slide.Image), (pointer + "/left/image", slide.Left?.Image), (pointer + "/right/image", slide.Right?.Image) }
            .Where(static item => item.Image is not null)
            .Select(static item => (item.Pointer, item.Image!));
    }

    /// <summary>Makes an outline that has only some of the pictures.</summary>
    /// <param name="outline">The outline.</param>
    /// <param name="keep">Says whether a source stays.</param>
    /// <returns>The outline. A slide that was only for a picture gets the layout that suits what is left.</returns>
    internal static DeckOutline Only(DeckOutline outline, Func<string, bool> keep)
    {
        return outline with
        {
            Slides = [.. outline.Slides.Select(OfSlide)],
            Sections = [.. outline.Sections.Select(section => section with { Slides = [.. section.Slides.Select(OfSlide)] })],
        };

        OutlineSlide OfSlide(OutlineSlide slide)
        {
            OutlineImage? image = OfImage(slide.Image);
            return slide with
            {
                Kind = image is null && slide.Kind == SlideKind.Picture ? null : slide.Kind,
                Image = image,
                Left = slide.Left is { } left ? left with { Image = OfImage(left.Image) } : null,
                Right = slide.Right is { } right ? right with { Image = OfImage(right.Image) } : null,
            };
        }

        OutlineImage? OfImage(OutlineImage? image)
        {
            return image is not null && keep(image.Source) ? image : null;
        }
    }
}
