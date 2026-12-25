// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>A text box or a table that the text of a page becomes.</summary>
/// <param name="Order">The index of its first mark in the list that was planned, which decides the z-order.</param>
/// <param name="AddTo">Adds it to a collection and names it.</param>
internal sealed record PlannedText(int Order, Func<ShapeCollection, Shape> AddTo)
{
    /// <summary>Gets the innermost form around all of its text, or <see langword="null"/>.</summary>
    public FormInvocation? Form { get; init; }
}

/// <summary>What the text of a page becomes.</summary>
/// <param name="Items">The text boxes and tables.</param>
/// <param name="Consumed">The paths that are a part of them, such as underlines and the borders of tables, and must not become shapes.</param>
internal sealed record PlannedTexts(IReadOnlyList<PlannedText> Items, IReadOnlySet<PageMark> Consumed);

/// <summary>Plans the text of a page.</summary>
/// <param name="marks">The marks in painting order, without groups and without text outside of its clip.</param>
/// <param name="toSlide">The matrix from the page to the slide in points.</param>
/// <returns>The plan. Nothing was added to the slide yet.</returns>
internal delegate PlannedTexts TextPlanner(IReadOnlyList<PageMark> marks, PdfMatrix toSlide);

/// <summary>What the editable conversion needs to know.</summary>
/// <param name="ToSlide">The matrix from the page to the slide in points.</param>
/// <param name="Page">The box of the page, in the space of the page.</param>
/// <param name="Slide">The size of the slide in points.</param>
internal readonly record struct PagePlacement(PdfMatrix ToSlide, PdfRectangle Page, SizeF Slide)
{
    /// <summary>Gets or initializes a value that tells whether pictures are cropped to the slide, as for <see cref="PageFit.Cover"/>.</summary>
    public bool CropsPictures { get; init; }
}

/// <summary>
/// Turns the marks of a page into shapes and pictures (spec 31 section 6.6, FR-IMP-290 to FR-IMP-301). The z-order is the painting order. The shapes are planned first,
/// so that their number is known before the slide changes.
/// </summary>
/// <param name="store">The images of the document. Its blob store is that of the presentation.</param>
/// <param name="images">The images of the presentation.</param>
/// <param name="raster">Draws pictures when there is a rasterizer.</param>
/// <param name="limits">The limits.</param>
/// <param name="guard">Receives diagnostics and cancels.</param>
internal sealed class EditableStrategy(ImageStore store, ImageCollection images, RasterApproximation raster, PdfImportLimits limits, LimitGuard guard)
{
    /// <summary>Gets or initializes a value that tells whether paths that look the same are joined (FR-IMP-294).</summary>
    public bool MergePaths { get; init; } = true;

    /// <summary>Gets or initializes a value that tells whether the shapes of each use of a form become a group (FR-IMP-303).</summary>
    public bool GroupForms { get; init; }

    /// <summary>Gets or initializes what reads the alt texts; without it only lines and rectangles are marked as decorative.</summary>
    public AccessibilityMapper Accessibility { get; init; } = new(null);

    /// <summary>Gets or initializes what plans the text; without it text is left out.</summary>
    public TextPlanner? Text { get; init; }

