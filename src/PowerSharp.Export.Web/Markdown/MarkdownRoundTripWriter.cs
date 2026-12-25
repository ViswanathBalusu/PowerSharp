// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Export.Web;

/// <summary>Writes a deck as the Markdown importer of PowerSharp reads it (T30.20.05, FR-ENH-065): the profile <see cref="MarkdownProfile.PowerSharpRoundTrip"/>.</summary>
/// <remarks>
/// <para>
/// <b>Slides.</b> The importer splits a document at its headings, or at its thematic breaks when it has any. So the slides are headings of the second level, with the first level for the title slide at the start and for
/// section headers, and there are breaks between them only when a slide has no title. The first heading of the first level takes the paragraph after it as the subtitle; a first slide that says something else begins
/// with the second level. The document never begins with <c>---</c>, which would open front matter. Each slide names its layout, so the importer does not choose one; it needs the same template for that.
/// </para>
/// <para>
/// <b>Text.</b> The importer hands the text of a slide to the deck builder as the Markdown subset of outlines, without the backslashes. What the subset reads in another way, such as a paragraph that begins
/// with <c>1.</c>, is found by reading it here, and is reported.
/// </para>
/// <para>
/// <b>Code.</b> Paragraphs in a font of fixed width are the lines of a fenced block. The deck has no place for its language, so the importer writes it into the tag <c>POWERSHARP.CODE</c> of the shape: an entry
/// <c>language:lines</c> for each block, separated by semicolons.
/// </para>
/// </remarks>
internal sealed class MarkdownRoundTripWriter
{
    /// <summary>The tag of a shape with the languages of its code.</summary>
    internal const string CodeTag = "POWERSHARP.CODE";

    private const int MaxDepth = 64;

    private static readonly (SlideSizePreset Preset, string Name)[] s_sizes =
    [
        (SlideSizePreset.Widescreen, "16:9"), (SlideSizePreset.Screen16x10, "16:10"), (SlideSizePreset.Screen4x3, "4:3"),
        (SlideSizePreset.A4, "A4"), (SlideSizePreset.A3, "A3"), (SlideSizePreset.Letter, "letter"),
    ];

    private readonly Presentation _presentation;
    private readonly MarkdownExportOptions _options;
    private readonly DiagnosticsReporter _reporter;
    private readonly CancellationToken _ct;
    private readonly MarkdownWriter _writer;
    private readonly MarkdownBlockWriter _blocks;
    private readonly MarkdownInlineWriter _inline;
    private readonly MarkdownImageWriter _images;
    private readonly MarkdownDeckContent _content;
    private readonly HashSet<string> _layoutNames = new(StringComparer.Ordinal);
    private readonly HashSet<SlideLayout> _namedLayouts = [];
    private bool _hasLoss;
    private PageState _page = new();

    public MarkdownRoundTripWriter(Presentation presentation, MarkdownExportOptions options, DiagnosticsReporter reporter, bool savesFiles, CancellationToken ct)
    {
        _presentation = presentation;
        _options = options;
        _reporter = reporter;
        _ct = ct;
        var escaper = new MarkdownEscaper(Features);
        _writer = new MarkdownWriter(Features, escaper, removesEmptyLines: false, options.NewLine);
        _blocks = new MarkdownBlockWriter(_writer, Features);
        _inline = new MarkdownInlineWriter(escaper, reporter, () => _hasLoss = true);
        _images = new MarkdownImageWriter(presentation, options, reporter, savesFiles, ct);
        _content = new MarkdownDeckContent(presentation, options with { IncludeRefs = false }, escaper, reporter, savesFiles, ct);

        // The importer takes the first layout with a name.
        foreach (SlideLayout layout in presentation.Masters.SelectMany(static master => master.Layouts))
        {
            if (layout.Name is { } name && _layoutNames.Add(name))
            {
                _ = _namedLayouts.Add(layout);
            }
        }
    }

    /// <summary>Gets what the importer reads: tables and formulas, and no HTML but comments.</summary>
    public static MarkdownFeatureSet Features { get; } = new(
        Tables: true,
        Strikethrough: true,
        InlineHtml: false,
        HardBreaks: HardBreakStyle.Backslash,
        Math: MathSyntax.Dollar,
        Superscript: SuperscriptSyntax.None,
        FencedCode: true,
        ImageSize: ImageSizeSyntax.None);

