// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Scene;

/// <summary>Places the slides of a handout page and draws them (FR-SCN-321, FR-SCN-322, spec 24 section 6.14).</summary>
/// <remarks>
/// Measured in PowerPoint, for all kinds, portrait and landscape pages and slides of 16:9 and 4:3: the cells divide the middle of the page without gaps, also when the
/// master has a header or a footer, and every slide leaves a margin in its cell. The constants below are all there is to it.
/// </remarks>
internal static class HandoutGrid
{
    // The area of the cells, in sizes of the page.
    private const float AreaWidth = 0.9f;
    private const float AreaHeight = 0.87f;

    // What a slide leaves free of its cell, in sizes of the page: half of it on each side.
    private const float MarginWidth = 0.04f;
    private const float MarginHeight = 0.07f;

    /// <summary>Gets the area of a page that holds slides, or the comments on the pages after them.</summary>
    internal static RectangleF GetArea(SizeF page)
    {
        return new RectangleF(page.Width * (1 - AreaWidth) / 2, page.Height * (1 - AreaHeight) / 2, page.Width * AreaWidth, page.Height * AreaHeight);
    }

    /// <summary>Gets the cells for slides on a page, in the order in which slides fill them.</summary>
    /// <param name="page">The size of the page in points.</param>
    /// <param name="kind">The grid and its order.</param>
    internal static RectangleF[] GetCells(SizeF page, HandoutKind kind)
    {
        bool isLandscape = page.Width > page.Height;
        (int columns, int rows) = GetGrid(kind, isLandscape);
        RectangleF area = GetArea(page);
        var size = new SizeF(area.Width / columns, area.Height / rows);
        bool byColumn = kind is HandoutKind.FourVertical or HandoutKind.SixVertical or HandoutKind.NineVertical || (kind == HandoutKind.Three && !isLandscape);
        var cells = new RectangleF[HandoutPageBuilder.SlotsPerPage(kind)];
        for (int i = 0; i < cells.Length; i++)
        {
            (int column, int row) = byColumn ? (i / rows, i % rows) : (i % columns, i / columns);
            cells[i] = new RectangleF(area.X + (column * size.Width), area.Y + (row * size.Height), size.Width, size.Height);
        }

        return cells;
    }

    /// <summary>Gets how far the note lines of a slide are from it: in the cell at its right, or below it on a landscape page. Only a page of three slides has them.</summary>
    internal static Vector2? GetLinesOffset(SizeF page, HandoutKind kind)
    {
        RectangleF area = GetArea(page);
        return kind != HandoutKind.Three ? null
            : page.Width > page.Height ? new Vector2(0, area.Height / 2)
            : new Vector2(area.Width / 2, 0);
    }

    /// <summary>Gets the place of a slide in a cell.</summary>
    /// <param name="slide">The size of the slide in points.</param>
    /// <param name="cell">The cell.</param>
    /// <param name="page">The size of the page.</param>
    /// <param name="captionHeight">The height that has to stay free below the slide.</param>
    /// <returns>The place, or <see langword="null"/> when the page has no room for slides.</returns>
    /// <remarks>PowerPoint draws a slide that comes near its full or half size in that size.</remarks>
    internal static RectangleF? GetSlidePlace(SizeF slide, RectangleF cell, SizeF page, float captionHeight = 0)
    {
        double scale = Math.Min(
            (cell.Width - (MarginWidth * page.Width)) / (double)slide.Width,
            (cell.Height - Math.Max(MarginHeight * page.Height, 2 * captionHeight)) / (double)slide.Height);
        if (!(scale > 0) || !double.IsFinite(scale))
        {
            return null;
        }

        scale = Math.Round(100 * scale) switch
        {
            >= 94 and <= 120 => 1,
            >= 47 and <= 60 => 0.5,
            _ => scale,
        };
        var size = new SizeF((float)(slide.Width * scale), (float)(slide.Height * scale));
        return new RectangleF(cell.X + ((cell.Width - size.Width) / 2), cell.Y + ((cell.Height - size.Height) / 2), size.Width, size.Height);
    }

    /// <summary>Draws the slides of a handout page.</summary>
    internal static void Emit(PageBuildState page)
    {
        HandoutPageLayout layout = HandoutPageBuilder.LayoutOf(page.Options);
        SizeF size = PageGeometry.GetSize(page.Request);
        RectangleF[] cells = GetCells(size, layout.Kind);
        Vector2? linesOffset = GetLinesOffset(size, layout.Kind);
        IReadOnlyList<Slide> slides = page.Request.Slides;
        for (int i = 0; i < Math.Min(cells.Length, slides.Count) && !page.Budget.IsCommandBudgetSpent(); i++)
        {
            page.CancellationToken.ThrowIfCancellationRequested();
            Slide slide = slides[i];
            string reference = ElementRef.Of(slide).ToString();
            try
            {
                using var scope = EmissionScope.Open(page.Builder);
                SizeF slideSize = PageGeometry.GetSize(page.Snapshot, new PageRef(ScenePageKind.Slide, slide.Index, ElementRef.Of(slide)));
                if (GetSlidePlace(slideSize, cells[i], size, layout.PrintSlideNumbers ? HandoutSlotDecorations.NumberHeight : 0) is not { } place)
                {
                    continue;
                }

                using (PageStructureTagger.OpenSlide(page, slide, place))
                {
                    _ = SlideImageEmitter.Draw(page, slide, place);
                }

                // What is around the slide says nothing.
                if (page.Options.Structure == StructureMode.Tagged && (layout.FrameSlides || linesOffset is not null || layout.PrintSlideNumbers))
                {
                    page.Builder.BeginArtifact(ArtifactKind.Layout);
                }

                if (layout.FrameSlides)
                {
                    HandoutSlotDecorations.DrawFrame(page.Builder, place);
                }

                if (linesOffset is { } offset)
                {
                    HandoutSlotDecorations.DrawLines(page.Builder, place with { X = place.X + offset.X, Y = place.Y + offset.Y });
                }

                if (layout.PrintSlideNumbers)
                {
                    HandoutSlotDecorations.DrawNumber(page, slide.Number, place);
                }
            }
            catch (Exception exception) when (page.IsDrawingFailure(exception))
            {
                page.ReportOnce(DiagnosticDescriptors.ElementEmissionFailed, reference, reference);
            }
        }
    }

    private static (int Columns, int Rows) GetGrid(HandoutKind kind, bool isLandscape)
    {
        return kind switch
        {
            HandoutKind.One => (1, 1),
            HandoutKind.Two => isLandscape ? (2, 1) : (1, 2),

            // The other half is for writing.
            HandoutKind.Three => isLandscape ? (3, 2) : (2, 3),
            HandoutKind.FourHorizontal or HandoutKind.FourVertical => (2, 2),
            HandoutKind.SixHorizontal or HandoutKind.SixVertical => isLandscape ? (3, 2) : (2, 3),
            _ => (3, 3),
        };
    }
}