    /// <summary>Plans a page.</summary>
    /// <param name="marks">The marks in painting order.</param>
    /// <param name="placement">Where the page lies on the slide.</param>
    /// <returns>The plan.</returns>
    public EditablePlan Plan(IReadOnlyList<PageMark> marks, in PagePlacement placement)
    {
        ArgumentNullException.ThrowIfNull(marks);
        PdfMatrix toSlide = placement.ToSlide;
        var operations = new PathOperations(guard, limits);
        var slide = new PdfRectangle(0, 0, placement.Slide.Width, placement.Slide.Height);
        var clips = new ClipApproximator(operations, toSlide, toSlide.TransformBounds(placement.Page), slide, guard);
        var fills = new PatternFillConverter(raster, images, toSlide, clips.Visible, guard);
        List<PageMark> flat = [];
        HashSet<PageMark> drawn = new(ReferenceEqualityComparer.Instance);
        foreach (FlatMark mark in new GroupConverter(raster.IsAvailable, guard).Flatten(marks))
        {
            PageMark? visible = mark is { IsDrawn: false, Mark: TextMark { IsInvisible: false } text } ? clips.Cut(text) : mark.Mark;
            if (visible is not null)
            {
                flat.Add(visible);
                if (mark.IsDrawn)
                {
                    _ = drawn.Add(visible);
                }
            }
        }

        // Text in a picture is not text of the slide, and the order of the others stays that of the whole list.
        PlannedTexts? texts = null;
        if (Text is not null)
        {
            List<int> places = [];
            List<PageMark> plain = [];
            for (int i = 0; i < flat.Count; i++)
            {
                if (!drawn.Contains(flat[i]))
                {
                    places.Add(i);
                    plain.Add(flat[i]);
                }
            }

            texts = Text(plain, toSlide);
            texts = texts with { Items = [.. texts.Items.Select(item => item with { Order = places[item.Order] })] };
        }

        IEnumerable<EditableItem> items = new MarkPlanner(operations, clips, guard, toSlide).Plan(flat, drawn, texts?.Consumed)
            .Select(item => item is TextGap ? item : item with { Access = Accessibility.Read(flat[item.Order]), Form = GroupForms ? flat[item.Order].Form : null });
        IReadOnlyList<EditableItem> graphics = MergePaths ? new PathMerger(operations).Merge(items) : [.. items.Where(static item => item is not TextGap)];
        return new EditablePlan(
            graphics, texts?.Items ?? [], fills, new PictureConverter(store, images, raster, clips, guard), raster, placement, guard)
        {
            Forms = GroupForms ? new FormGrouping(flat) : null,
            GetMarkBounds = mark => GetBounds(mark, clips, toSlide),
        };
    }

    // Where a mark can be seen on the slide.
    private static PdfRectangle GetBounds(PageMark mark, ClipApproximator clips, in PdfMatrix toSlide)
    {
        PdfRectangle clip = clips.GetRegion(mark.Clip).Bounds;
        switch (mark)
        {
            case PathMark path:
                return PathConverter.Transform(path.Path, toSlide).Bounds.Intersect(clip);

            case ImageMark image:
                return (image.Matrix * toSlide).TransformBounds(new PdfRectangle(0, 0, 1, 1)).Intersect(clip);

            case TextMark text:
                PdfRectangle? box = null;
                Span<PdfPoint> corners = stackalloc PdfPoint[4];
                foreach (TextGlyph glyph in text.Glyphs)
                {
                    text.GetBox(glyph, corners);
                    PdfRectangle part = toSlide.TransformBounds(PdfRectangle.Around(corners));
                    box = box is { } known ? Unite(known, part) : part;
                }

                return (box ?? default).Intersect(clip);

            case GroupMark group:
                PdfRectangle? all = null;
                foreach (PageMark member in group.Marks)
                {
                    PdfRectangle part = GetBounds(member, clips, toSlide);
                    if (!part.IsEmpty)
                    {
                        all = all is { } known ? Unite(known, part) : part;
                    }
                }

                return (all ?? default).Intersect(clip);

            default:
                return clip.Intersect(clips.Visible);
        }
    }

    private static PdfRectangle Unite(in PdfRectangle first, in PdfRectangle second)
    {
        return new PdfRectangle(Math.Min(first.X0, second.X0), Math.Min(first.Y0, second.Y0), Math.Max(first.X1, second.X1), Math.Max(first.Y1, second.Y1));
    }

    // Decides what each mark that is not text becomes.
    private sealed class MarkPlanner(PathOperations operations, ClipApproximator clips, LimitGuard guard, PdfMatrix toSlide)
    {
        private const double MaxCoordinate = 1e6;

        private readonly FillRuleNormalizer _rules = new(operations, guard);
        private readonly PaintMapper _paints = new(guard);

