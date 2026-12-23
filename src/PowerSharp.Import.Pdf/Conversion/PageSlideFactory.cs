// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>Makes the slides of pages (spec 31 FR-IMP-270, FR-IMP-272).</summary>
internal static class PageSlideFactory
{
    private const long MinSide = 914_400;
    private const long MaxSide = 51_206_400;
    private const double EmuPerPoint = 12_700;

    /// <summary>Checks the options that depend on the presentation. It is called before the presentation changes.</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">The position is after the end, the layout is not one of the presentation, or the presentation has no master.</exception>
    public static void Check(Presentation target, PdfImportOptions options)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        if (options.InsertAt > target.Slides.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.InsertAt, "The position InsertAt is after the end of the presentation.");
        }

        if (options.Layout is { } layout && !target.Masters.Any(master => ReferenceEquals(master, layout.Master)))
        {
            throw new ArgumentException("The layout is not one of the presentation.", nameof(options));
        }

        if (target.Masters.Count == 0)
        {
            throw new ArgumentException("The presentation has no slide master.", nameof(target));
        }
    }

    /// <summary>Adds slides.</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <param name="count">The number of slides.</param>
    /// <returns>The slides in their order.</returns>
    public static IReadOnlyList<Slide> Add(Presentation target, PdfImportOptions options, int count)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        List<Slide> slides = [];
        if (count > 0)
        {
            SlideLayout layout = options.Layout ?? GetBlank(target.Masters[0]);
            int position = options.InsertAt ?? target.Slides.Count;
            for (int i = 0; i < count; i++)
            {
                slides.Add(target.Slides.Insert(position + i, layout));
            }
        }

        return slides;
    }

    /// <summary>Calculates the size of slides for a page: that of the page, scaled uniformly into the range that slides can have.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The size. Only a page that is more than 56 times as long as wide has another shape than its slide.</returns>
    public static SlideSize GetSize(in PageGeometry page)
    {
        double width = page.Width * EmuPerPoint;
        double height = page.Height * EmuPerPoint;
        double scale = Math.Max(1, MinSide / Math.Min(width, height));
        scale = Math.Min(scale, MaxSide / Math.Max(width, height));
        return new SlideSize(ToSide(width * scale), ToSide(height * scale));
    }

    // The blank layout of a template may have a date, a footer and a number; a new one has nothing, as its slides show the page only.
    private static SlideLayout GetBlank(SlideMaster master)
    {
        if (master.Layouts.FindByType(SlideLayoutType.Blank) is { } blank)
        {
            return blank;
        }

        SlideLayout created = master.Layouts.Add(SlideLayoutType.Blank, "Blank");
        foreach (Shape shape in created.Shapes.Shapes.Where(static shape => shape.Placeholder is not null).ToArray())
        {
            created.Shapes.Shapes.Remove(shape);
        }

        return created;
    }

    private static Length ToSide(double emu)
    {
        return new Length(Math.Clamp((long)Math.Round(emu, MidpointRounding.AwayFromZero), MinSide, MaxSide));
    }
}
