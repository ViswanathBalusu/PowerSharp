// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Export.Web;

// Reads what a slide says from the model, and keeps the pictures that the document links to (FR-WEB-233 to FR-WEB-235).
internal sealed class MarkdownDeckContent
{
    private const int MaxDepth = 64;

    private readonly Presentation _presentation;
    private readonly MarkdownExportOptions _options;
    private readonly MarkdownInlineWriter _inline;
    private readonly DiagnosticsReporter _reporter;
    private readonly MarkdownImageWriter _images;
    private readonly MarkdownEscaper _escaper;
    private readonly CancellationToken _ct;
    private readonly bool _writesRefs;
    private bool _reportedMergedCells;

    public MarkdownDeckContent(Presentation presentation, MarkdownExportOptions options, MarkdownEscaper escaper, DiagnosticsReporter reporter, bool savesFiles, CancellationToken ct)
    {
        _presentation = presentation;
        _options = options;
        _escaper = escaper;
        _reporter = reporter;
        _ct = ct;
        _images = new MarkdownImageWriter(presentation, options, reporter, savesFiles, ct);
        _inline = new MarkdownInlineWriter(escaper, reporter);
        _writesRefs = options.IncludeRefs && _inline.Features.InlineHtml;
        if (options.IncludeRefs && !_writesRefs)
        {
            reporter.Report(DiagnosticDescriptors.MarkdownFlavorCannotExpressConstruct, arguments: [new KeyValuePair<string, string>("construct", "refs")]);
        }
    }

    // The pictures to write, in the order in which the document first names them.
    public IEnumerable<(string Path, ReadOnlyMemory<byte> Data)> Files => _images.Files;

    public static string? TitleOf(Slide slide)
    {
        return slide.GetTitle();
    }

    public IReadOnlyList<MarkdownShape> BodyOf(Slide slide)
    {
        var shapes = new List<MarkdownShape>();
        Read(slide.Shapes.Shapes, slide, shapes, 0);
        return shapes;
    }

    public MarkdownPicture? ImageOf(Slide slide)
    {
        return _images.GetPicture(slide);
    }

    public string? RefOf(object node)
    {
        return _writesRefs ? LlmMarkdownProfile.RefOf(node) : null;
    }

    public string? NumberLineOf(Slide slide)
    {
        return _options.ShowSlideNumbers ? MarkdownSlideExtras.NumberLine(_options.SlideNumberFormat, slide.Number, _presentation.Slides.Count, _escaper) : null;
    }

    public IReadOnlyList<MarkdownParagraph> NotesOf(Slide slide)
    {
        if (!_options.IncludeNotes || slide.Notes?.NotesText is not { } notes)
        {
            return [];
        }

        MarkdownParagraph[] paragraphs = [.. notes.Paragraphs.Select(ToParagraph)];
        return paragraphs.Any(static paragraph => paragraph.Lines.Count > 0) ? paragraphs : [];
    }

    public IReadOnlyList<IReadOnlyList<MarkdownComment>> CommentsOf(Slide slide)
    {
        return _options.IncludeComments ? [.. slide.Comments.Where(static comment => comment.Parent is null).Select(ToThread)] : [];
    }

    private List<MarkdownComment> ToThread(Comment first)
    {
        var thread = new List<MarkdownComment>();
        var open = new Stack<(Comment Comment, int Level)>();
        open.Push((first, 0));
        while (open.TryPop(out (Comment Comment, int Level) next))
        {
            thread.Add(new MarkdownComment(
                next.Level,
                _inline.WriteText(next.Comment.Author.Name.Trim()).Trim(),
                next.Comment.Created?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                _inline.WriteText(next.Comment.Text)));
            for (int i = next.Comment.Replies.Count - 1; i >= 0; i--)
            {
                open.Push((next.Comment.Replies[i], next.Level + 1));
            }
        }

        return thread;
    }