        public IEnumerable<EditableItem> Plan(List<PageMark> marks, HashSet<PageMark> drawn, IReadOnlySet<PageMark>? consumed)
        {
            for (int i = 0; i < marks.Count; i++)
            {
                guard.Tick();
                PageMark mark = marks[i];
                if (consumed?.Contains(mark) == true)
                {
                    continue;
                }

                if (drawn.Contains(mark))
                {
                    yield return new DrawnItem(i, mark);
                    continue;
                }

                switch (mark)
                {
                    case TextMark { IsInvisible: false }:
                        yield return new TextGap(i);
                        break;

                    case PathMark path:
                        foreach (EditableItem item in PlanPath(path, i))
                        {
                            yield return item;
                        }

                        break;

                    case ImageMark image when image.Alpha > 0 && clips.Classify(clips.GetRegion(image.Clip), (image.Matrix * toSlide).TransformBounds(new PdfRectangle(0, 0, 1, 1))) != ClipFit.Outside:
                        yield return new ImageItem(i, image);
                        break;

                    case ShadingMark shading when shading.Alpha > 0:
                        ClipRegion region = clips.GetRegion(shading.Clip);
                        PdfRectangle area = region.Bounds.Intersect(clips.Visible);
                        if (!area.IsEmpty)
                        {
                            PdfPath outline = region.Outline is { } clip ? PathOperations.ToPdfPath(clip) : PdfPath.FromRectangle(area, PdfMatrix.Identity);
                            yield return new PathItem(i, outline, new EditablePaint(default, shading.Alpha, Shading: shading), null);
                        }

                        break;
                }
            }
        }

        private static PdfRectangle Grow(in PdfRectangle bounds, double distance)
        {
            return new PdfRectangle(bounds.X0 - distance, bounds.Y0 - distance, bounds.X1 + distance, bounds.Y1 + distance);
        }

        // How far the line can reach from the path. Corners do not reach further than the miter limit says, and a single segment has none.
        private double GetReach(PathMark mark, PdfStroke stroke)
        {
            PdfMatrix matrix = stroke.Matrix * toSlide;
            double half = stroke.IsHairline ? PaintMapper.HairlineWidth / 2 : stroke.Width / 2 * Math.Max(DeterministicMath.Hypot(matrix.A, matrix.B), DeterministicMath.Hypot(matrix.C, matrix.D));
            double corner = stroke.Join == PdfLineJoin.Miter && mark.Path.Points.Length > 2 && PathConverter.ToRectangle(mark.Path) is null ? Math.Max(1, stroke.MiterLimit) : 1;
            return half * Math.Max(corner, stroke.Cap == PdfLineCap.Butt ? 1 : Math.Sqrt(2));
        }

        private IEnumerable<EditableItem> PlanPath(PathMark mark, int order)
        {
            PdfPath path = PathConverter.Transform(mark.Path, toSlide);
            if (path.Points.IsEmpty)
            {
                yield break;
            }

            ClipRegion region = clips.GetRegion(mark.Clip);
            PdfPath? area = null;
            EditablePaint? fill = null;
            if (mark.Fill is { } paint && mark.Alpha > 0)
            {
                ClipFit fit = Classify(region, path.Bounds);
                area = fit == ClipFit.Outside ? null
                    : fit == ClipFit.Partial ? Cut(region, path, mark.Rule)
                    : _rules.Normalize(path, mark.Rule);
                fill = EditablePaint.From(paint, mark.Alpha);
            }

            if (mark.Stroke is not { Alpha: > 0 } stroke)
            {
                if (area is not null)
                {
                    yield return new PathItem(order, area, fill, null) { IsTranslucent = mark.Alpha < 1 };
                }

                yield break;
            }

            ClipFit lineFit = Classify(region, Grow(path.Bounds, GetReach(mark, stroke)));
            if (lineFit == ClipFit.Inside && !PaintMapper.NeedsOutline(stroke, toSlide))
            {
                LineProperties line = _paints.MapLine(stroke, toSlide);
                bool isTranslucent = stroke.Alpha < 1 || (fill is not null && mark.Alpha < 1);
                if (area is null || ReferenceEquals(area, path) || mark.Rule == PdfFillRule.EvenOdd)
                {
                    yield return new PathItem(order, area ?? path, area is null ? null : fill, line) { IsTranslucent = isTranslucent };
                    yield break;
                }

                // The area was united, and its line must not be. For the even-odd rule only the directions changed.
                yield return new PathItem(order, area, fill, null) { IsTranslucent = mark.Alpha < 1 };
                yield return new PathItem(order, path, null, line) { IsTranslucent = stroke.Alpha < 1 };
                yield break;
            }

            if (area is not null)
            {
                yield return new PathItem(order, area, fill, null) { IsTranslucent = mark.Alpha < 1 };
            }

            if (lineFit != ClipFit.Outside && GetLineArea(mark, stroke, region, lineFit) is { } outline)
            {
                yield return new PathItem(order, outline, EditablePaint.From(stroke.Paint, stroke.Alpha), null) { IsTranslucent = stroke.Alpha < 1 };
            }
        }

