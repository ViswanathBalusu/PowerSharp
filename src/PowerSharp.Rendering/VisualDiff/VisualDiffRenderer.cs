// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Diffing;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Vision;

/// <summary>Pictures of what changed between two decks (spec 40 FR-ENH-005, T40.03.03).</summary>
public static class VisualDiffRenderer
{
    /// <summary>
    /// Renders each slide with changes twice, side by side: before on the left and after on the right. The changed regions are highlighted, with a number that a legend below the slides
    /// explains.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The regions are where the changed elements are, and for text the lines that changed; a change that no pixel shows is listed in the legend without a number. A region of the left
    /// slide and one of the right slide have the same number when they are about the same change. Changes of masters, layouts, the theme and the properties of the deck have no picture.
    /// </para>
    /// <para>
    /// The <see cref="VisionImage.Marks"/> list each highlighted region in the pixels of the whole image, those of the left slide first, with the ref in the deck of its side and what
    /// changed as <see cref="MarkMapEntry.Summary"/>. A slide that was added or removed as a whole is one region of the kind <see cref="ShapeKind.Group"/>.
    /// </para>
    /// </remarks>
    /// <param name="diff">The changes, made with <see cref="Presentation.Diff"/> from the same two decks.</param>
    /// <param name="before">The deck before the changes. It must not change while the images are made.</param>
    /// <param name="after">The deck after the changes. It must not change while the images are made.</param>
    /// <param name="options">
    /// The pixel budget of one image, its format and how slides are rendered, or <see langword="null"/> for the defaults. The options of marks do not apply, and a crop or an animation
    /// position is refused. A cache is not used.
    /// </param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    /// <returns>One image for each changed slide, in the order of the diff. An image is made when it is asked for, so that a caller can take the first few of many.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="diff"/>, <paramref name="before"/> or <paramref name="after"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid or does not apply, or the budget leaves less than <see cref="ContactSheet.MinSlideWidth"/> pixels for a slide.</exception>
    /// <exception cref="ObjectDisposedException">A deck was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <example>
    /// <code>DeckDiff diff = Presentation.Diff(before, after);
    /// foreach (VisionImage image in diff.RenderVisualDiff(before, after))
    /// {
    ///     File.WriteAllBytes(image.Slide!.Scope.Id + ".png", image.Data.Span);
    /// }</code>
    /// </example>
    public static IEnumerable<VisionImage> RenderVisualDiff(this DeckDiff diff, Presentation before, Presentation after, VisionRenderOptions? options = null, CancellationToken cancellationToken = default)
    {
        return Render(diff, before, after, options ?? new VisionRenderOptions(), beforeFonts: null, afterFonts: null, cancellationToken);
    }

    /// <summary>Renders with given fonts.</summary>
    internal static IEnumerable<VisionImage> Render(
        DeckDiff diff, Presentation before, Presentation after, VisionRenderOptions options, IFontProvider? beforeFonts, IFontProvider? afterFonts, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(diff);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        options.Validate();
        if (options.Crop is not null || options.AnimationPosition is not null)
        {
            throw new ArgumentException("A visual diff shows whole slides as they are declared; take the crop and the animation position out of the options.", nameof(options));
        }

        return RenderSlides(diff, before, after, options, beforeFonts, afterFonts, ct);
    }

    private static IEnumerable<VisionImage> RenderSlides(
        DeckDiff diff, Presentation before, Presentation after, VisionRenderOptions options, IFontProvider? beforeFonts, IFontProvider? afterFonts, CancellationToken ct)
    {
        IReadOnlyList<DiffSlideGroup> groups = DiffSlideGroup.Of(diff).Slides;
        if (groups.Count == 0)
        {
            yield break;
        }

        using var left = new Side(before, false, options, beforeFonts);
        using var right = new Side(after, true, options, afterFonts);
        foreach (DiffSlideGroup group in groups)
        {
            ct.ThrowIfCancellationRequested();
            ElementRef? was = group.Slide is { } described ? described.BeforeRef : FirstSlide(group.Changes, static change => change.BeforeRef);
            ElementRef? now = group.Slide is { } known ? known.AfterRef : FirstSlide(group.Changes, static change => change.AfterRef);
            SidePage? old = left.Build(was, group.Changes, ct);
            SidePage? young = right.Build(now, group.Changes, ct);
            if (old is null && young is null)
            {
                throw new ArgumentException("The diff has the slide '" + group.Ref + "', which neither deck has. It was made from other decks.", nameof(diff));
            }

            yield return Compose(group, left, old, right, young, options, ct);
        }
    }