    /// <summary>Gets the pictures to write.</summary>
    public IEnumerable<(string Path, ReadOnlyMemory<byte> Data)> Files => _images.Files;

    /// <summary>Writes the document.</summary>
    /// <returns>The text and the number of slides in it.</returns>
    public (string Text, int Count) Write()
    {
        ExportPageSelection pages = _options.IncludeHiddenSlides ? _options.Pages with { IncludeHidden = true } : _options.Pages;
        IReadOnlyList<int> positions = pages.Resolve(_presentation);
        foreach (int position in (pages with { IncludeHidden = true }).Resolve(_presentation).Except(positions))
        {
            Report("hiddenSlide", _presentation.Slides[position - 1]);
        }

        Slide[] slides = [.. positions.Select(position => _presentation.Slides[position - 1])];
        WriteFrontMatter(slides);
        if (_presentation.Sections.Count > 0)
        {
            Report("section", null);
        }

        bool hasBreaks = slides.Any(static slide => !MarkdownWriter.HasText(slide.GetTitle()));
        for (int i = 0; i < slides.Length; i++)
        {
            _ct.ThrowIfCancellationRequested();
            WriteSlide(slides[i], isFirst: i == 0, isLast: i == slides.Length - 1, hasBreaks);
            _options.Runtime.Progress?.Report(new ExportProgress(i + 1, slides.Length, ExportProgress.WritePhase));
        }

        return (_writer.ToText(), slides.Length);
    }

    private void WriteFrontMatter(Slide[] slides)
    {
        var lines = new List<string>();
        if (MarkdownWriter.HasText(_presentation.Properties.Core.Title))
        {
            lines.Add("title: " + Quote(_presentation.Properties.Core.Title!));
        }

        SlideSize size = _presentation.SlideSize;
        string? sizeName = s_sizes.FirstOrDefault(known => SlideSize.FromPreset(known.Preset) is var preset && preset.Width == size.Width && preset.Height == size.Height).Name;
        if (sizeName is null)
        {
            Report("slideSize", null);
        }
        else
        {
            lines.Add("size: " + sizeName);
        }

        // The importer gives all slides the same footer.
        string?[] footers = [.. slides.Select(static slide => slide.HeaderFooter.IsFooterVisible && MarkdownWriter.HasText(slide.HeaderFooter.FooterText) ? slide.HeaderFooter.FooterText : null).Distinct()];
        if (footers is [{ } footer])
        {
            lines.Add("footer: " + Quote(footer));
        }
        else if (footers.Length > 1)
        {
            Report("footer", null);
        }

        bool[] numbers = [.. slides.Select(static slide => slide.HeaderFooter.IsSlideNumberVisible).Distinct()];
        if (numbers is [true])
        {
            lines.Add("paginate: true");
        }
        else if (numbers.Length > 1)
        {
            Report("slideNumber", null);
        }

        if (slides.Any(static slide => slide.HeaderFooter.IsDateTimeVisible))
        {
            Report("dateTime", null);
        }

        if (lines.Count > 0)
        {
            _writer.WriteLiteralBlock("---\n" + string.Join('\n', lines) + "\n---");
        }
    }

    private static string Quote(string text)
    {
        StringBuilder quoted = new StringBuilder(text.Length + 2).Append('"');
        foreach (char c in text.ReplaceLineEndings("\n").Trim())
        {
            _ = c switch
            {
                '"' or '\\' => quoted.Append('\\').Append(c),
                '\n' or '\v' => quoted.Append("\\n"),
                '\t' => quoted.Append("\\t"),
                _ => quoted.Append(char.IsControl(c) ? ' ' : c),
            };
        }

        return quoted.Append('"').ToString();
    }

