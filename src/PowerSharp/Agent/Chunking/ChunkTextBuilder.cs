// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Chunking;

/// <summary>Writes the text of retrieval chunks (FR-AIX-190).</summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Order:</b> the order of the shapes on the slide, which is the order that screen readers use. When that order contradicts what the eye sees, by the measure
/// and the limits of the lint rule PSL3811, the visual order: rows from top to bottom.</item>
/// <item><b>Text:</b> a line for each paragraph, two spaces deeper for each level.</item>
/// <item><b>Tables:</b> a line for each row, with <c> | </c> between the cells. A merged cell shows its text once.</item>
/// <item><b>Charts:</b> type and title, then a line for each series: all values up to 12, and otherwise their number, first, last, smallest and largest.</item>
/// <item><b>Diagrams:</b> an indented line for each node.</item>
/// <item><b>Alternative text:</b> <c>Picture: </c> or <c>Description: </c> and the text, unless the element is decorative.</item>
/// </list>
/// Hidden shapes, dates, slide numbers, headers and footers are left out.
/// </remarks>
internal sealed class ChunkTextBuilder(Presentation presentation, CancellationToken cancellationToken)
{
    private const int MaxValues = 12;
    private const int MaxSeries = 24;
    private const int MaxDepth = 32;
    private readonly List<ChunkLine> _lines = [];
    private readonly Dictionary<string, int> _languages = new(StringComparer.OrdinalIgnoreCase);
    private Slide? _slide;
    private string? _title;

    /// <summary>Gets the lines of the text.</summary>
    internal IReadOnlyList<ChunkLine> Lines => _lines;

    /// <summary>Gets the language of most of the text, as its runs declare it, or else the language of the deck.</summary>
    internal string? Language => _languages.Count > 0
        ? _languages.OrderByDescending(static entry => entry.Value).ThenBy(static entry => entry.Key, StringComparer.Ordinal).First().Key
        : string.IsNullOrEmpty(presentation.Properties.Core.Language) ? null : presentation.Properties.Core.Language;

    /// <summary>Gets a value indicating whether nothing was written.</summary>
    internal bool IsEmpty => _lines.Count == 0;

    /// <summary>Writes the title of a slide, on one line.</summary>
    internal void AddTitle(Slide slide)
    {
        _slide = slide;
        _title = null;
        if (TitleRules.FindTitle(slide) is { } title && !title.IsHidden && TitleRules.ComparableText(TitleRules.BodyOf(title)) is { } text)
        {
            _title = text;
            Line(title, text, isTitle: true);
            CountLanguages(TitleRules.BodyOf(title)!);
        }
    }