    private static ElementRef? FirstSlide(IReadOnlyList<DiffChange> changes, Func<DiffChange, ElementRef?> reference)
    {
        return changes.Select(change => DiffSlideGroup.SlideOf(reference(change))).FirstOrDefault(static slide => slide is not null);
    }

    private static VisionImage Compose(DiffSlideGroup group, Side left, SidePage? old, Side right, SidePage? young, VisionRenderOptions options, CancellationToken ct)
    {
        (int[] oldNumbers, int[] youngNumbers, List<DiffLegendRow> rows) = Number(group.Changes, old?.Regions ?? [], young?.Regions ?? []);
        SizeF oldSize = (old ?? young)!.Size;
        SizeF youngSize = (young ?? old)!.Size;
        var grid = VisualDiffGrid.Find(oldSize, youngSize, rows.Count, new VisionBudget(options.MaxLongEdge, options.MaxPixels));

        using RenderedImage image = right.Dispatch.RenderList(DrawPaper(group, old, young, grid, rows), ct);
        var marks = new List<MarkMapEntry>();
        if (old is not null)
        {
            Draw(left, old, oldNumbers, grid.Left);
        }

        if (young is not null)
        {
            Draw(right, young, youngNumbers, grid.Right);
        }

        return new VisionImage(image.Encode(options.Format == VisionImageFormat.Jpeg ? RasterFormat.Jpeg : RasterFormat.Png), image.Width, image.Height, options.Format)
        {
            Scale = grid.Right.Width / youngSize.Width,
            DeckVersion = right.Presentation.Version,
            Slide = ElementRef.Of((young ?? old)!.Slide),
            Marks = new MarkMap(MarkScope.AllShapes, image.Width, image.Height, marks),
        };

        void Draw(Side side, SidePage page, int[] numbers, PixelBounds place)
        {
            MarkMapEntry[] entries = side.Draw(page, numbers, place, image, ct);
            marks.AddRange(entries.Select(entry => entry with { Bounds = Offset(entry.Bounds, place), Badge = entry.Badge is { } badge ? Offset(badge, place) : null }));
        }
    }

    private static PixelBounds Offset(PixelBounds bounds, PixelBounds place)
    {
        return bounds with { X = bounds.X + place.X, Y = bounds.Y + place.Y };
    }

    // Regions that share a change, on one side or on both, have one number and one row. The numbers follow the regions of the after slide from top to bottom; then come those of the before slide alone.
    private static (int[] Before, int[] After, List<DiffLegendRow> Rows) Number(IReadOnlyList<DiffChange> changes, IReadOnlyList<ChangedRegion> before, IReadOnlyList<ChangedRegion> after)
    {
        ChangedRegion[] all = [.. after, .. before];
        int[] group = [.. Enumerable.Range(0, all.Length)];
        var first = new Dictionary<DiffChange, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < all.Length; i++)
        {
            foreach (DiffChange change in all[i].Changes)
            {
                if (!first.TryAdd(change, i))
                {
                    int a = Root(first[change]);
                    int b = Root(i);
                    group[Math.Max(a, b)] = Math.Min(a, b);
                }
            }
        }

        var rows = new List<DiffLegendRow>();
        var numberOf = new Dictionary<int, int>();
        int[] numbers = new int[all.Length];
        for (int i = 0; i < all.Length; i++)
        {
            int root = Root(i);
            if (!numberOf.TryGetValue(root, out int number))
            {
                number = numberOf.Count + 1;
                numberOf.Add(root, number);
                rows.Add(DiffLegend.Describe(number, [.. changes.Where(change => first.TryGetValue(change, out int region) && Root(region) == root)]));
            }

            numbers[i] = number;
        }

        rows.AddRange(changes.Where(change => !first.ContainsKey(change)).Select(static change => DiffLegend.Describe(null, [change])));
        return (numbers[after.Count..], numbers[..after.Count], rows);

