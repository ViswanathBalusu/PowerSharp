// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Vision;

/// <summary>How a contact sheet is made (FR-AIX-174).</summary>
public sealed record ContactSheetOptions
{
    /// <summary>Gets the slides: all that are not hidden unless given.</summary>
    public PageSelection Slides { get; init; } = PageSelection.AllSlides;

    /// <summary>Gets the number of columns, or <see langword="null"/> for the one that makes the slides largest.</summary>
    public int? Columns { get; init; }

    /// <summary>Gets the most pixels of the longer side: 1,568 unless given.</summary>
    public int MaxLongEdge { get; init; } = VisionProfiles.Standard.MaxLongEdge;

    /// <summary>Gets the most pixels of the image: 1,150,000 unless given.</summary>
    public long MaxPixels { get; init; } = VisionProfiles.Standard.MaxPixels;

    /// <summary>Gets the format of the image.</summary>
    public VisionImageFormat Format { get; init; } = VisionImageFormat.Png;

    /// <summary>Gets the quality of a JPEG image, from 1 to 100.</summary>
    public int JpegQuality { get; init; } = 85;

    /// <summary>Gets how the image shows colors, as <see cref="VisionRenderOptions.Simulation"/>.</summary>
    public VisionSimulation Simulation { get; init; } = VisionSimulation.None;

    /// <summary>
    /// Gets how the slides are drawn; <see cref="RenderOptions.MaxDegreeOfParallelism"/> limits how many are drawn at a time, and
    /// <see cref="RenderOptions.Progress"/> hears of each slide that is in the sheet (FR-AIX-143).
    /// </summary>
    public RenderOptions Render { get; init; } = new();

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Slides);
        ArgumentNullException.ThrowIfNull(Render);
        ArgumentOutOfRangeException.ThrowIfLessThan(Columns ?? 1, 1, nameof(Columns));
        new VisionBudget(MaxLongEdge, MaxPixels).Validate();
        VisionChecks.Format(Format, JpegQuality);
        VisionChecks.Defined(Simulation, nameof(Simulation));
    }
}

/// <summary>Many slides in one image.</summary>
public sealed class ContactSheet
{
    /// <summary>The narrowest that a slide is drawn, in pixels.</summary>
    public const int MinSlideWidth = 48;

    internal ContactSheet(VisionImage image, IReadOnlyList<ContactSheetCell> cells)
    {
        Image = image;
        Cells = cells;
    }

    /// <summary>Gets the image.</summary>
    public VisionImage Image { get; }

    /// <summary>Gets the slides in the order of the sheet: from left to right, then down.</summary>
    public IReadOnlyList<ContactSheetCell> Cells { get; }
}

/// <summary>A slide of a contact sheet.</summary>
/// <param name="Slide">The ref of the slide.</param>
/// <param name="Index">The position of the slide in the deck, from 0, as <c>index</c> of a <c>DeckView</c>. The label shows this number.</param>
/// <param name="Bounds">Where the sheet shows the slide, without its label.</param>
public sealed record ContactSheetCell(ElementRef Slide, int Index, PixelBounds Bounds);

