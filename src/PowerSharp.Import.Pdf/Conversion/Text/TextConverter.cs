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
/// <param name="Unclear">What the page left open.</param>
internal sealed record TextPlan(IReadOnlyList<TextItem> Items, IReadOnlySet<PageMark> Consumed, UnclearStructure Unclear);

/// <summary>Where the structure of a page is not clear, so that nothing was joined (PS3123).</summary>
/// <param name="Grids">The number of grids with text that are no tables.</param>
/// <param name="Lines">The number of lines next to others that have text boxes of their own.</param>
internal readonly record struct UnclearStructure(int Grids, int Lines);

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

        var attributes = new RunAttributes(links, new LanguageTags(options.Language, options.Structure));
        var paint = new TextPaint(options, toSlide, guard);
        HashSet<PdfFont> outlined = FindOutlinedFonts(frames);
        var builder = new LineBuilder(new WordGrouper(frames.SelectMany(static frame => frame.Glyphs)), guard);
        var outlines = new OutlineText(attributes, paint, toSlide, options.Limits, guard);
        List<TextItem> items = [];
        List<TextLine> others = [];
        List<FramedGlyphs> plain = [];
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
                plain.Add(frame with { Glyphs = [.. parts[false]] });
            }
        }

        List<TextGroup> groups = options.Structure is { } structure ? new StructureOrder(structure, builder).Build(plain)
            : [.. plain.Select(frame => new TextGroup(frame.Frame, builder.Build(frame.Frame, frame.Glyphs)))];
        IReadOnlyList<RuledPath> paths = groups.Count == 0 ? [] : RuleCollector.FindPaths(marks, toSlide);
        IReadOnlyList<TaggedTable> tagged = options is { DetectTables: true, Structure: { } tree } ? new TaggedTableBuilder(tree, options.Limits.MaxTableCells, guard).Build(groups) : [];
        DetectedTables tables = FindTables(marks, toSlide, paths, groups, others, tagged);
        IReadOnlyList<RuledPath> consumed = attributes.FindRules(groups.SelectMany(static group => group.All), [.. paths.Where(path => !tables.Consumed.Contains(path))]);
        var boxes = new TextBoxBuilder(options, attributes, paint);
        var shapes = new DetectedTableBuilder(boxes, paint, new PaintMapper(guard), toSlide, options.DetectBullets);
        var blocks = new BlockAssembler(options.Grouping, options.DetectBullets);
        foreach (TextGroup group in groups)
        {
            guard.ThrowIfCancellationRequested();
            foreach (TextBlock block in blocks.Add(group, tables.Rest, tables.Tagged.ContainsKey(group)))
            {
                items.Add(boxes.Create(block));
            }

            if (tables.Tagged.TryGetValue(group, out DetectedTable? table))
            {
                items.Add(shapes.Create(table));
            }
        }

        items.AddRange(blocks.Finish().Select(boxes.Create));
        foreach (DetectedTable table in tables.Tables)
        {
            Insert(items, shapes.Create(table));
        }

        OrderForReading(items, marks, toSlide);
        return new TextPlan(
            items, new HashSet<PageMark>(consumed.Concat(tables.Consumed).Select(static path => path.Mark), ReferenceEqualityComparer.Instance), new UnclearStructure(tables.Rejected, blocks.Separate));
    }

    // A table is read before the first text that is below it and not beside it.
    private static void Insert(List<TextItem> items, TextItem table)
    {
        PdfRectangle bounds = table.Bounds;
        int index = items.FindIndex(item => item.Bounds is var box && box.Y0 >= bounds.Y1 - RuleCollector.Tolerance && box.X0 < bounds.X1 && box.X1 > bounds.X0);
        items.Insert(index < 0 ? items.Count : index, table);
    }

    private DetectedTables FindTables(
        IReadOnlyList<PageMark> marks, in PdfMatrix toSlide, IReadOnlyList<RuledPath> paths, List<TextGroup> groups, List<TextLine> others, IReadOnlyList<TaggedTable> tagged)
    {
        if (!options.DetectUnruledTables && (!options.DetectTables || (paths.Count == 0 && tagged.Count == 0)))
        {
            return DetectedTables.None;
        }

        PdfMatrix matrix = toSlide;

        // Invisible text is not in the way of a table and gets a text box of its own.
        HashSet<TextGroup> taken = [.. tagged.SelectMany(static table => table.Groups)];
        ILookup<bool, TextLine> lines = groups.Where(group => !group.Frame.IsInvisible && !taken.Contains(group)).SelectMany(static group => group.All)
            .ToLookup(static line => line.Frame is { Angle: 0, IsVertical: false });
        TextLine[] upright = [.. lines[true]];
        TextLine[] rest = [.. lines[false], .. others.Where(static line => !line.Frame.IsInvisible)];
        DetectedTables tables = options.DetectTables ? Detect(upright, tagged) : DetectedTables.None;
        if (!options.DetectUnruledTables)
        {
            return tables;
        }

        IReadOnlyList<TaggedTable> unruled = new UnruledTableDetector(options.Limits.MaxTableCells, new WorkBudget(guard)).Detect([.. upright.Where(line => !tables.Rest.ContainsKey(line))]);
        if (unruled.Count == 0)
        {
            return tables;
        }

        HashSet<TextLine> used = [.. unruled.SelectMany(static table => table.Parts)];
        return Detect(options.DetectTables ? [.. upright.Where(line => !used.Contains(line))] : [], [.. tagged, .. unruled]);

        DetectedTables Detect(IReadOnlyList<TextLine> texts, IReadOnlyList<TaggedTable> known)
        {
            return new TableDetector(marks, matrix, options.Limits.MaxTableCells, new WorkBudget(guard)).Detect(paths, texts, rest, known);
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