    /// <summary>Writes shapes, and the shapes in their groups, in reading order; the title of the slide is left out.</summary>
    internal void AddShapes(Slide slide, IEnumerable<Shape> shapes)
    {
        _slide = slide;
        Shape? title = TitleRules.FindTitle(slide);
        var units = new List<Shape>();
        foreach (Shape shape in shapes)
        {
            Collect(shape, title, units, 0);
        }

        foreach (Shape shape in InReadingOrder(units, title))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Add(shape);
        }
    }

    /// <summary>Writes the notes of a slide.</summary>
    internal void AddNotes(Slide slide)
    {
        _slide = slide;
        if (slide.Notes is { } notes && notes.Text is { } text && !string.IsNullOrWhiteSpace(text))
        {
            Line(notes, "Notes: " + text.ReplaceLineEndings("\n").Trim());
        }
    }

    /// <summary>Starts a new block below an empty line.</summary>
    internal void Break()
    {
        if (!IsEmpty)
        {
            _lines.Add(new ChunkLine(string.Empty, null, null, null, IsTitle: false));
        }
    }

    // A group with an alternative text is met before its shapes.
    private static void Collect(Shape shape, Shape? title, List<Shape> units, int depth)
    {
        if (shape.IsHidden || ReferenceEquals(shape, title) || depth > MaxDepth
            || shape.Placeholder is { Type: PlaceholderType.DateTime or PlaceholderType.SlideNumber or PlaceholderType.Footer or PlaceholderType.Header })
        {
            return;
        }

        if (shape is not GroupShape group)
        {
            units.Add(shape);
            return;
        }

        if (AltTextOf(group) is not null)
        {
            units.Add(group);
        }

        foreach (Shape child in group.Shapes)
        {
            Collect(child, title, units, depth + 1);
        }
    }

    private static string? AltTextOf(Shape shape)
    {
        string? text = string.IsNullOrWhiteSpace(shape.AltText) ? shape.AltTextTitle : shape.AltText;
        return shape.IsDecorative || string.IsNullOrWhiteSpace(text) ? null : OneLine(text);
    }

    private static string OneLine(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    // The title takes part in the measure, as in the lint rule.
    private List<Shape> InReadingOrder(List<Shape> shapes, Shape? title)
    {
        Shape[] placed = [.. (title is null || title.IsHidden ? shapes : shapes.Prepend(title)).Where(static shape => shape is not GroupShape && !shape.GetSlideBounds().IsEmpty)];
        if (placed.Length < 2)
        {
            return shapes;
        }

        bool rightToLeft = placed[0].FindAncestor<Slide>() is { } slide ? ReadingOrder.IsRightToLeft(slide) : presentation.Settings.EffectiveRightToLeft;
        var order = VisualReadingOrder.Arrange(
            [.. placed.Select(static shape => shape.GetSlideBounds()).Select(static box => new ReadingBox(box.Left.Emu, box.Top.Emu, box.Right.Emu, box.Bottom.Emu))],
            rightToLeft, ReadingOrderRule.DefaultRowOverlapPercent, cancellationToken, Array.FindIndex(placed, ReadingOrder.IsTitle));
        (long misordered, long comparable) = order.CountMisorderedPairs(cancellationToken);
        return comparable == 0 || 100.0 * misordered / comparable <= ReadingOrderRule.DefaultMaxMisorderedPercent
            ? shapes
            : [.. shapes.Except(placed), .. order.Sequence.Select(index => placed[index]).Where(shape => !ReferenceEquals(shape, title))];
    }

    private void Add(Shape shape)
    {
        if (AltTextOf(shape) is { } description)
        {
            Line(shape, (shape.Kind == ShapeKind.Picture ? "Picture: " : "Description: ") + description);
        }

        switch (shape)
        {
            case Table table:
                AddTable(table);
                break;
            case ChartFrame frame when frame.Chart.IsReadable:
                AddChart(frame);
                break;
            case SmartArtFrame frame:
                string nodes = SmartArtChunkText.Get(frame.Diagram).ReplaceLineEndings("\n").TrimEnd();
                if (!string.IsNullOrWhiteSpace(nodes))
                {
                    Line(shape, nodes);
                }

                break;
            default:
                if (TitleRules.BodyOf(shape) is { } body && TitleRules.HasText(body))
                {
                    AddBody(shape, body);
                }

                break;
        }
    }

    private void AddBody(Shape shape, TextBody body)
    {
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            string text = AgentText.GetText(paragraph).ReplaceLineEndings(" ").Trim();
            if (text.Length > 0)
            {
                Line(shape, new string(' ', 2 * paragraph.Level) + text);
            }
        }

        CountLanguages(body);
    }

    private void AddTable(Table table)
    {
        for (int row = 0; row < table.Rows.Count; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cells = new List<string>(table.Columns.Count);
            for (int column = 0; column < table.Columns.Count; column++)
            {
                TableCell cell = table[row, column];
                TextBody? body = ReferenceEquals(cell.MergeOrigin, cell) ? cell.TextBody : null;
                cells.Add(body is null ? string.Empty : OneLine(AgentText.GetText(body)));
                if (body is not null)
                {
                    CountLanguages(body);
                }
            }

            if (cells.Any(static cell => cell.Length > 0))
            {
                Line(table, string.Join(" | ", cells));
            }
        }
    }

    private void AddChart(ChartFrame frame)
    {
        Chart chart = frame.Chart;
        string title = chart.Title is { } declared ? OneLine(declared.GetEffectiveText()) : string.Empty;
        Line(frame, "Chart (" + JsonNamingPolicy.CamelCase.ConvertName(chart.Type.ToString()) + ")" + (title.Length > 0 ? ": " + title : string.Empty));
        foreach (ChartSeries series in chart.Series.Take(MaxSeries))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = OneLine(series.Name.PlainText);
            string values = Summarize(series);
            if (values.Length > 0)
            {
                Line(frame, "  " + (name.Length > 0 ? name : "Series " + Show(series.Index + 1)) + ": " + values);
            }
        }

        if (chart.Series.Count > MaxSeries)
        {
            Line(frame, "  " + Show(chart.Series.Count - MaxSeries) + " more series");
        }
    }

    private static string Summarize(ChartSeries series)
    {
        ChartDataPoint[] points = [.. series.Points.Where(static point => point.Value.Kind == ChartValueKind.Number)];
        if (points.Length <= MaxValues)
        {
            return string.Join(", ", points.Select(Show));
        }

        return Show(points.Length) + " values, first " + Show(points[0]) + ", last " + Show(points[^1])
            + ", smallest " + Show(points.MinBy(static point => point.Value.Number)!) + ", largest " + Show(points.MaxBy(static point => point.Value.Number)!);
    }

    private static string Show(ChartDataPoint point)
    {
        string category = point.Category.Kind switch
        {
            ChartValueKind.Text => OneLine(point.Category.Text ?? string.Empty),
            ChartValueKind.Number => Show(point.Category.Number),
            _ => string.Empty,
        };
        return category.Length > 0 ? category + " " + Show(point.Value.Number) : Show(point.Value.Number);
    }

    private static string Show(double value)
    {
        return value.ToString("G15", CultureInfo.InvariantCulture);
    }

    private void Line(object node, string text, bool isTitle = false)
    {
        ElementRef? reference = ElementRef.TryOf(node, out ElementRef? found) ? found : null;
        foreach (string line in text.Split('\n'))
        {
            _lines.Add(new ChunkLine(line, reference, _slide, _title, isTitle));
        }
    }

    private void CountLanguages(TextBody body)
    {
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            if (run.Properties.Language is { Length: > 0 } language)
            {
                _languages[language] = _languages.GetValueOrDefault(language) + run.Text.Length;
            }
        }
    }
}