/// <summary>The grid of a contact sheet in pixels.</summary>
internal readonly record struct SheetGrid(int Columns, int Rows, int CellWidth, int CellHeight, int LabelHeight, int Gap)
{
    internal int Width => (Columns * CellWidth) + ((Columns + 1) * Gap);

    internal int Height => (Rows * (CellHeight + LabelHeight)) + ((Rows + 1) * Gap);

    /// <summary>Gets the place of a slide.</summary>
    internal PixelBounds this[int index] => new(
        Gap + (index % Columns * (CellWidth + Gap)),
        Gap + LabelHeight + (index / Columns * (CellHeight + LabelHeight + Gap)),
        CellWidth,
        CellHeight);

    /// <summary>Finds the grid with the largest slides that keeps to a budget.</summary>
    /// <returns>The grid, or <see langword="null"/> when a slide would be narrower than <see cref="ContactSheet.MinSlideWidth"/>.</returns>
    internal static SheetGrid? Find(int slides, SizeF slide, int? columns, VisionBudget budget)
    {
        if (columns is { } wanted)
        {
            // Columns without a slide would only take room.
            return FindFor(slides, slide, Math.Min(wanted, slides), budget);
        }

        SheetGrid? best = null;
        for (int count = 1; count <= slides && count <= budget.MaxLongEdge / ContactSheet.MinSlideWidth; count++)
        {
            if (FindFor(slides, slide, count, budget) is { } grid && (best is null || grid.CellWidth > best.Value.CellWidth))
            {
                best = grid;
            }
        }

        return best;
    }

    private static SheetGrid? FindFor(int slides, SizeF slide, int columns, VisionBudget budget)
    {
        SheetGrid? found = null;
        int low = ContactSheet.MinSlideWidth;
        int high = budget.MaxLongEdge / columns;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            SheetGrid grid = Create(slides, slide, columns, middle);
            if (Math.Max(grid.Width, grid.Height) <= budget.MaxLongEdge && (long)grid.Width * grid.Height <= budget.MaxPixels)
            {
                found = grid;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return found;
    }

    private static SheetGrid Create(int slides, SizeF slide, int columns, int cellWidth)
    {
        int cellHeight = Math.Max((int)Math.Round(cellWidth * (double)slide.Height / slide.Width, MidpointRounding.ToEven), 1);
        int label = Math.Clamp(cellWidth / 14, 13, 24);
        return new SheetGrid(columns, ((slides - 1) / columns) + 1, cellWidth, cellHeight, label, Math.Clamp(cellWidth / 24, 4, 16));
    }
}

/// <summary>Draws contact sheets: the paper with the labels first, then the slides, which are rendered in parallel, into their places.</summary>
internal static class ContactSheetRenderer
{
    private const float LargestLabelShare = 0.62f;
    private const double SlidesWeight = 0.95;

    internal static ContactSheet Render(Presentation presentation, ContactSheetOptions options, IFontProvider? fonts, CancellationToken ct)
    {
        options.Validate();
        if (options.Simulation == VisionSimulation.PowerPointGrayscale)
        {
            // What is remembered of the slides is found by the options of their scenes.
            options = options with { Render = options.Render with { ColorMode = OutputColorMode.Grayscale } };
        }

        IRenderCacheStore? store = options.Render.Cache;
        var clock = new ClockProbe(options.Render.Time);
        RenderOptions scene = store is null ? options.Render : CachingRenderer.SceneOptions(options.Render) with { Time = clock };
        using var dispatch = new RasterDispatch(presentation, VisionRenderer.RasterOf(options.Format, options.JpegQuality, options.Simulation), scene, fonts);
        IReadOnlyList<PageRef> pages = dispatch.Session.ListPages(options.Slides, ct);
        if (pages.Count == 0)
        {
            throw new ArgumentException("The selection has no slide.", nameof(options));
        }

        SizeF size = PageGeometry.GetSlideSize(presentation);
        if (SheetGrid.Find(pages.Count, size, options.Columns, new VisionBudget(options.MaxLongEdge, options.MaxPixels)) is not { } grid)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"{pages.Count} slides do not fit the sheet with at least {ContactSheet.MinSlideWidth} pixels each. Select fewer slides or raise the budget."),
                nameof(options));
        }

        // Weights (FR-DIA-213): the slides, then the encoding of the image. Reports come from this thread, which also places the slides (FR-DIA-217).
        var progress = new ProgressReporter(options.Render.Progress, options.Render.Time);
        using ProgressScope drawn = progress.BeginPhase(ProgressPhase.Rendering, SlidesWeight, pages.Count, ProgressUnit.Slides);

        var cells = new ContactSheetCell[pages.Count];
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i] = new ContactSheetCell(pages[i].Source, pages[i].Index, grid[i]);
        }

        RenderCacheKey? key = null;
        var builtPages = new ScenePage?[pages.Count];
        if (store is not null && options.Render.PageLayout is SlidePageLayout)
        {
            key = SheetKey(presentation, options, dispatch, pages, cells, grid, fonts, clock, builtPages, ct);
            if (key is { } found && CachingRenderer.ReadEncoded(store, found, grid.Width, grid.Height, ct) is { } data)
            {
                progress.Complete();
                return Sheet(data, grid, size, dispatch.Session.PresentationVersion, options, cells);
            }
        }

        using RenderedImage sheet = dispatch.RenderList(DrawPaper(grid, cells), ct);
        PageScheduler.Run(
            pages.Count,
            dispatch.Session.Options.MaxDegreeOfParallelism,
            index =>
            {
                ScenePage page = builtPages[index] ?? dispatch.Session.BuildPage(pages[index], ct);
                SizeF whole = page.DisplayList.PageSize;
                return dispatch.Render(page, new RectangleF(0, 0, whole.Width, whole.Height), grid.CellWidth, grid.CellHeight, ct);
            },
            (index, image) =>
            {
                using (image)
                {
                    Copy(image, sheet, cells[index].Bounds);
                }

                drawn.Advance(1, slideIndex: cells[index].Index);
            },
            static image => image.Dispose(),
            ct);

        // A phase change is never throttled, so the last slides are not lost in it.
        using ProgressScope encoding = progress.BeginPhase(ProgressPhase.Compressing, 1 - SlidesWeight, null, ProgressUnit.Bytes);
        ContactSheet result = Sheet(sheet.Encode(), grid, size, dispatch.Session.PresentationVersion, options, cells);
        if (key is { } made)
        {
            CachingRenderer.WriteEncoded(store!, made, grid.Width, grid.Height, result.Image.Data, ct);
        }

        progress.Complete();
        return result;
    }

    private static ContactSheet Sheet(
        ReadOnlyMemory<byte> data, SheetGrid grid, SizeF size, long version, ContactSheetOptions options, ContactSheetCell[] cells)
    {
        var image = new VisionImage(data, grid.Width, grid.Height, options.Format)
        {
            Scale = grid.CellWidth / size.Width,
            DeckVersion = version,
        };
        return new ContactSheet(image, cells);
    }

    // The sheet is its labels, its grid and the pages of its slides. A page that is not known is built here and drawn from on a miss.
    private static RenderCacheKey? SheetKey(
        Presentation presentation,
        ContactSheetOptions options,
        RasterDispatch dispatch,
        IReadOnlyList<PageRef> pages,
        ContactSheetCell[] cells,
        SheetGrid grid,
        IFontProvider? fonts,
        ClockProbe clock,
        ScenePage?[] builtPages,
        CancellationToken ct)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        RenderCacheKey.WriteCommon(writer, "sheet");
        RenderCacheKey.Write(writer, dispatch.Raster);
        writer.Write((int)dispatch.EngineKind);
        writer.Write(options.Render.ApplyImageOrientation);
        writer.Write(grid.Columns);
        writer.Write(grid.Rows);
        writer.Write(grid.CellWidth);
        writer.Write(grid.CellHeight);
        writer.Write(grid.LabelHeight);
        writer.Write(grid.Gap);

        var memo = SlideSceneMemo.For(presentation);
        object request = CachingRenderer.ContentRequest(options.Render);
        for (int i = 0; i < pages.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            Slide slide = presentation.Slides[pages[i].Index];
            SlideMemoKey? memoKey = CachingRenderer.MemoKey(slide, request, options.Render, fonts);
            SlideStamp stamp = memo.StampOf(slide);
            UInt128 hash;
            if (memoKey is { } known && memo.TryGet(known, out ContentOfSlide? content))
            {
                hash = content!.Hash;
            }
            else
            {
                builtPages[i] = dispatch.Session.BuildPage(pages[i], ct);
                if (CachingRenderer.TryHash(builtPages[i]!.DisplayList) is not { } built)
                {
                    return null;
                }

                hash = built;
                if (memoKey is { } remember && !clock.WasRead)
                {
                    memo.Set(remember, stamp, new ContentOfSlide(hash));
                }
            }

            RenderCacheKey.Write(writer, hash);
            writer.Write(cells[i].Index);
            writer.Write(cells[i].Slide.ToString());
        }

        return RenderCacheKey.Finish(stream);
    }

    /// <summary>Gets the text of a label: the index and the ref, or the index alone when the ref does not fit.</summary>
    internal static string GetLabel(ContactSheetCell cell, int width, float capHeight)
    {
        string index = cell.Index.ToString(CultureInfo.InvariantCulture);
        string both = index + " " + cell.Slide;
        return MarkGlyphs.Measure(both, capHeight) <= width ? both : index;
    }

    private static DisplayList DrawPaper(SheetGrid grid, ContactSheetCell[] cells)
    {
        // One point is one pixel.
        var builder = new DisplayListBuilder(new SizeF(grid.Width, grid.Height), background: new ColorF(0.93f, 0.93f, 0.93f, 1));
        PaintId ink = builder.AddPaint(new SolidPaint(new ColorF(0.1f, 0.1f, 0.1f, 1)));
        PaintId frame = builder.AddPaint(new SolidPaint(new ColorF(0.55f, 0.55f, 0.55f, 1)));
        foreach (ContactSheetCell cell in cells)
        {
            // The frame is one pixel around the slide, so that a white slide has an edge.
            PixelBounds edge = cell.Bounds.Inflate(1);
            var path = new PathBuilder();
            MarkOverlay.AddRectangle(path, edge.X, edge.Y, edge.Width, edge.Height, 0);
            builder.FillPath(builder.AddPath(path.ToPath()), frame);

            // A small slide gets a smaller label, down to 7 pixels, before the ref is left out.
            float capHeight = grid.LabelHeight * LargestLabelShare;
            float fitting = capHeight * grid.CellWidth / MarkGlyphs.Measure(cell.Index.ToString(CultureInfo.InvariantCulture) + " " + cell.Slide, capHeight);
            capHeight = Math.Clamp(fitting, Math.Min(7, capHeight), capHeight);
            float y = cell.Bounds.Y - ((grid.LabelHeight + capHeight) / 2);
            MarkGlyphs.Draw(builder, GetLabel(cell, grid.CellWidth, capHeight), cell.Bounds.X, y, capHeight, 1.6f, ink);
        }

        return builder.Build();
    }

    /// <summary>Copies the pixels of a rendered slide to its place on a sheet.</summary>
    internal static void Copy(RenderedImage slide, RenderedImage sheet, PixelBounds place)
    {
        // The pixels of a JPEG image have no alpha.
        int bytesPerPixel = slide.Pixels.GetRowSpan(0).Length / slide.Width;
        for (int y = 0; y < place.Height; y++)
        {
            slide.Pixels.GetRowSpan(y)[..(place.Width * bytesPerPixel)].CopyTo(sheet.Pixels.GetRowSpan(place.Y + y)[(place.X * bytesPerPixel)..]);
        }
    }
}
