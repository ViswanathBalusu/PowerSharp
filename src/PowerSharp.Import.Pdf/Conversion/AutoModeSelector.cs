// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Text;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>Chooses the mode of each page for <see cref="PdfImportMode.Auto"/> (T31.20.02, spec 31 section 6.8 and FR-IMP-277).</summary>
internal static class AutoModeSelector
{
    /// <summary>The <see cref="ImportedUnitReport.FallbackReason"/> of a page of which much has to be drawn, because shapes cannot show it.</summary>
    public const string RasterArea = "rasterArea";

    /// <summary>The <see cref="ImportedUnitReport.FallbackReason"/> of a page that is a scan or another picture.</summary>
    public const string ImageOnly = "imageOnly";

    /// <summary>The part of a page from which on what has to be drawn makes the page a picture.</summary>
    public const double LeastRasterArea = 0.25;

    /// <summary>The part of a page that the images of a page without text cover at least when it is one picture.</summary>
    public const double LeastImageArea = 0.5;

    /// <summary>Tells whether a page is only a picture: it has no text, and images cover at least half of it.</summary>
    /// <param name="marks">The marks of the page.</param>
    /// <param name="box">The box of the page.</param>
    /// <returns><see langword="true"/> when it is one.</returns>
    public static bool IsImageOnly(IReadOnlyList<PageMark> marks, in PdfRectangle box)
    {
        ArgumentNullException.ThrowIfNull(marks);
        var images = new CoverageGrid(box);
        return AddImages(marks, images) && images.Fraction >= LeastImageArea;
    }

    /// <summary>Chooses the mode of a page that is not only a picture.</summary>
    /// <param name="plan">What the page becomes in the editable mode.</param>
    /// <param name="most">The most shapes of a slide.</param>
    /// <param name="visible">The part of the slide that shows the page.</param>
    /// <returns>The mode with its reason.</returns>
    public static ChosenMode Choose(EditablePlan plan, int most, in PdfRectangle visible)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Count > most)
        {
            return new ChosenMode(PdfImportMode.PictureWithText, ModeFallbacks.ShapeLimit);
        }

        var drawn = new CoverageGrid(visible);
        foreach (PdfRectangle bounds in plan.ListDrawnBounds())
        {
            drawn.Add(bounds);
        }

        return drawn.Fraction >= LeastRasterArea ? new ChosenMode(PdfImportMode.PictureWithText, RasterArea) : new ChosenMode(PdfImportMode.Editable);
    }

    // Returns false for a page with text, transparent text included: that is what a scan has whose text was recognized before.
    private static bool AddImages(IReadOnlyList<PageMark> marks, CoverageGrid images)
    {
        foreach (PageMark mark in marks)
        {
            switch (mark)
            {
                case TextMark:
                    return false;

                case GroupMark group:
                    if (!AddImages(group.Marks, images))
                    {
                        return false;
                    }

                    break;

                case ImageMark { Alpha: > 0 } image:
                    PdfRectangle bounds = image.Matrix.TransformBounds(new PdfRectangle(0, 0, 1, 1));
                    images.Add(image.Clip is { } clip ? bounds.Intersect(clip.Bounds) : bounds);
                    break;
            }
        }

        return true;
    }
}