    private void WriteSlide(Slide slide, bool isFirst, bool isLast, bool hasBreaks)
    {
        _page = new PageState();
        string? title = slide.GetTitle();
        bool hasTitle = MarkdownWriter.HasText(title);
        bool isNamed = slide.Layout is { Name: { } name } layout && _namedLayouts.Contains(layout) && MarkdownWriter.HasText(name)
            && name.Trim().Length == name.Length && !name.Any(char.IsControl) && !name.Contains("-->", StringComparison.Ordinal);
        AutoShape? subtitle = isFirst && hasTitle ? SubtitleOf(slide) : null;
        bool isTitleSlide = subtitle is not null || (isFirst && hasTitle && slide.Layout?.LayoutType == SlideLayoutType.Title && !HasParagraph(slide.Shapes.Shapes, 0));
        if (hasBreaks && (!isFirst || !isTitleSlide))
        {
            // Stars, because three hyphens at the start of a document open front matter.
            _writer.WriteLiteralBlock("***");
        }

        if (hasTitle)
        {
            bool isTop = isFirst ? isTitleSlide : slide.Layout?.LayoutType == SlideLayoutType.SectionHeader;
            _writer.WriteLiteralBlock((isTop ? "# " : "## ") + _writer.Escaper.Escape(MarkdownWriter.FoldToLine(title!), isHeading: true));
            if (title!.AsSpan().ContainsAny('\n', '\v') || HasFormat(slide.FindTitleShape()))
            {
                Report("title", slide);
            }
        }

        if (isNamed)
        {
            _writer.WriteLiteralBlock("<!-- layout: " + slide.Layout!.Name + " -->");
        }
        else
        {
            Report("layout", slide);
        }

        int before = _writer.BlockCount;
        if (subtitle is not null)
        {
            _writer.WriteBlock(_writer.Escaper.EscapeLineStart(_writer.FormatText(AgentText.GetText(subtitle.TextBody!))));
        }

        WriteShapes(slide.Shapes.Shapes, subtitle, 0);
        if (!hasTitle && _writer.BlockCount == before && ((isFirst && !isLast) || !isNamed))
        {
            // Nothing keeps it apart from the next one.
            Report("emptySlide", slide);
        }

        WriteNotes(slide);
        if (slide.Comments.Count > 0)
        {
            Report("comment", slide);
        }

        if (slide.Hidden)
        {
            Report("hiddenSlide", slide);
        }
    }

    // A subtitle that the importer reads as one: a line of plain text.
    private static AutoShape? SubtitleOf(Slide slide)
    {
        return slide.Shapes.Shapes.OfType<AutoShape>().FirstOrDefault(static shape => shape.Placeholder?.Type == PlaceholderType.Subtitle && !shape.IsHidden) is { TextBody: { } body } found
            && body.Paragraphs.Count == 1 && !BulletOf(body.Paragraphs[0]) && !HasFormat(found)
            && AgentText.GetText(body) is { } text && MarkdownWriter.HasText(text) && !text.AsSpan().ContainsAny('\n', '\v') ? found : null;
    }

    private static bool HasParagraph(IEnumerable<Shape> shapes, int depth)
    {
        return shapes.Any(shape => shape switch
        {
            GroupShape group => depth < MaxDepth && HasParagraph(group.Shapes, depth + 1),
            AutoShape { TextBody: { } body } => !IsLeftOut(shape) && body.Paragraphs.Any(static paragraph => !BulletOf(paragraph) && MarkdownWriter.HasText(AgentText.GetText(paragraph))),
            ChartFrame => true,
            _ => false,
        });
    }

    private static bool BulletOf(Paragraph paragraph)
    {
        return paragraph.GetEffective().Bullet.IsVisible;
    }

    private static bool IsLeftOut(Shape shape)
    {
        return shape.IsHidden || shape.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle or PlaceholderType.SlideNumber or PlaceholderType.DateTime
            or PlaceholderType.Footer or PlaceholderType.Header;
    }

    // Titles, subtitles and cells are plain text for the importer.
    private static bool HasFormat(Shape? shape)
    {
        return shape is ITextBodyOwner { TextBody: { } body } && HasFormat(body);
    }

    private static bool HasFormat(TextBody body)
    {
        return body.Paragraphs.Any(static paragraph => SegmentsOf(paragraph, out bool hasField).Any(static segment => segment with { Text = string.Empty, Title = null } != new MarkdownSegment(string.Empty)) || hasField);
    }