        private PdfPath? GetLineArea(PathMark mark, PdfStroke stroke, ClipRegion region, ClipFit fit)
        {
            if (operations.Outline(mark.Path, stroke, toSlide) is not { IsEmpty: false } outline)
            {
                return null;
            }

            var area = PathOperations.ToPdfPath(outline);
            return fit == ClipFit.Partial ? Cut(region, area, PdfFillRule.NonZero) : _rules.Normalize(area, PdfFillRule.NonZero);
        }

        // Coordinates far outside of the slide do not fit into a shape, so such a path is always cut.
        private ClipFit Classify(ClipRegion region, in PdfRectangle bounds)
        {
            ClipFit fit = clips.Classify(region, bounds);
            bool isFar = !(bounds.X0 >= -MaxCoordinate && bounds.Y0 >= -MaxCoordinate && bounds.X1 <= MaxCoordinate && bounds.Y1 <= MaxCoordinate);
            return isFar && fit == ClipFit.Inside ? ClipFit.Partial : fit;
        }

        private PdfPath? Cut(ClipRegion region, PdfPath path, PdfFillRule rule)
        {
            if (clips.Cut(region, path, rule) is { } visible)
            {
                return visible.Points.IsEmpty ? null : visible;
            }

            // It stays whole when it cannot be cut, unless it does not fit into a shape.
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfClipApproximated);
            PdfRectangle bounds = path.Bounds;
            return Math.Max(Math.Max(-bounds.X0, bounds.X1), Math.Max(-bounds.Y0, bounds.Y1)) <= MaxCoordinate ? path : null;
        }
    }
}

/// <summary>The number of shapes of each kind that were made.</summary>
/// <param name="Shapes">All shapes, those of the other kinds included.</param>
/// <param name="Texts">The text boxes and tables.</param>
/// <param name="Pictures">The pictures.</param>
internal readonly record struct EditableCounts(int Shapes, int Texts, int Pictures);

