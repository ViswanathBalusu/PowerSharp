// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>Makes the hyperlinks of a page and the transparent shapes of links that are not on text (spec 31 FR-IMP-260, FR-IMP-261, SR-IMP-016, SR-IMP-017).</summary>
/// <param name="guard">Receives PS3115 and PS3119, and cancels.</param>
/// <param name="slideOfPage">Finds the slide of the page with an index; <see langword="null"/> when it was not imported.</param>
internal sealed class LinkShapes(LimitGuard guard, Func<int, Slide?>? slideOfPage)
{
    /// <summary>Makes the hyperlink of a link.</summary>
    /// <param name="link">The link.</param>
    /// <returns>The hyperlink, or <see langword="null"/> when its page was not imported.</returns>
    public Hyperlink? ToHyperlink(PdfLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return link.Kind switch
        {
            PdfLinkKind.External when link.Address is { } address => Hyperlink.ToUrl(address),
            PdfLinkKind.Page when slideOfPage?.Invoke(link.PageIndex) is { } slide => Hyperlink.ToSlide(slide),
            PdfLinkKind.NextPage => Hyperlink.NextSlide,
            PdfLinkKind.PreviousPage => Hyperlink.PreviousSlide,
            PdfLinkKind.FirstPage => Hyperlink.FirstSlide,
            PdfLinkKind.LastPage => Hyperlink.LastSlide,
            _ => null,
        };
    }

    /// <summary>Adds a transparent rectangle for each area of links.</summary>
    /// <param name="shapes">The shapes of the slide.</param>
    /// <param name="links">The links.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <param name="visible">The part of the slide that shows the page; nothing outside of it is added.</param>
    /// <param name="most">The most shapes; the other links are left out (PS3119).</param>
    /// <returns>The number of shapes.</returns>
    public int AddTo(ShapeCollection shapes, IEnumerable<PdfLink> links, in PdfMatrix toSlide, in PdfRectangle visible, int most = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(links);
        int count = 0;
        foreach (PdfLink link in links)
        {
            guard.ThrowIfCancellationRequested();
            if (ToHyperlink(link) is not { } target)
            {
                guard.Aggregator?.Report(DiagnosticDescriptors.PdfLinkDropped);
                continue;
            }

            for (int i = 0; i < Math.Max(1, link.Areas.Length / 4); i++)
            {
                PdfRectangle area = link.Areas.IsDefaultOrEmpty ? link.Bounds : PdfRectangle.Around(link.Areas.AsSpan().Slice(4 * i, 4));
                PdfRectangle place = toSlide.TransformBounds(area).Intersect(visible);
                if (place.IsEmpty)
                {
                    continue;
                }

                if (count == most)
                {
                    guard.Aggregator?.Report(DiagnosticDescriptors.PdfLimitReached);
                    return count;
                }

                Add(shapes, place, target);
                count++;
            }
        }

        return count;
    }

    // The fill is there but transparent: a shape without a fill reacts at its outline only.
    private static void Add(ShapeCollection shapes, in PdfRectangle place, Hyperlink target)
    {
        Length x = PageToSlideTransform.ToEmu(place.X0);
        Length y = PageToSlideTransform.ToEmu(place.Y0);

        // Without the default of the theme for shapes, which can have a shadow.
        var shape = new AutoShape
        {
            DeclaredGeometry = PresetGeometry.Create(PresetShape.Rectangle),
            DeclaredTransform = new DeclaredTransform(new Point2D(x, y), new Size2D(PageToSlideTransform.ToEmu(place.X1) - x, PageToSlideTransform.ToEmu(place.Y1) - y), null, null, null),
        };
        shapes.Add(shape);
        shape.Name = "Link " + shape.Id.ToString(CultureInfo.InvariantCulture);
        shape.Format.Fill = Fill.Solid(ColorSpec.FromHex("FFFFFF").WithAlpha(Ratio.Zero));
        shape.Format.Line = new LineProperties(fill: Fill.None);
        shape.ClickAction = target;
    }
}