    private void WriteShapes(IEnumerable<Shape> shapes, AutoShape? subtitle, int depth)
    {
        foreach (Shape shape in shapes)
        {
            _ct.ThrowIfCancellationRequested();
            if (IsLeftOut(shape))
            {
                if (shape.IsHidden)
                {
                    Report("hiddenShape", shape);
                }

                continue;
            }

            if (ReferenceEquals(shape, subtitle))
            {
                continue;
            }

            switch (shape)
            {
                case GroupShape group when depth < MaxDepth:
                    Report("group", group);
                    WriteShapes(group.Shapes, subtitle, depth + 1);
                    break;
                case PictureFrame picture:
                    WritePicture(picture);
                    break;
                case Table table:
                    WriteTable(table);
                    break;
                case SmartArtFrame smartArt:
                    Report("smartArt", smartArt);
                    var nodes = new List<MarkdownParagraph>();
                    _content.AddNodes(smartArt.Diagram.Nodes, 0, nodes);
                    _blocks.WriteShape(new MarkdownTextShape(nodes));
                    _page.HasList |= nodes.Count > 0;
                    break;
                case ChartFrame chart:
                    Report("chart", chart);
                    var data = new List<MarkdownShape>();
                    _content.AddChart(chart.Chart, data);
                    _blocks.WriteShapes(data);
                    _page.HasTable |= data.OfType<MarkdownTableShape>().Any();
                    break;
                case AutoShape { TextBody: { } text } auto when text.Paragraphs.Any(static paragraph => MarkdownWriter.HasText(AgentText.GetText(paragraph)) || paragraph.Items.Any(static item => item is MathItem)):
                    WriteText(auto, text);
                    break;
                case { IsDecorative: true } or AutoShape { Placeholder: not null }:
                    break;
                default:
                    Report("drawing", shape);
                    break;
            }
        }
    }

    private void WritePicture(PictureFrame frame)
    {
        if (_page.HasPicture)
        {
            Report("secondPicture", frame);
        }

        if (_images.GetPicture(frame) is not { Link.Length: > 0 } picture)
        {
            Report("picture", frame);
            return;
        }

        // The name of the shape is no description.
        _blocks.WritePicture(picture with { AltText = HtmlExportSession.OneLine(frame.AltText), Title = null, Width = null, Height = null });
        _page.HasPicture = true;
    }

    private void WriteTable(Table table)
    {
        if (_page.HasTable)
        {
            Report("secondTable", table);
        }

        _page.HasTable = true;
        if (!table.Options.FirstRow)
        {
            Report("tableWithoutHeader", table);
        }

        var rows = new List<IReadOnlyList<string>>();
        var alignments = new List<string>();
        bool isMerged = false;
        bool hasLoss = false;
        foreach (TableRow row in table.Rows)
        {
            var cells = new List<string>();
            foreach (TableCell cell in row.Cells)
            {
                bool isCovered = cell.IsHorizontalContinuation || cell.IsVerticalContinuation;
                isMerged |= isCovered;
                TextBody? body = isCovered ? null : cell.TextBody;
                string text = body is null ? string.Empty : AgentText.GetText(body);
                hasLoss |= body is not null && (HasFormat(body) || text.AsSpan().ContainsAny('\n', '\v'));
                if (rows.Count == 0)
                {
                    alignments.Add((body is { Paragraphs.Count: > 0 } ? body.Paragraphs[0].GetEffective().Alignment : TextAlignment.Left) switch
                    {
                        TextAlignment.Center => "center",
                        TextAlignment.Right => "right",
                        _ => "left",
                    });
                }

                cells.Add(_inline.WriteText(text, isCell: true));
            }

            rows.Add(cells);
        }

        if (isMerged)
        {
            _reporter.Report(DiagnosticDescriptors.MergedTableCellsFlattenedInMarkdown, elementRef: RefOf(table), deduplicationKey: "PS3017 " + RefOf(table));
        }

        if (hasLoss)
        {
            Report("cellFormat", table);
        }

        _blocks.WriteShape(new MarkdownTableShape(rows, alignments));
    }