    private void Read(IEnumerable<Shape> source, Slide slide, List<MarkdownShape> shapes, int depth)
    {
        foreach (Shape shape in source)
        {
            _ct.ThrowIfCancellationRequested();
            PlaceholderType? placeholder = shape.Placeholder?.Type;
            if (shape.IsHidden || shape.IsDecorative
                || placeholder is PlaceholderType.Title or PlaceholderType.CenteredTitle or PlaceholderType.SlideNumber or PlaceholderType.DateTime or PlaceholderType.Footer or PlaceholderType.Header)
            {
                continue;
            }

            int start = shapes.Count;
            switch (shape)
            {
                case GroupShape group when depth < MaxDepth:
                    Read(group.Shapes, slide, shapes, depth + 1);
                    break;
                case PictureFrame picture:
                    if (MarkdownExportTypes.Includes(_options.ExportType, MarkdownContentKind.Picture))
                    {
                        shapes.Add(new MarkdownPictureShape(_images.GetPicture(picture)));
                    }

                    break;
                case Table table:
                    AddTable(table, shapes);
                    break;
                case SmartArtFrame smartArt:
                    var nodes = new List<MarkdownParagraph>();
                    AddNodes(smartArt.Diagram.Nodes, 0, nodes);
                    if (nodes.Count > 0)
                    {
                        shapes.Add(new MarkdownTextShape(nodes));
                    }

                    break;
                case ChartFrame chart:
                    AddChart(chart.Chart, shapes);
                    break;
                case AutoShape { TextBody: { } text }:
                    MarkdownParagraph[] paragraphs = [.. text.Paragraphs.Select(ToParagraph)];
                    if (paragraphs.Any(static paragraph => paragraph.Lines.Count > 0))
                    {
                        shapes.Add(new MarkdownTextShape(paragraphs, placeholder == PlaceholderType.Subtitle));
                    }

                    break;
                default:
                    break;
            }

            // The shapes of a group have their own refs.
            if (shapes.Count > start && shape is not GroupShape && RefOf(shape) is { } reference)
            {
                shapes[start] = shapes[start] with { Ref = reference };
            }
        }
    }

    private void AddTable(Table table, List<MarkdownShape> shapes)
    {
        var rows = new List<IReadOnlyList<string>>();
        var alignments = new List<string>();
        bool isMerged = false;
        foreach (TableRow row in table.Rows)
        {
            var cells = new List<string>();
            foreach (TableCell cell in row.Cells)
            {
                bool isCovered = cell.IsHorizontalContinuation || cell.IsVerticalContinuation;
                isMerged |= isCovered;
                Paragraph[] paragraphs = isCovered || cell.TextBody is not { } body ? [] : [.. body.Paragraphs];
                if (rows.Count == 0)
                {
                    alignments.Add((cell.TextBody is { Paragraphs.Count: > 0 } first ? first.Paragraphs[0].GetEffective().Alignment : TextAlignment.Left) switch
                    {
                        TextAlignment.Center => "center",
                        TextAlignment.Right => "right",
                        _ => "left",
                    });
                }

                cells.Add(string.Join(_inline.Features.InlineHtml ? "<br>" : " ", paragraphs.SelectMany(CellLines)));
            }

            rows.Add(cells);
        }

        if (isMerged && !_reportedMergedCells)
        {
            _reportedMergedCells = true;
            _reporter.Report(DiagnosticDescriptors.MergedTableCellsFlattenedInMarkdown);
        }

        if (rows.Count > 0)
        {
            shapes.Add(new MarkdownTableShape(rows, alignments));
        }
    }

    public void AddNodes(IReadOnlyList<SmartArtNode> nodes, int level, List<MarkdownParagraph> paragraphs)
    {
        foreach (SmartArtNode node in nodes)
        {
            if (node.IsHidden || level >= MaxDepth)
            {
                continue;
            }

            string[] lines = [.. node.Text.Paragraphs.SelectMany(paragraph => _inline.Write(Segments(paragraph)))];
            if (lines.Length > 0)
            {
                paragraphs.Add(new MarkdownParagraph(lines, MarkdownListKind.Bulleted, level) { IsMarkdown = true });
            }

            AddNodes(node.Children, level + 1, paragraphs);
        }
    }

