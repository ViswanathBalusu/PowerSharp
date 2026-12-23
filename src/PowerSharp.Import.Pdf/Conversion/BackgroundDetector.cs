// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Text;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>The background of a page.</summary>
/// <param name="Color">The color.</param>
/// <param name="Mark">The mark that paints it and must not become a shape, or <see langword="null"/> for the white of the paper.</param>
internal readonly record struct PageBackground(PdfRgb Color, PageMark? Mark)
{
    /// <summary>Sets the background of a slide.</summary>
    /// <param name="slide">The slide.</param>
    public void ApplyTo(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        slide.Background.Properties = new BackgroundProperties(PaintMapper.ToSolid(Color, 1), EffectList.Empty);
    }
}

/// <summary>Finds the color that a page starts with (spec 31 FR-IMP-274).</summary>
internal static class BackgroundDetector
{
    private const double MinCoverage = 0.98;

    // The clip of a background is the page or a few rectangles; a longer chain is not followed.
    private const int MaxClips = 64;

    /// <summary>Gets the white of the paper.</summary>
    public static PageBackground White => new(new PdfRgb(255, 255, 255), null);

    /// <summary>Gets the background.</summary>
    /// <param name="marks">The marks of the page in painting order.</param>
    /// <param name="page">The box of the page.</param>
    /// <returns>The color of the first mark that paints something when it is one opaque color on nearly the whole page, and white otherwise.</returns>
    public static PageBackground Detect(IReadOnlyList<PageMark> marks, in PdfRectangle page)
    {
        ArgumentNullException.ThrowIfNull(marks);
        foreach (PageMark mark in marks)
        {
            if (mark is TextMark { IsInvisible: true } or PathMark { Fill: null, Stroke: null })
            {
                continue;
            }

            return mark is PathMark path && Covers(path, page) ? new PageBackground(path.Fill!.Color, path) : White;
        }

        return White;
    }

    private static bool Covers(PathMark mark, in PdfRectangle page)
    {
        if (mark is not { Fill.Pattern: null, Stroke: null, SoftMask: null, Alpha: >= 1, BlendMode: PdfBlendMode.Normal } || (mark.Clip?.Count ?? 0) > MaxClips
            || PathConverter.ToRectangle(mark.Path) is not { } area)
        {
            return false;
        }

        area = area.Intersect(page);
        for (ClipChain? clip = mark.Clip; clip is not null; clip = clip.Parent)
        {
            if (PathConverter.ToRectangle(clip.Path) is not { } part)
            {
                return false;
            }

            area = area.Intersect(part);
        }

        return !area.IsEmpty && area.Width * area.Height >= MinCoverage * page.Width * page.Height;
    }
}