    private void WriteText(AutoShape shape, TextBody body)
    {
        if (_page.HasText)
        {
            Report("secondText", shape);
        }

        _page.HasText = true;
        Line[] lines = [.. body.Paragraphs.Select(ReadLine)];
        var languages = new Queue<(string Language, int Lines)>(LanguagesOf(shape, lines.Count(static line => line.IsCode)));
        var open = new List<MarkdownParagraph>();
        int level = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            Line line = lines[i];
            if (line.Segments.All(static segment => segment.Math is null && !MarkdownWriter.HasText(segment.Text)))
            {
                Report("emptyParagraph", shape);
                continue;
            }

            if (line.HasLoss)
            {
                Report("textFormat", shape);
            }

            if (line.Bullet is null && _page.HasList)
            {
                // The importer puts the lists after the other text.
                Report("textAfterList", shape);
            }

            if (line.Level > (line.Bullet is null ? 0 : level + 1))
            {
                Report("level", shape);
            }

            level = line.Bullet is null ? -1 : line.Level;
            if (line.IsCode)
            {
                Flush();
                int count = languages.TryPeek(out (string Language, int Lines) block) ? block.Lines : int.MaxValue;
                if (count != int.MaxValue)
                {
                    _ = languages.Dequeue();
                }

                var code = new List<string>();
                for (; i < lines.Length && lines[i].IsCode && code.Count < count; i++)
                {
                    code.Add(string.Concat(lines[i].Segments.Select(static segment => segment.Text)));
                }

                i--;
                if (code.Count < count && count != int.MaxValue)
                {
                    languages.Clear();
                }

                WriteCode(code, block.Language);
                continue;
            }

            string text = Inline(line, shape);
            if (line.Bullet is { } bullet)
            {
                _page.HasList = true;
                if (bullet.Kind == BulletKind.AutoNumber)
                {
                    Report("numberedList", shape);
                }

                open.Add(new MarkdownParagraph(
                    [text], bullet.Kind == BulletKind.AutoNumber ? MarkdownListKind.Numbered : MarkdownListKind.Bulleted, line.Level, bullet.StartAt, bullet.Scheme?.ToString() ?? string.Empty)
                { IsMarkdown = true });
            }
            else
            {
                open.Add(new MarkdownParagraph([text]) { IsMarkdown = true });
            }
        }

        Flush();