        int Root(int index)
        {
            while (group[index] != index)
            {
                index = group[index];
            }

            return index;
        }
    }

    private static DisplayList DrawPaper(DiffSlideGroup group, SidePage? old, SidePage? young, VisualDiffGrid grid, List<DiffLegendRow> rows)
    {
        // One point is one pixel.
        var builder = new DisplayListBuilder(new SizeF(grid.Width, grid.Height), background: new ColorF(0.95f, 0.95f, 0.95f, 1));
        PaintId ink = builder.AddPaint(new SolidPaint(new ColorF(0.1f, 0.1f, 0.1f, 1)));
        PaintId frame = builder.AddPaint(new SolidPaint(new ColorF(0.55f, 0.55f, 0.55f, 1)));
        PaintId none = builder.AddPaint(new SolidPaint(new ColorF(0.86f, 0.86f, 0.86f, 1)));
        DrawCell(grid.Left, old, "before", "added, no slide before");
        DrawCell(grid.Right, young, "after", "removed, no slide after");
        DiffLegend.Draw(builder, rows.GetRange(0, grid.Rows), rows.Count - grid.Rows, grid.Legend, ink);
        return builder.Build();

        void DrawCell(PixelBounds place, SidePage? page, string side, string missing)
        {
            // The frame is one pixel around the slide, so that a white slide has an edge.
            Fill(place.Inflate(1), frame);
            Fill(place, none);
            string label = page is null ? side : string.Create(CultureInfo.InvariantCulture, $"{side}  {page.Slide.Index + 1}  {ElementRef.Of(page.Slide)}");
            MarkGlyphs.Draw(builder, DiffLegend.Shorten(label, place.Width), place.X, place.Y - VisualDiffGrid.LabelHeight + 5, 9, 1.4f, ink);
            if (page is null)
            {
                string text = DiffLegend.Shorten(missing, place.Width);
                MarkGlyphs.Draw(builder, text, place.X + ((place.Width - MarkGlyphs.Measure(text, 9)) / 2), place.Y + (place.Height / 2f) - 5, 9, 1.4f, ink);
            }
        }

        void Fill(PixelBounds area, PaintId paint)
        {
            var path = new PathBuilder();
            MarkOverlay.AddRectangle(path, area.X, area.Y, area.Width, area.Height, 0);
            builder.FillPath(builder.AddPath(path.ToPath()), paint);
        }
    }

    /// <summary>A slide of one side with its page and where it changed.</summary>
    private sealed record SidePage(Slide Slide, PageRef Page, ScenePage Built, SizeF Size, IReadOnlyList<ChangedRegion> Regions);

    /// <summary>One of the two decks, with the session that renders its slides.</summary>
    private sealed class Side : IDisposable
    {
        private readonly DiffOverlay _overlay;
        private readonly IFontProvider? _fonts;
        private readonly bool _isAfter;

        internal Side(Presentation presentation, bool isAfter, VisionRenderOptions options, IFontProvider? fonts)
        {
            Presentation = presentation;
            _isAfter = isAfter;
            _fonts = fonts;
            _overlay = new DiffOverlay(options.Render.Overlay);
            Dispatch = new RasterDispatch(presentation, VisionRenderer.RasterOf(options.Format, options.JpegQuality, options.Simulation), options.Render with { Overlay = _overlay, Cache = null }, fonts);
        }

        internal Presentation Presentation { get; }

        internal RasterDispatch Dispatch { get; }

        public void Dispose()
        {
            Dispatch.Dispose();
        }

        internal SidePage? Build(ElementRef? reference, IReadOnlyList<DiffChange> changes, CancellationToken ct)
        {
            if (reference is null || !RefResolver.Default.TryResolve(Presentation, reference, out object? node, out _) || node is not Slide slide)
            {
                return null;
            }

            _overlay.SetHighlights([], new VisionView(default, 1, 1));
            PageRef page = SlidePages.Find(slide).Page;
            ScenePage built = Dispatch.Session.BuildPage(page, ct);
            return new SidePage(slide, page, built, built.DisplayList.PageSize, ChangedRegions.Find(built, Presentation, changes, _isAfter, _fonts, ct));
        }

        /// <summary>Draws a slide with its highlights into its place and returns the marks in the pixels of the slide.</summary>
        internal MarkMapEntry[] Draw(SidePage page, int[] numbers, PixelBounds place, RenderedImage target, CancellationToken ct)
        {
            var view = new VisionView(new RectangleF(0, 0, page.Size.Width, page.Size.Height), place.Width, place.Height);
            var entries = new MarkMapEntry[page.Regions.Count];
            for (int i = 0; i < entries.Length; i++)
            {
                ChangedRegion region = page.Regions[i];
                ElementRef reference = region.Changes.Select(change => _isAfter ? change.AfterRef : change.BeforeRef).First(static item => item is not null)!;
                reference = reference.Range is null ? reference : reference.WithRange(null);
                entries[i] = new MarkMapEntry(numbers[i], reference, KindOf(reference), view.ToPixels(region.Bounds), null) { Summary = DiffLegend.Describe(numbers[i], region.Changes).Text };
            }

            entries = MarkPlacer.Place(entries, TextAreas.Find(page.Built.DisplayList, view), view.Width, view.Height);
            _overlay.SetHighlights([.. entries.Select((entry, i) => new DiffHighlight(entry.Mark, DiffLegend.KindOf(page.Regions[i].Changes), entry.Bounds, entry.Badge))], view);

            // The session kept the layout of the text and the shared content of the first build.
            using RenderedImage slide = Dispatch.Render(Dispatch.Session.BuildPage(page.Page, ct), view.Region, view.Width, view.Height, ct);
            ContactSheetRenderer.Copy(slide, target, place);
            return entries;
        }

        private ShapeKind KindOf(ElementRef reference)
        {
            for (ElementRef? at = reference; at is not null; at = at.Parent)
            {
                if (RefResolver.Default.TryResolve(Presentation, at, out object? node, out _) && node is Shape shape)
                {
                    return shape.Kind;
                }
            }

            return ShapeKind.Group;
        }
    }
}

