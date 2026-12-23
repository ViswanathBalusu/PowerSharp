// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Conversion.Tables;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Text;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>What the text of a page becomes. Nothing is added to a slide yet.</summary>
/// <param name="Items">The shapes in reading order.</param>
/// <param name="Consumed">The paths that became lines under or through text, or borders and fills of tables. They make no shapes of their own.</param>
internal sealed record TextPlan(IReadOnlyList<TextItem> Items, IReadOnlySet<PageMark> Consumed);

/// <summary>
/// Rebuilds the text of a page (spec 31 section 6.5): glyphs become words, lines, blocks and paragraphs, and these become text boxes. Shapes that read later
/// also stand later in the slide, unless that would show text that other content covers.
/// </summary>
/// <param name="options">The options.</param>
/// <param name="guard">Receives the diagnostics, and checks for cancellation.</param>
internal sealed class TextConverter(TextConversionOptions options, LimitGuard guard)
{
    // Every text box is compared with the graphics that it would move across; a page with more keeps the order of the content.
    private const long MaxComparisons = 5_000_000;

    /// <summary>Plans the shapes of the text of a page.</summary>
    /// <param name="marks">
    /// The marks in painting order, those of groups in the place of the group, without marks that a clip hides. Text that a clip cuts must have been reported.
    /// </param>
    /// <param name="toSlide">The matrix from page space to slide points, y down.</param>
    /// <param name="links">The links of the page, placed on the text marks of <paramref name="marks"/> and not on marks that they were copied from; <see langword="null"/> for none.</param>
    /// <returns>The plan.</returns>
    public TextPlan Plan(IReadOnlyList<PageMark> marks, PdfMatrix toSlide, IReadOnlyList<PlacedLink>? links = null)
    {
        ArgumentNullException.ThrowIfNull(marks);
        List<FramedGlyphs> frames = [];
        foreach (FramedGlyphs frame in GlyphBoxes.Create(marks, toSlide, guard))
        {
            if (!frame.Frame.IsInvisible || options.InvisibleText != InvisibleTextPolicy.Drop)
            {
                frames.Add(frame with { Glyphs = WordGrouper.RemoveDuplicates(frame.Glyphs) });
            }
        }

        var attributes = new RunAttributes(links);
        var paint = new TextPaint(options, toSlide, guard);
        HashSet<PdfFont> outlined = FindOutlinedFonts(frames);
        var builder = new LineBuilder(new WordGrouper(frames.SelectMany(static frame => frame.Glyphs)), guard);
        var outlines = new OutlineText(attributes, paint, toSlide, options.Limits, guard);
        List<TextItem> items = [];
        List<TextLine> others = [];
        List<(TextFrame Frame, IReadOnlyList<TextLine> Lines)> groups = [];
        foreach (FramedGlyphs frame in frames)
        {
            ILookup<bool, GlyphBox> parts = frame.Glyphs.ToLookup(glyph => outlined.Contains(glyph.Mark.Font));
            if (parts.Contains(true))
            {
                IReadOnlyList<TextLine> lines = builder.Build(frame.Frame, [.. parts[true]]);
                others.AddRange(lines);
                items.AddRange(lines.SelectMany(outlines.Create));
            }

            if (parts.Contains(false))
            {
                groups.Add((frame.Frame, builder.Build(frame.Frame, [.. parts[false]])));
            }
        }

        IReadOnlyList<RuledPath> paths = groups.Count == 0 ? [] : RuleCollector.FindPaths(marks, toSlide);
        DetectedTables tables = FindTables(marks, toSlide, paths, groups, others);
        IReadOnlyList<RuledPath> consumed = attributes.FindRules(groups.SelectMany(static group => group.Lines), [.. paths.Where(path => !tables.Consumed.Contains(path))]);
        var boxes = new TextBoxBuilder(options, attributes, paint);
        foreach ((_, IReadOnlyList<TextLine> lines) in groups)
        {
            guard.ThrowIfCancellationRequested();
            foreach (TextBlock block in CreateBlocks([.. lines.SelectMany(line => tables.Rest.TryGetValue(line, out IReadOnlyList<TextLine>? rest) ? rest : [line])]))
            {
                items.Add(boxes.Create(block));
            }
        }

        var shapes = new DetectedTableBuilder(boxes, paint, new PaintMapper(guard), toSlide, options.DetectBullets);
        foreach (DetectedTable table in tables.Tables)
        {
            Insert(items, shapes.Create(table));
        }

        OrderForReading(items, marks, toSlide);
        return new TextPlan(items, new HashSet<PageMark>(consumed.Concat(tables.Consumed).Select(static path => path.Mark), ReferenceEqualityComparer.Instance));
    }

    // A table is read before the first text that is below it and not beside it.
    private static void Insert(List<TextItem> items, TextItem table)
    {
        PdfRectangle bounds = table.Bounds;
        int index = items.FindIndex(item => item.Bounds is var box && box.Y0 >= bounds.Y1 - RuleCollector.Tolerance && box.X0 < bounds.X1 && box.X1 > bounds.X0);
        items.Insert(index < 0 ? items.Count : index, table);
    }