        void Flush()
        {
            if (open.Count > 0)
            {
                _blocks.WriteShape(new MarkdownTextShape([.. open]));
                open.Clear();
            }
        }
    }

    private void WriteCode(List<string> lines, string? language)
    {
        int longest = 2;
        foreach (string line in lines)
        {
            int run = 0;
            foreach (char c in line)
            {
                run = c == '`' ? run + 1 : 0;
                longest = Math.Max(longest, run);
            }
        }

        string fence = new('`', longest + 1);
        _writer.WriteLiteralBlock(fence + language + "\n" + string.Join('\n', lines) + "\n" + fence);
    }

    // The language of each block, when the tag still fits the code; when the text was changed, a language that is the only one stays.
    private List<(string Language, int Lines)> LanguagesOf(AutoShape shape, int count)
    {
        if (count == 0 || !shape.CustomData.Tags.TryGetValue(CodeTag, out string? tag))
        {
            return [];
        }

        var blocks = new List<(string Language, int Lines)>();
        foreach (string entry in tag.Split(';'))
        {
            int colon = entry.LastIndexOf(':');
            if (colon < 0 || entry[..colon].Any(static c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '`' or '\\' or '&')
                || !int.TryParse(entry.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int lines) || lines == 0)
            {
                blocks.Clear();
                break;
            }

            blocks.Add((entry[..colon], lines));
        }

        if (blocks.Sum(static block => (long)block.Lines) == count)
        {
            return blocks;
        }

        Report("codeLanguage", shape);
        return blocks.Select(static block => block.Language).Distinct(StringComparer.Ordinal).Count() == 1 ? [(blocks[0].Language, int.MaxValue)] : [];
    }

    private Line ReadLine(Paragraph paragraph)
    {
        EffectiveParagraphProperties effective = paragraph.GetEffective();
        EffectiveBullet? bullet = effective.Bullet.IsVisible ? effective.Bullet : null;
        List<MarkdownSegment> segments = SegmentsOf(paragraph, out bool hasLoss);
        for (int i = 0; i < segments.Count; i++)
        {
            MarkdownSegment segment = segments[i];
            bool isLost = segment.IsStruck || segment.IsUnderlined || segment.Script != 0 || !string.IsNullOrWhiteSpace(segment.Title) || segment.Text.AsSpan().ContainsAny('\n', '\v');
            hasLoss |= isLost;
            segments[i] = !isLost ? segment : segment with
            {
                Text = segment.Text.ReplaceLineEndings(" ").Replace('\v', ' '),
                IsStruck = false,
                IsUnderlined = false,
                Script = 0,
                Title = null,
            };
        }

        bool isCode = bullet is null && segments.Count > 0
            && segments.All(static segment => segment is { IsCode: true, IsBold: false, IsItalic: false, Url: null, Math: null }) && segments.Exists(static segment => MarkdownWriter.HasText(segment.Text));
        return new Line(segments, bullet, effective.Level, isCode, hasLoss);
    }

    // The look of the placeholder is no format of the text.
    private static List<MarkdownSegment> SegmentsOf(Paragraph paragraph, out bool hasLoss)
    {
        hasLoss = false;
        EffectiveRunProperties usual = paragraph.GetEffective().DefaultRun;
        MarkdownSegment look = MarkdownDeckContent.Segment(string.Empty, usual);
        var segments = new List<MarkdownSegment>();
        foreach (InlineItem item in paragraph.Items)
        {
            switch (item)
            {
                case Run run:
                    Add(run.Text, run.GetEffective());
                    break;
                case TextField field:
                    hasLoss = true;
                    Add(field.CachedText, field.GetEffective());
                    break;
                case LineBreak:
                    segments.Add(new MarkdownSegment("\n"));
                    break;
                case MathItem math:
                    segments.Add(new MarkdownSegment(string.Empty) { Math = math });
                    break;
                default:
                    hasLoss = true;
                    break;
            }
        }

        return segments;

        void Add(string text, EffectiveRunProperties values)
        {
            MarkdownSegment segment = MarkdownDeckContent.Segment(text, values);
            segments.Add(segment with
            {
                IsBold = segment.IsBold && !look.IsBold,
                IsItalic = segment.IsItalic && !look.IsItalic,
                IsStruck = segment.IsStruck && !look.IsStruck,
                IsUnderlined = segment.IsUnderlined && !look.IsUnderlined,
                Script = segment.Script == look.Script ? 0 : segment.Script,
                IsCode = segment.IsCode && !look.IsCode,
            });
        }
    }

    private string Inline(Line line, AutoShape shape)
    {
        MarkdownSegment[] shown = [.. line.Segments.Where(static segment => segment.Math is not null || MarkdownWriter.HasText(segment.Text))];
        if (shown is [{ Math: { } formula }])
        {
            // Between two pairs of dollar signs it is a display formula, but one in the line inside a list.
            if (formula.IsDisplay == line.Bullet is not null)
            {
                Report("formula", shape);
            }

            return MarkdownMathWriter.Write(formula, MathSyntax.Dollar, isDisplay: true);
        }

        _hasLoss = false;
        string text = string.Join(' ', _inline.Write(line.Segments));
        if (shown.Any(static segment => segment.Math is not null))
        {
            // The importer reads it with MarkdownImportOptions.EnableInlineMath only.
            Report("inlineFormula", shape);
        }
        else if (_hasLoss || !ReadsBack(line))
        {
            Report("text", shape);
        }

        return text;
    }

    // Whether the builder reads the text of the importer as it was, and nothing in it becomes a link.
    private static bool ReadsBack(Line line)
    {
        if (line.Segments.Exists(static segment => segment is { Url: null, IsCode: false } && MayBecomeLink(segment.Text)))
        {
            return false;
        }

        var text = new StringBuilder();
        for (int i = 0; i < line.Segments.Count;)
        {
            string? url = line.Segments[i].Url;
            _ = url is null ? text : text.Append('[');
            int start = i;
            do
            {
                AppendMarked(text, line.Segments[i++]);
            }
            while (i < line.Segments.Count && url is not null && line.Segments[i].Url == url);
            _ = url is null || i == start ? text : text.Append("](").Append(MarkdownInlineWriter.EncodeDestination(url)).Append(')');
        }

        string written = text.ToString().Trim();
        IReadOnlyList<MarkdownSpan> spans;
        if (line.Bullet is not null)
        {
            spans = MarkdownSubset.ReadInline(written);
        }
        else if (MarkdownSubset.Read(written) is [{ Kind: MarkdownKind.Paragraph } paragraph])
        {
            spans = paragraph.Spans;
        }
        else
        {
            return false;
        }

        return string.Concat(spans.Select(static span => span.Text)).Trim() == string.Concat(line.Segments.Select(static segment => segment.Text)).Trim()
            && spans.SelectMany(static span => span.Text.Where(static c => !char.IsWhiteSpace(c)).Select(c => (c, span.Bold, span.Italic, span.Code, span.Url)))
                .SequenceEqual(line.Segments.SelectMany(static segment => segment.Text.Where(static c => !char.IsWhiteSpace(c)).Select(c => (c, segment.IsBold, segment.IsItalic, segment.IsCode, segment.Url))));
    }

    // As the importer does it: marks without backslashes. White space at the ends stays outside.
    private static void AppendMarked(StringBuilder text, MarkdownSegment segment)
    {
        string core = segment.Text.Trim();
        if (core.Length == 0)
        {
            _ = text.Append(segment.Text);
            return;
        }

        int start = segment.Text.IndexOf(core, StringComparison.Ordinal);
        string marks = segment.IsBold ? segment.IsItalic ? "***" : "**" : segment.IsItalic ? "*" : string.Empty;
        string fence = string.Empty;
        while (segment.IsCode && (fence.Length == 0 || core.Contains(fence, StringComparison.Ordinal)))
        {
            fence += "`";
        }

        _ = text.Append(segment.Text, 0, start).Append(marks).Append(fence).Append(core).Append(fence).Append(marks).Append(segment.Text, start + core.Length, segment.Text.Length - start - core.Length);
    }

    private static bool MayBecomeLink(string text)
    {
        if (text.Contains("://", StringComparison.Ordinal) || text.Contains("www.", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        int at = text.IndexOf('@', StringComparison.Ordinal);
        while (at >= 0)
        {
            if (at > 0 && at + 1 < text.Length && char.IsAsciiLetterOrDigit(text[at - 1]) && char.IsAsciiLetterOrDigit(text[at + 1]))
            {
                return true;
            }

            at = text.IndexOf('@', at + 1);
        }

        return false;
    }

    private void WriteNotes(Slide slide)
    {
        if (!_options.IncludeNotes || slide.Notes?.NotesText is not { } body || !MarkdownWriter.HasText(AgentText.GetText(body)))
        {
            return;
        }

        string text = AgentText.GetText(body).ReplaceLineEndings("\n");
        string[] lines = [.. text.Replace('\v', '\n').Replace("-->", "-- >", StringComparison.Ordinal).Trim().Split('\n').Select(static line => line.Trim())];
        if (HasFormat(body) || string.Join('\n', lines) != text)
        {
            Report("notes", slide);
        }

        _writer.WriteLiteralBlock(lines.Length == 1 ? "<!-- notes: " + lines[0] + " -->" : "<!-- notes:\n" + string.Join('\n', lines) + "\n-->");
    }

    private void Report(string construct, object? node)
    {
        string? reference = node is null ? null : RefOf(node);
        _reporter.Report(
            DiagnosticDescriptors.MarkdownFlavorCannotExpressConstruct,
            arguments: [new KeyValuePair<string, string>("construct", construct)],
            deduplicationKey: "PS3022 " + construct + " " + reference,
            elementRef: reference);
    }

    private static string? RefOf(object node)
    {
        return ElementRef.TryOf(node, out ElementRef? reference) ? reference.ToString() : null;
    }

    private sealed record Line(List<MarkdownSegment> Segments, EffectiveBullet? Bullet, int Level, bool IsCode, bool HasLoss);

    // What the slide has so far.
    private sealed class PageState
    {
        public bool HasText { get; set; }

        public bool HasList { get; set; }

        public bool HasTable { get; set; }

        public bool HasPicture { get; set; }
    }
}
