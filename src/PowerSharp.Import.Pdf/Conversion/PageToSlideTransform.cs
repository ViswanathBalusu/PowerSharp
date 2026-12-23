// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>How a page is fitted into a slide (spec 31 FR-IMP-273). It becomes public with <c>PdfImportOptions</c>.</summary>
internal enum PageFit
{
    /// <summary>The whole page, as large as the slide allows, in its center.</summary>
    Contain = 0,

    /// <summary>The slide is covered, and what does not fit is outside of it.</summary>
    Cover,

    /// <summary>The page is stretched to the size of the slide.</summary>
    Stretch,

    /// <summary>The original size, from the top left corner.</summary>
    None,
}

/// <summary>Maps the default user space of a page to a slide in points, y down (spec 31 section 6.1, SR-IMP-001).</summary>
internal static class PageToSlideTransform
{
    /// <summary>Makes the transform.</summary>
    /// <param name="page">The geometry of the page.</param>
    /// <param name="slideWidth">The width of the slide in points.</param>
    /// <param name="slideHeight">The height of the slide in points.</param>
    /// <param name="fit">How the page is fitted.</param>
    /// <returns>The transform.</returns>
    public static PdfMatrix Create(in PageGeometry page, double slideWidth, double slideHeight, PageFit fit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(slideWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(slideHeight);
        double unit = page.UserUnit;
        double w = page.Box.Width * unit;
        double h = page.Box.Height * unit;

        // Step 1: the origin at the top left of the box, y down.
        var toPage = new PdfMatrix(unit, 0, 0, -unit, -page.Box.X0 * unit, page.Box.Y1 * unit);

        // Step 2: the rotation, clockwise as displayed.
        PdfMatrix rotate = page.Rotation switch
        {
            90 => new PdfMatrix(0, 1, -1, 0, h, 0),
            180 => new PdfMatrix(-1, 0, 0, -1, w, h),
            270 => new PdfMatrix(0, -1, 1, 0, 0, w),
            _ => PdfMatrix.Identity,
        };

        // Step 3: the fit.
        double width = page.Width;
        double height = page.Height;
        double scaleX = slideWidth / width;
        double scaleY = slideHeight / height;
        PdfMatrix place = fit switch
        {
            PageFit.Contain => Centered(Math.Min(scaleX, scaleY)),
            PageFit.Cover => Centered(Math.Max(scaleX, scaleY)),
            PageFit.Stretch => new PdfMatrix(scaleX, 0, 0, scaleY, 0, 0),
            PageFit.None => PdfMatrix.Identity,
            _ => throw new ArgumentOutOfRangeException(nameof(fit), fit, "The fit is not a member of PageFit."),
        };
        return toPage * rotate * place;

        PdfMatrix Centered(double scale)
        {
            // The side that decided the scale fits exactly.
            double x = scale == scaleX ? 0 : (slideWidth - (scale * width)) / 2;
            double y = scale == scaleY ? 0 : (slideHeight - (scale * height)) / 2;
            return new PdfMatrix(scale, 0, 0, scale, x, y);
        }
    }
    /// <summary>Rounds a coordinate in points to EMU, half away from zero. It is applied once, to the final coordinates of a shape.</summary>
    /// <param name="points">The coordinate; one beyond the range of a drawing is moved to its end.</param>
    /// <returns>The coordinate.</returns>
    public static Length ToEmu(double points)
    {
        // ST_Coordinate goes to 27,273,042,316,900 EMU (ECMA-376 part 1, section 20.1.10.16).
        const double Max = 27_273_042_316_900 / 12_700.0;
        return Length.FromPoints(double.IsNaN(points) ? 0 : Math.Clamp(points, -Max, Max));
    }
}