/// <summary>Where the parts of an image of a visual diff are.</summary>
/// <param name="Width">The width of the image.</param>
/// <param name="Height">The height of the image.</param>
/// <param name="Left">The slide before.</param>
/// <param name="Right">The slide after.</param>
/// <param name="Legend">The legend.</param>
/// <param name="Rows">How many rows the legend has room for.</param>
internal sealed record VisualDiffGrid(int Width, int Height, PixelBounds Left, PixelBounds Right, PixelBounds Legend, int Rows)
{
    /// <summary>The height of the line over a slide that says which one it is.</summary>
    internal const int LabelHeight = 20;

    private const int Gap = 12;
    private const int MostRows = 24;

    // A legend that leaves less than this for a slide is cut first.
    private const int WantedSlideWidth = 320;

    /// <summary>Finds the largest image that keeps to a budget.</summary>
    /// <exception cref="ArgumentException">The budget is too small.</exception>
    internal static VisualDiffGrid Find(SizeF before, SizeF after, int rows, VisionBudget budget)
    {
        VisualDiffGrid? best = null;
        for (int shown = Math.Min(rows, MostRows); shown >= 0; shown--)
        {
            // The width of a slide that keeps to the budget is found by halves: a wider slide always makes a larger image.
            int low = 0;
            int high = (budget.MaxLongEdge - (3 * Gap)) / 2;
            while (low < high)
            {
                int middle = low + ((high - low + 1) / 2);
                VisualDiffGrid grid = Create(before, after, middle, shown, rows);
                bool fits = Math.Max(grid.Width, grid.Height) <= budget.MaxLongEdge && (long)grid.Width * grid.Height <= budget.MaxPixels;
                (low, high) = fits ? (middle, high) : (low, middle - 1);
            }

            if (low >= ContactSheet.MinSlideWidth && (best is null || low > best.Right.Width))
            {
                best = Create(before, after, low, shown, rows);
            }

            if (low >= WantedSlideWidth)
            {
                break;
            }
        }

        return best ?? throw new ArgumentException(
            FormattableString.Invariant($"Two slides do not fit the image with at least {ContactSheet.MinSlideWidth} pixels each. Raise the budget."), nameof(budget));
    }

    private static VisualDiffGrid Create(SizeF before, SizeF after, int slide, int shown, int rows)
    {
        int left = HeightOf(before, slide);
        int right = HeightOf(after, slide);
        int width = (3 * Gap) + (2 * slide);
        int top = Gap + LabelHeight;
        int legend = top + Math.Max(left, right) + Gap;
        int legendHeight = (shown + (rows > shown ? 1 : 0)) * DiffLegend.RowHeight;
        return new VisualDiffGrid(
            width,
            legend + legendHeight + Gap,
            new PixelBounds(Gap, top, slide, left),
            new PixelBounds((2 * Gap) + slide, top, slide, right),
            new PixelBounds(Gap, legend, width - (2 * Gap), legendHeight),
            shown);
    }

    private static int HeightOf(SizeF slide, int width)
    {
        return Math.Max((int)Math.Round(width * (double)slide.Height / slide.Width, MidpointRounding.ToEven), 1);
    }
}
