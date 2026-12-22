// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Places the slides of a handout page and draws them (FR-SCN-321, FR-SCN-322, spec 24 section 6.14).</summary>
internal static class HandoutGrid
{
    private const float Margin = 36f;
    private const float Band = 36f;
    private const float Gap = 18f;

    /// <summary>Gets the places for slides on a page, in the order in which slides fill them.</summary>
    /// <param name="page">The size of the page in points.</param>
    /// <param name="kind">The grid and its order.</param>
    /// <param name="hasHeader">Whether the page has a band for the header or the date.</param>
    /// <param name="hasFooter">Whether the page has a band for the footer or the page number.</param>
    internal static RectangleF[] GetPlaces(SizeF page, HandoutKind kind, bool hasHeader, bool hasFooter)
    {
        (int columns, int rows) = kind switch
        {
            HandoutKind.One => (1, 1),
            HandoutKind.Two => (1, 2),
            HandoutKind.Three => (1, 3),
            HandoutKind.FourHorizontal or HandoutKind.FourVertical => (2, 2),
            HandoutKind.SixHorizontal or HandoutKind.SixVertical => (2, 3),
            _ => (3, 3),
        };
        bool byColumn = kind is HandoutKind.FourVertical or HandoutKind.SixVertical or HandoutKind.NineVertical;
        float top = Margin + (hasHeader ? Band : 0);
        float bottom = Margin + (hasFooter ? Band : 0);
        float width = Math.Max(0, (page.Width - (2 * Margin) - ((columns - 1) * Gap)) / columns);
        float height = Math.Max(0, (page.Height - top - bottom - ((rows - 1) * Gap)) / rows);
        var places = new RectangleF[columns * rows];
        for (int i = 0; i < places.Length; i++)
        {
            (int column, int row) = byColumn ? (i / rows, i % rows) : (i % columns, i / columns);

            // The right half of a row of three is for writing.
            places[i] = new RectangleF(
                Margin + (column * (width + Gap)), top + (row * (height + Gap)), kind == HandoutKind.Three ? width / 2 : width, height);
        }

        return places;
    }

    /// <summary>Draws the slides of a handout page.</summary>
    internal static void Emit(PageBuildState page)
    {
        HandoutKind kind = HandoutPageBuilder.LayoutOf(page.Options).Kind;

        // Without a handout master there is nothing in the bands.
        HandoutMaster? master = page.Snapshot.Presentation.HandoutMaster;
        bool Has(PlaceholderType type)
        {
            return master is not null && HandoutPageBuilder.IsPlaceholderDrawn(type, master.HeaderFooter);
        }

        RectangleF[] places = GetPlaces(
            PageGeometry.GetSize(page.Snapshot, page.Request.Page),
            kind,
            Has(PlaceholderType.Header) || Has(PlaceholderType.DateTime),
            Has(PlaceholderType.Footer) || Has(PlaceholderType.SlideNumber));
        IReadOnlyList<Slide> slides = page.Request.Slides;
        for (int i = 0; i < Math.Min(places.Length, slides.Count) && !page.Budget.IsCommandBudgetSpent(); i++)
        {
            page.CancellationToken.ThrowIfCancellationRequested();
            string slide = ElementRef.Of(slides[i]).ToString();
            try
            {
                using var scope = EmissionScope.Open(page.Builder);
                if (page.Options.Structure == StructureMode.Tagged)
                {
                    // T24.15.07 makes figures of the slides.
                    page.Builder.BeginArtifact(ArtifactKind.Layout);
                }

                _ = SlideImageEmitter.Draw(page, slides[i], places[i]);
            }
            catch (Exception exception) when (page.IsDrawingFailure(exception))
            {
                page.ReportOnce(DiagnosticDescriptors.ElementEmissionFailed, slide, slide);
            }
        }
    }
}
