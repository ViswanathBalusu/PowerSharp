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
    private readonly bool _savesFiles;
    private readonly CancellationToken _ct;
    private readonly Dictionary<string, ReadOnlyMemory<byte>> _files = new(StringComparer.Ordinal);
    private readonly List<string> _paths = [];

    public MarkdownDeckContent(Presentation presentation, MarkdownExportOptions options, DiagnosticsReporter reporter, bool savesFiles, CancellationToken ct)
    {
        _presentation = presentation;
        _options = options;
        _reporter = reporter;
        _savesFiles = savesFiles;
        _ct = ct;
        _inline = new MarkdownInlineWriter(MarkdownFlavors.Get(options.Flavor), MarkdownFlavors.IsGruber(options.Flavor), reporter);
    }

    // The pictures to write, in the order in which the document first names them.
    public IEnumerable<(string Path, ReadOnlyMemory<byte> Data)> Files => _paths.Select(path => (path, _files[path]));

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
        // Without a file and without a callback there is nothing to link to, and the heading says what the alternate text would.
        if (!_savesFiles && _options.ImageSaving is null)
        {
            return null;
        }

        ReadOnlyMemory<byte> data;
        string mediaType;
        if (_options.VisualImages is SlideImageFormat.BitmapImage bitmap)
        {
            using RenderedImage image = slide.RenderToImage(new RasterOptions { Dpi = 96f * bitmap.Scale, Format = bitmap.Format }, _options.Rendering, _ct);
            data = image.Encode();
            mediaType = bitmap.Format == RasterFormat.Jpeg ? "image/jpeg" : "image/png";
        }
        else
        {
            var svg = (SlideImageFormat.SvgImage)_options.VisualImages;
            using var output = new System.IO.MemoryStream();
            _ = slide.SaveAsSvg(output, svg.Options, _ct);
            data = output.ToArray();
            mediaType = "image/svg+xml";
        }

        string alt = HtmlExportSession.OneLine(slide.GetTitle());
        alt = alt.Length == 0 ? string.Create(CultureInfo.InvariantCulture, $"Slide {slide.Number}") : alt;
        return new MarkdownPicture(alt, Link(ElementRef.Of(slide), mediaType, data, alt));
    }

    public IReadOnlyList<string> NotesOf(Slide slide)
    {
        if (!_options.IncludeNotes || slide.Notes?.NotesText is not { } notes)
        {
            return [];
        }

        return [.. notes.Paragraphs.Select(paragraph => string.Join('\n', Lines(paragraph))).Where(static text => text.Length != 0)];
    }

    public IReadOnlyList<MarkdownComment> CommentsOf(Slide slide)
    {
        return _options.IncludeComments ? [.. slide.Comments.Where(static comment => comment.Parent is null).Select(ToComment)] : [];
    }

    private MarkdownComment ToComment(Comment comment)
    {
        return new MarkdownComment(
            Escape(HtmlExportSession.OneLine(comment.Author.Name)),
            comment.Created?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Escape(HtmlExportSession.OneLine(comment.Text)),
            [.. comment.Replies.Select(ToComment)]);
    }

    private string Escape(string text, bool isCell = false)
    {
        return MarkdownEscaper.Escape(text, _inline.Features, MarkdownFlavors.IsGruber(_options.Flavor), isCell: isCell);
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

            switch (shape)
            {
                case GroupShape group when depth < MaxDepth:
                    Read(group.Shapes, slide, shapes, depth + 1);
                    break;
                case PictureFrame picture:
                    AddPicture(picture, shapes);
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
        }
    }

    private void AddPicture(PictureFrame frame, List<MarkdownShape> shapes)
    {
        if (!MarkdownExportTypes.Includes(_options.ExportType, MarkdownContentKind.Picture))
        {
            return;
        }

        string alt = HtmlExportSession.OneLine(string.IsNullOrWhiteSpace(frame.AltText) ? frame.Name : frame.AltText);
        string? link = null;
        if (frame.Image is { } reference && _presentation.Images.Find(reference.Id) is { } image)
        {
            link = Link(ElementRef.Of(frame), image.ContentType, image.ReadAllBytes(), alt);
        }

        Primitives.Geometry.Rect2D bounds = frame.GetSlideBounds();
        int width = (int)Math.Round(bounds.Width.ToPoints() * 96d / 72d);
        int height = (int)Math.Round(bounds.Height.ToPoints() * 96d / 72d);
        shapes.Add(new MarkdownPictureShape(new MarkdownPicture(alt, link) { Width = width > 0 ? width : null, Height = height > 0 ? height : null }));
    }

    // FR-WEB-249: the link of the callback, or a file whose name is made from its content.
    private string? Link(ElementRef source, string mediaType, ReadOnlyMemory<byte> data, string alt)
    {
        string extension = mediaType switch
        {
            "image/png" => "png",
            "image/jpeg" => "jpg",
            "image/gif" => "gif",
            "image/svg+xml" => "svg",
            "image/bmp" => "bmp",
            "image/tiff" => "tiff",
            "image/webp" => "webp",
            "image/x-emf" or "image/emf" => "emf",
            "image/x-wmf" or "image/wmf" => "wmf",
            _ => "bin",
        };
        string name = Convert.ToHexStringLower(SHA256.HashData(data.Span))[..12] + "." + extension;
        string path = _options.ImagesFolder.TrimEnd('/') + "/" + name;
        if (_options.ImageSaving?.Invoke(new MarkdownImageContext(source, mediaType, mediaType == "image/svg+xml", data, path, alt)) is { } given)
        {
            return Html.UrlPolicy.Filter(given, Html.UrlUse.Resource, _reporter);
        }

        if (!_savesFiles)
        {
            return null;
        }

        if (_files.TryAdd(path, data))
        {
            _paths.Add(path);
        }

        return _options.BaseUrl + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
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

                cells.Add(string.Join(_inline.Features.InlineHtml ? "<br>" : " ", paragraphs.SelectMany(paragraph => _inline.Write(Segments(paragraph), isCell: true))));
            }

            rows.Add(cells);
        }

        if (isMerged)
        {
            _reporter.Report(DiagnosticDescriptors.MergedTableCellsFlattenedInMarkdown);
        }

        if (rows.Count > 0)
        {
            shapes.Add(new MarkdownTableShape(rows, alignments));
        }
    }

    private void AddNodes(IReadOnlyList<SmartArtNode> nodes, int level, List<MarkdownParagraph> paragraphs)
    {
        foreach (SmartArtNode node in nodes)
        {
            if (node.IsHidden || level >= MaxDepth)
            {
                continue;
            }

            string[] lines = [.. node.Text.Paragraphs.SelectMany(Lines)];
            if (lines.Length > 0)
            {
                paragraphs.Add(new MarkdownParagraph(lines, MarkdownListKind.Bulleted, level) { IsMarkdown = true });
            }

            AddNodes(node.Children, level + 1, paragraphs);
        }
    }

    // FR-WEB-251: the title in bold, then a table of the categories and the series.
    private void AddChart(Chart chart, List<MarkdownShape> shapes)
    {
        string title = HtmlExportSession.OneLine(chart.Title?.Text?.PlainText);
        if (title.Length > 0)
        {
            shapes.Add(new MarkdownTextShape([new MarkdownParagraph(["**" + Escape(title) + "**"]) { IsMarkdown = true }]));
        }

        ChartCategories categories = chart.Data.Categories;
        if (chart.Series.Count == 0)
        {
            return;
        }

        int count = Math.Max(categories.Count, chart.Series.Max(static series => series.Values.PointCount));
        var rows = new List<IReadOnlyList<string>>
        {
            new[] { string.Empty }.Concat(chart.Series.Select(series => Escape(HtmlExportSession.OneLine(series.Name.PlainText), isCell: true))).ToArray(),
        };
        for (int i = 0; i < count; i++)
        {
            var row = new List<string> { i < categories.Count ? Escape(HtmlExportSession.OneLine(Text(categories[i].Value)), isCell: true) : string.Empty };
            row.AddRange(chart.Series.Select(series => i < series.Values.PointCount ? Escape(Text(series.Values[i]), isCell: true) : string.Empty));
            rows.Add(row);
        }

        shapes.Add(new MarkdownTableShape(rows, [.. rows[0].Select(static (_, column) => column == 0 ? "left" : "right")]));
    }

    private static string Text(ChartValue value)
    {
        return value.Text ?? (value.Kind == ChartValueKind.Number ? value.Number.ToString("R", CultureInfo.InvariantCulture) : string.Empty);
    }

    private IReadOnlyList<string> Lines(Paragraph paragraph)
    {
        return _inline.Write(Segments(paragraph));
    }

    private MarkdownParagraph ToParagraph(Paragraph paragraph)
    {
        EffectiveParagraphProperties effective = paragraph.GetEffective();
        EffectiveBullet bullet = effective.Bullet;
        MarkdownListKind kind = !bullet.IsVisible ? MarkdownListKind.None
            : bullet.Kind == BulletKind.AutoNumber ? MarkdownListKind.Numbered
            : MarkdownListKind.Bulleted;
        return new MarkdownParagraph(Lines(paragraph), kind, effective.Level, bullet.StartAt, bullet.Scheme?.ToString() ?? string.Empty) { IsMarkdown = true };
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

    private static MarkdownSegment Segment(string text, EffectiveRunProperties values)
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