    private DetectedTables FindTables(
        IReadOnlyList<PageMark> marks, in PdfMatrix toSlide, IReadOnlyList<RuledPath> paths, List<(TextFrame Frame, IReadOnlyList<TextLine> Lines)> groups, List<TextLine> others)
    {
        if (!options.DetectTables || paths.Count == 0)
        {
            return new DetectedTables([], new Dictionary<TextLine, IReadOnlyList<TextLine>>(), new HashSet<RuledPath>());
        }

        // Invisible text is not in the way of a table and gets a text box of its own.
        ILookup<bool, TextLine> lines = groups.Where(static group => !group.Frame.IsInvisible).SelectMany(static group => group.Lines)
            .ToLookup(static line => line.Frame is { Angle: 0, IsVertical: false });
        return new TableDetector(marks, toSlide, options.Limits.MaxTableCells, new WorkBudget(guard))
            .Detect(paths, [.. lines[true]], [.. lines[false], .. others.Where(static line => !line.Frame.IsInvisible)]);
    }

    private IEnumerable<TextBlock> CreateBlocks(IReadOnlyList<TextLine> lines)
    {
        foreach (IReadOnlyList<TextLine> region in XyCut.Cut(lines))
        {
            if (options.Grouping == TextGrouping.Lines)
            {
                foreach (TextLine line in region)
                {
                    yield return ParagraphBuilder.Build([line], options.DetectBullets);
                }

                continue;
            }

            TextBlock block = ParagraphBuilder.Build(region, options.DetectBullets);
            if (options.Grouping == TextGrouping.Blocks)
            {
                yield return block;
                continue;
            }

            foreach (TextParagraph paragraph in block.Paragraphs)
            {
                yield return ParagraphBuilder.Separate(paragraph);
            }
        }
    }

    private HashSet<PdfFont> FindOutlinedFonts(List<FramedGlyphs> frames)
    {
        HashSet<PdfFont> fonts = [];
        if (options.TextMode == PdfTextMode.Editable)
        {
            return fonts;
        }

        foreach (IGrouping<PdfFont, GlyphBox> group in frames.SelectMany(static frame => frame.Glyphs).GroupBy(static glyph => glyph.Mark.Font))
        {
            if (options.TextMode == PdfTextMode.Hybrid && group.Key.Substitute is { Face: null })
            {
                // Neither the file nor the machine has outlines, and the text would be lost.
                continue;
            }

            // FR-IMP-202. A Type 3 font has no substitute, and its glyphs can be anything.
            SubstituteFont? substitute = options.FindFont?.Invoke(group.Key) ?? group.Key.Substitute;
            if (options.TextMode == PdfTextMode.Outlines || substitute?.KeepsWidths(group.Select(static glyph => glyph.Mark.Glyphs[glyph.Index]).DistinctBy(static glyph => glyph.Code)
                .Select(static glyph => new PdfGlyph(glyph.GlyphId, glyph.Width, glyph.Text, glyph.Text.Length != 0 && glyph.Text != PdfFont.UnknownText))) != true)
            {
                _ = fonts.Add(group.Key);
            }
        }

        return fonts;
    }

    // The order of the shapes of a slide is its reading order. Text moves up to the place of the text that is read before it when no graphics are in between that it touches.
    private static void OrderForReading(List<TextItem> items, IReadOnlyList<PageMark> marks, in PdfMatrix toSlide)
    {
        ImmutableArray<(int Order, PdfRectangle Bounds)>.Builder graphics = ImmutableArray.CreateBuilder<(int, PdfRectangle)>();
        for (int i = 0; i < marks.Count; i++)
        {
            if (marks[i] is not TextMark)
            {
                graphics.Add((i, GetBounds(marks[i], toSlide)));
            }
        }

        long comparisons = 0;
        int reach = 0;
        foreach (TextItem item in items)
        {
            if (item.Order >= reach)
            {
                reach = item.Order;
                continue;
            }

            int first = FindFirst(graphics, item.Order);
            bool isFree = true;
            PdfRectangle bounds = item.Bounds;
            for (int i = first; i < graphics.Count && graphics[i].Order <= reach && isFree; i++)
            {
                isFree = graphics[i].Bounds.Intersect(bounds).IsEmpty;
                if (++comparisons > MaxComparisons)
                {
                    return;
                }
            }

            if (isFree)
            {
                item.Order = reach;
            }
        }
    }

    private static int FindFirst(ImmutableArray<(int Order, PdfRectangle Bounds)>.Builder graphics, int order)
    {
        int low = 0;
        int high = graphics.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (graphics[middle].Order < order)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>Gets the box around graphics on the slide.</summary>
    /// <param name="mark">The mark.</param>
    /// <param name="toSlide">The matrix from page space to slide points.</param>
    /// <returns>The box; an endless one when it is not known.</returns>
    public static PdfRectangle GetBounds(PageMark mark, in PdfMatrix toSlide)
    {
        // Half the width of a line is outside of its path.
        const double Margin = 1;
        PdfRectangle? bounds = mark switch
        {
            PathMark path => toSlide.TransformBounds(path.Path.Bounds),
            ImageMark image => (image.Matrix * toSlide).TransformBounds(new PdfRectangle(0, 0, 1, 1)),
            _ => null,
        };
        return bounds is { } box ? new PdfRectangle(box.X0 - Margin, box.Y0 - Margin, box.X1 + Margin, box.Y1 + Margin)
            : new PdfRectangle(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);
    }
}