    // FR-WEB-251: the title in bold, then a table of the categories and the series.
    public void AddChart(Chart chart, List<MarkdownShape> shapes)
    {
        string title = _inline.WriteText((chart.Title?.Text?.PlainText ?? string.Empty).Trim()).Trim();
        if (title.Length > 0)
        {
            shapes.Add(new MarkdownTextShape([new MarkdownParagraph(["**" + title + "**"]) { IsMarkdown = true }]));
        }

        ChartCategories categories = chart.Data.Categories;
        if (chart.Series.Count == 0)
        {
            return;
        }

        int count = Math.Max(categories.Count, chart.Series.Max(static series => series.Values.PointCount));
        var rows = new List<IReadOnlyList<string>>
        {
            new[] { string.Empty }.Concat(chart.Series.Select(series => Cell(series.Name.PlainText))).ToArray(),
        };
        for (int i = 0; i < count; i++)
        {
            var row = new List<string> { i < categories.Count ? Cell(Text(categories[i].Value)) : string.Empty };
            row.AddRange(chart.Series.Select(series => i < series.Values.PointCount ? Cell(Text(series.Values[i])) : string.Empty));
            rows.Add(row);
        }

        shapes.Add(new MarkdownTableShape(rows, [.. rows[0].Select(static (_, column) => column == 0 ? "left" : "right")]));
    }

    private static string Text(ChartValue value)
    {
        return value.Text ?? (value.Kind == ChartValueKind.Number ? value.Number.ToString("R", CultureInfo.InvariantCulture) : string.Empty);
    }

    private string Cell(string? text)
    {
        return MarkdownTableWriter.HasHtmlCells(_inline.Features)
            ? Html.HtmlEscaper.EscapeText(HtmlExportSession.OneLine(text))
            : _inline.WriteText(text ?? string.Empty, isCell: true);
    }

    private IReadOnlyList<string> CellLines(Paragraph paragraph)
    {
        List<MarkdownSegment> segments = Segments(paragraph);
        return MarkdownTableWriter.HasHtmlCells(_inline.Features) ? _inline.WriteHtml(segments) : _inline.Write(segments, isCell: true);
    }

    private MarkdownParagraph ToParagraph(Paragraph paragraph)
    {
        EffectiveParagraphProperties effective = paragraph.GetEffective();
        EffectiveBullet bullet = effective.Bullet;
        MarkdownListKind kind = !bullet.IsVisible ? MarkdownListKind.None
            : bullet.Kind == BulletKind.AutoNumber ? MarkdownListKind.Numbered
            : MarkdownListKind.Bulleted;
        IReadOnlyList<string> lines = _inline.Write(Segments(paragraph), canHoldBlocks: kind == MarkdownListKind.None);
        return new MarkdownParagraph(lines, kind, effective.Level, bullet.StartAt, bullet.Scheme?.ToString() ?? string.Empty) { IsMarkdown = true };
    }

    private static List<MarkdownSegment> Segments(Paragraph paragraph)
    {
        var segments = new List<MarkdownSegment>();
        foreach (InlineItem item in paragraph.Items)
        {
            switch (item)
            {
                case Run run:
                    segments.Add(Segment(run.Text, run.GetEffective()));
                    break;
                case TextField field:
                    segments.Add(Segment(field.CachedText, field.GetEffective()));
                    break;
                case LineBreak:
                    segments.Add(new MarkdownSegment("\n"));
                    break;
                case Equations.MathItem math:
                    segments.Add(new MarkdownSegment(string.Empty) { Math = math });
                    break;
                default:
                    break;
            }
        }

        return segments;
    }

    public static MarkdownSegment Segment(string text, EffectiveRunProperties values)
    {
        double baseline = values.Baseline.ToFraction();
        Hyperlink? link = values.ClickHyperlink;
        return new MarkdownSegment(text)
        {
            IsBold = values.Bold,
            IsItalic = values.Italic,
            IsStruck = values.Strike is TextStrike.Single or TextStrike.Double,
            // A link is underlined without saying so.
            IsUnderlined = link is null && values.Underline is not (TextUnderline.None or TextUnderline.Unknown),
            Script = baseline > 0d ? 1 : baseline < 0d ? -1 : 0,
            IsCode = SvgTextWriter.GenericFamily(values.Latin.Typeface) == "monospace",
            Url = link?.Url,
            Title = link?.Tooltip,
        };
    }
}