/// <summary>What the marks of a page become.</summary>
/// <param name="graphics">The shapes and pictures in painting order.</param>
/// <param name="texts">The text boxes and tables.</param>
/// <param name="fills">Makes the fills.</param>
/// <param name="pictures">Makes the pictures.</param>
/// <param name="raster">Draws the marks that need it.</param>
/// <param name="placement">Where the page lies on the slide.</param>
/// <param name="guard">Receives PS3119 and cancels.</param>
internal sealed class EditablePlan(
    IReadOnlyList<EditableItem> graphics,
    IReadOnlyList<PlannedText> texts,
    PatternFillConverter fills,
    PictureConverter pictures,
    RasterApproximation raster,
    PagePlacement placement,
    LimitGuard guard)
{
    /// <summary>Gets the number of shapes, of which a few may turn out to show nothing.</summary>
    public int Count => graphics.Count + texts.Count;

    /// <summary>Gets the shapes and pictures in painting order.</summary>
    public IReadOnlyList<EditableItem> Graphics => graphics;

    /// <summary>Gets what makes groups of the shapes of forms, or <see langword="null"/>. It is used once.</summary>
    public FormGrouping? Forms { get; init; }

    /// <summary>Gets the text boxes and tables.</summary>
    public IReadOnlyList<PlannedText> Texts => texts;

    /// <summary>Gets what tells where a mark is on the slide.</summary>
    public required Func<PageMark, PdfRectangle> GetMarkBounds { get; init; }

    /// <summary>Lists the places on the slide of what no shape can show and what is drawn into a picture when there is a rasterizer (spec 31 section 6.8).</summary>
    /// <returns>The bounds in points.</returns>
    public IEnumerable<PdfRectangle> ListDrawnBounds()
    {
        foreach (EditableItem item in graphics)
        {
            guard.Tick();
            switch (item)
            {
                case DrawnItem drawn:
                    yield return GetMarkBounds(drawn.Mark);
                    break;

                // The image is the mask of a pattern.
                case ImageItem { Mark.Paint.Pattern: not null } image when pictures.IsStencil(image.Mark):
                    yield return GetMarkBounds(image.Mark);
                    break;

                case PathItem { Fill: { } paint } path when fills.IsDrawn(paint, PathConverter.GetBounds(path.Path)):
                    yield return path.Path.Bounds;
                    break;
            }
        }
    }

    /// <summary>Adds the shapes to a slide.</summary>
    /// <param name="shapes">The collection.</param>
    /// <param name="most">The most shapes; the rest of the page is left out (PS3119).</param>
    /// <returns>What was added.</returns>
    public EditableCounts AddTo(ShapeCollection shapes, int most = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        IReadOnlyList<(int Order, EditableItem? Item, PlannedText? Text)> all = [.. graphics.Select(static item => (item.Order, (EditableItem?)item, (PlannedText?)null))
            .Concat(texts.Select(static text => (text.Order, (EditableItem?)null, (PlannedText?)text)))
            .OrderBy(static part => part.Order)];
        all = Forms?.Arrange(all, static part => (part.Order, part.Item?.Form ?? part.Text?.Form)) ?? all;
        var counts = new EditableCounts();
        foreach ((int _, EditableItem? item, PlannedText? text) in all)
        {
            guard.ThrowIfCancellationRequested();
            if (counts.Shapes >= most)
            {
                guard.Aggregator?.Report(DiagnosticDescriptors.PdfLimitReached);
                break;
            }

            if (text is not null)
            {
                Shape added = text.AddTo(shapes);
                Forms?.Add(added, text.Form);
                counts = counts with { Shapes = counts.Shapes + 1, Texts = counts.Texts + 1 };
            }
            else if (Create(item!) is { } shape)
            {
                AccessibilityMapper.Apply(shape, item!.Access);
                Shape added = shape.AddTo(shapes);
                Forms?.Add(added, item.Form);
                counts = counts with { Shapes = counts.Shapes + 1, Pictures = counts.Pictures + (added is PictureFrame ? 1 : 0) };
            }
        }

        return counts;
    }

    private NamedShape? Create(EditableItem item)
    {
        switch (item)
        {
            case PathItem path:
                Fill? fill = path.Fill is { } paint ? fills.Convert(paint, PathConverter.GetBounds(path.Path)) : null;
                return fill is NoFill or null && path.Line is null ? null : PathConverter.Convert(path.Path, fill, path.Line);

            case ImageItem image:
                PdfRectangle? frame = placement.CropsPictures ? new PdfRectangle(0, 0, placement.Slide.Width, placement.Slide.Height) : null;
                return pictures.Convert(image.Mark, placement.ToSlide, placement.Slide, frame);

            case DrawnItem drawn:
                return raster.Render([drawn.Mark], placement.ToSlide, placement.Slide) is { } picture ? pictures.CreatePicture(picture) : null;

            default:
                throw new ArgumentException("The item is not known.", nameof(item));
        }
    }
}
