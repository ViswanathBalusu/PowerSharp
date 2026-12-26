// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Vision;

/// <summary>How a sheet of the click steps of a slide is made (FR-ANI-955).</summary>
public sealed record StepSheetOptions
{
    /// <summary>Gets the number of columns, or <see langword="null"/> for the one that makes the steps largest.</summary>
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

    /// <summary>Gets a value indicating whether each step has numbered badges on its elements. The mark maps are made either way.</summary>
    public bool Marks { get; init; } = true;

    /// <summary>Gets what the marks are on.</summary>
    public MarkScope MarkScope { get; init; } = MarkScope.TopLevelShapes;

    /// <summary>Gets how the steps are drawn; <see cref="RenderOptions.AnimationState"/> is replaced by the state of each step.</summary>
    public RenderOptions Render { get; init; } = new();

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Render);
        ArgumentOutOfRangeException.ThrowIfLessThan(Columns ?? 1, 1, nameof(Columns));
        new VisionBudget(MaxLongEdge, MaxPixels).Validate();
        VisionChecks.Format(Format, JpegQuality);
        VisionChecks.Defined(Simulation, nameof(Simulation));
        VisionChecks.Defined(MarkScope, nameof(MarkScope));
        if (MarkScope == MarkScope.ChartElements)
        {
            throw new ArgumentException("A step sheet marks shapes; chart elements are marked on a picture of one slide.", nameof(MarkScope));
        }
    }
}

/// <summary>The settled states of the click steps of a slide in one image.</summary>
public sealed class StepSheet
{
    internal StepSheet(VisionImage image, IReadOnlyList<StepSheetCell> cells)
    {
        Image = image;
        Cells = cells;
    }

    /// <summary>Gets the image.</summary>
    public VisionImage Image { get; }

    /// <summary>Gets the steps from 0, the slide before the first click, in the order of the sheet: from left to right, then down.</summary>
    public IReadOnlyList<StepSheetCell> Cells { get; }
}

/// <summary>A click step of a step sheet.</summary>
/// <param name="Step">The number of clicks; the label shows <c>step</c> and this number.</param>
/// <param name="Bounds">Where the sheet shows the slide, without its label.</param>
/// <param name="Marks">The elements that the step shows, with their bounds in pixels of the sheet. Numbers start again in each step.</param>
public sealed record StepSheetCell(int Step, PixelBounds Bounds, MarkMap Marks);

/// <summary>Draws step sheets: the paper with the labels first, then each step into its place.</summary>
internal static class StepSheetRenderer
{
    internal static StepSheet Render(Slide slide, StepSheetOptions options, IFontProvider? fonts, CancellationToken ct)
    {
        options.Validate();
        (Presentation presentation, PageRef page) = SlidePages.Find(slide);
        if (options.Simulation == VisionSimulation.PowerPointGrayscale)
        {
            options = options with { Render = options.Render with { ColorMode = OutputColorMode.Grayscale } };
        }

        IReadOnlyList<SlideAnimationState> states = SlideTimeline.Compile(slide).GetStepStates();
        SizeF size = PageGeometry.GetSlideSize(presentation);
        if (SheetGrid.Find(states.Count, size, options.Columns, new VisionBudget(options.MaxLongEdge, options.MaxPixels)) is not { } grid)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"{states.Count} steps do not fit the sheet with at least {ContactSheet.MinSlideWidth} pixels each. Raise the budget."),
                nameof(options));
        }

        RasterOptions raster = VisionRenderer.RasterOf(options.Format, options.JpegQuality, options.Simulation);
        var cells = new StepSheetCell[states.Count];
        RenderedImage? sheet = null;
        try
        {
            long version = presentation.Version;
            for (int step = 0; step < cells.Length; step++)
            {
                ct.ThrowIfCancellationRequested();
                SlideAnimationState state = states[step];
                var overlay = new MarkOverlay(options.Render.Overlay);
                RenderOptions scene = options.Render with { AnimationState = state, Overlay = overlay, Cache = null };
                using var dispatch = new RasterDispatch(presentation, raster, scene, fonts);
                sheet ??= dispatch.RenderList(DrawPaper(grid, cells.Length), ct);
                ScenePage built = dispatch.Session.BuildPage(page, ct);
                var view = new VisionView(new RectangleF(0, 0, built.DisplayList.PageSize.Width, built.DisplayList.PageSize.Height), grid.CellWidth, grid.CellHeight);
                IReadOnlyList<MarkMapEntry> entries = MarkSelector.Select(slide, built.Metrics, options.MarkScope, view, new VisionRenderOptions().MaxSummaryLength, state, null);
                if (entries.Count > 0)
                {
                    entries = MarkPlacer.Place(entries, TextAreas.Find(built.DisplayList, view), view.Width, view.Height);
                    if (options.Marks)
                    {
                        overlay.SetMarks(entries, view, null);
                        built = dispatch.Session.BuildPage(page, ct);
                    }
                }

                PixelBounds place = grid[step];
                using (RenderedImage drawn = dispatch.Render(built, view.Region, view.Width, view.Height, ct))
                {
                    ContactSheetRenderer.Copy(drawn, sheet, place);
                }

                cells[step] = new StepSheetCell(step, place, new MarkMap(options.MarkScope, grid.Width, grid.Height, [.. entries.Select(entry => Move(entry, place, options.Marks))]));
            }

            var image = new VisionImage(sheet!.Encode(), grid.Width, grid.Height, options.Format)
            {
                Scale = grid.CellWidth / size.Width,
                DeckVersion = version,
                Slide = ElementRef.Of(slide),
            };
            return new StepSheet(image, cells);
        }
        finally
        {
            sheet?.Dispose();
        }
    }

    private static MarkMapEntry Move(MarkMapEntry entry, PixelBounds place, bool badges)
    {
        return entry with
        {
            Bounds = Move(entry.Bounds, place),
            Badge = badges && entry.Badge is { } badge ? Move(badge, place) : null,
        };
    }

    private static PixelBounds Move(PixelBounds bounds, PixelBounds place)
    {
        return new PixelBounds(bounds.X + place.X, bounds.Y + place.Y, bounds.Width, bounds.Height);
    }

    private static DisplayList DrawPaper(SheetGrid grid, int steps)
    {
        // One point is one pixel.
        var builder = new DisplayListBuilder(new SizeF(grid.Width, grid.Height), background: new ColorF(0.93f, 0.93f, 0.93f, 1));
        PaintId ink = builder.AddPaint(new SolidPaint(new ColorF(0.1f, 0.1f, 0.1f, 1)));
        PaintId frame = builder.AddPaint(new SolidPaint(new ColorF(0.55f, 0.55f, 0.55f, 1)));
        for (int step = 0; step < steps; step++)
        {
            PixelBounds cell = grid[step];
            PixelBounds edge = cell.Inflate(1);
            var path = new PathBuilder();
            MarkOverlay.AddRectangle(path, edge.X, edge.Y, edge.Width, edge.Height, 0);
            builder.FillPath(builder.AddPath(path.ToPath()), frame);

            float capHeight = grid.LabelHeight * 0.62f;
            string label = "step " + step.ToString(CultureInfo.InvariantCulture);
            float fitting = capHeight * grid.CellWidth / MarkGlyphs.Measure(label, capHeight);
            capHeight = Math.Min(fitting, capHeight);
            float y = cell.Y - ((grid.LabelHeight + capHeight) / 2);
            MarkGlyphs.Draw(builder, label, cell.X, y, capHeight, 1.6f, ink);
        }

        return builder.Build();
    }
}
