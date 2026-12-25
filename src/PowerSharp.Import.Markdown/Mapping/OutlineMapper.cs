// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Equations;
using PowerSharp.Import.Markdown.FrontMatter;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Import.Markdown.Mapping;

/// <summary>Something of the source that the outline does not hold, with its line.</summary>
internal sealed record OutlineNote(int Line, string Message);

/// <summary>The lines that an item of the outline comes from.</summary>
/// <param name="Item">The JSON Pointer of the item in the outline.</param>
/// <param name="StartLine">The first line, from 1.</param>
/// <param name="EndLine">The last line.</param>
internal sealed record OutlineSource(string Item, int StartLine, int EndLine);

/// <summary>A fenced code block of a slide.</summary>
/// <param name="Item">The JSON Pointer of the slide.</param>
/// <param name="Language">The first word after the fence.</param>
/// <param name="Code">The code.</param>
internal sealed record OutlineCode(string Item, string Language, string Code);

/// <summary>A formula of a slide, which stands in its text as code until <see cref="MathMapper.Apply"/> puts it there.</summary>
/// <param name="Item">The JSON Pointer of the slide.</param>
/// <param name="Shown">The text that stands for it.</param>
/// <param name="Source">The LaTeX, on one line.</param>
/// <param name="Math">The formula.</param>
/// <param name="Line">Its first line.</param>
internal sealed record OutlineFormula(string Item, string Shown, string Source, MathItem Math, int Line);

/// <summary>The outline of a document, the images the resolver gave by source, and what was left out.</summary>
internal sealed record OutlineResult(DeckOutline Outline, IReadOnlyDictionary<string, ResourceContent> Images, IReadOnlyList<OutlineNote> Notes)
{
    /// <summary>Gets the lines of the items, slide by slide; an item comes before those in it.</summary>
    public IReadOnlyList<OutlineSource> Sources { get; init; } = [];

    /// <summary>Gets the code blocks, in order.</summary>
    public IReadOnlyList<OutlineCode> Code { get; init; } = [];

    /// <summary>Gets the formulas, in order.</summary>
    public IReadOnlyList<OutlineFormula> Formulas { get; init; } = [];

    /// <summary>Gets the front matter.</summary>
    public required FrontMatterResult FrontMatter { get; init; }
}

/// <summary>
/// Maps a Markdown document to the outline of the deck builder (spec 40 FR-ENH-063, FR-ENH-064, FR-ENH-401): headings to titles, lists to bullets with levels, tables to
/// tables, images to pictures, comments with directives to notes and layouts, block quotes to quote slides and code to monospace text. Images are read only through the resolver of the options.
/// </summary>
internal sealed class OutlineMapper
{
    private const long MaxImageBytes = 32 * 1024 * 1024;
    private const int MaxSlides = 2_000;

    private static readonly string[] s_imageTypes = ["image/png", "image/jpeg", "image/gif", "image/svg+xml", "image/bmp", "image/tiff"];

    private readonly MarkdownImportOptions _options;
    private readonly int _lineOffset;
    private readonly Dictionary<string, ResourceContent> _images = new(StringComparer.Ordinal);
    private readonly List<OutlineNote> _notes = [];
    private readonly List<OutlineSource> _sources = [];
    private readonly List<OutlineCode> _code = [];
    private readonly MathMapper _math;

    private OutlineMapper(MarkdownImportOptions options, int lineOffset)
    {
        _options = options;
        _lineOffset = lineOffset;
        _math = new MathMapper(Note, lineOffset);
    }

    public static Task<OutlineResult> MapAsync(string markdown, MarkdownImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return MapAsync(FrontMatterReader.Read(markdown), options, cancellationToken);
    }

    public static async Task<OutlineResult> MapAsync(FrontMatterResult front, MarkdownImportOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(front);
        options ??= new MarkdownImportOptions();
        var mapper = new OutlineMapper(options, front.BodyStartLine - 1);
        mapper._notes.AddRange(front.Problems.Select(static problem => new OutlineNote(problem.Line, problem.Message)));

        InlineExtensions extensions = InlineExtensions.All | InlineExtensions.MathBlocks | (options.EnableInlineMath ? InlineExtensions.InlineMath : InlineExtensions.None);
        DocumentNode document = MarkdownParser.Parse(front.Body, MarkdownLimits.From(options.Limits), extensions).Document;
        IReadOnlyList<SlideChunk> chunks = SlideSplitter.Split(document, options.SplitOn);
        var slides = new List<OutlineSlide>();
        foreach (SlideChunk chunk in chunks)
        {
            if (slides.Count == MaxSlides)
            {
                mapper.Note(chunk.Blocks[0], "The document has more than " + Number(MaxSlides) + " slides; the rest is left out.");
                break;
            }

            cancellationToken.ThrowIfCancellationRequested();
            slides.Add(await mapper.SlideAsync("/slides/" + Number(slides.Count), chunk, cancellationToken).ConfigureAwait(false));
        }

        var outline = new DeckOutline
        {
            Title = TextOf(front, "title") ?? slides.FirstOrDefault(static slide => slide.Kind == SlideKind.Title)?.Title,
            Template = TextOf(front, "template"),
            Theme = TextOf(front, "theme"),
            Slides = slides,
        };
        return new OutlineResult(outline, mapper._images, mapper._notes) { Sources = mapper._sources, Code = mapper._code, Formulas = mapper._math.Formulas, FrontMatter = front };
    }

    /// <summary>Returns a value of the front matter as text: <c>title: 2026</c> is a text too. An empty value is none.</summary>
    internal static string? TextOf(FrontMatterResult front, string key)
    {
        return front.Values.GetValueOrDefault(key) switch
        {
            string { Length: > 0 } text => text,
            bool flag => flag ? "true" : "false",
            double number => number.ToString("R", CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private void AddSource(string item, SourceSpan span)
    {
        if (!span.IsNone)
        {
            _sources.Add(new OutlineSource(item, span.StartLine + _lineOffset, span.EndLine + _lineOffset));
        }
    }

    // The text of a node, whose formulas become text that stands for them.
    private string Text(MarkdownNode node, string slide)
    {
        return InlineMapper.Markdown(node, math => _math.Map(slide, math, math.Literal, isDisplay: false));
    }

    // Titles and cells are plain text for the builder.
    private string Plain(MarkdownNode node)
    {
        if (node.Descendants().OfType<MathSpanNode>().Any())
        {
            Note(node, "A formula in a title, a subtitle or a table cell stays text.");
        }

        return InlineMapper.Plain(node);
    }

    private void Note(MarkdownNode node, string message)
    {
        _notes.Add(new OutlineNote(node.Span.StartLine + _lineOffset, message));
    }

    private async Task<OutlineSlide> SlideAsync(string item, SlideChunk chunk, CancellationToken cancellationToken)
    {
        string? title = null;
        string? subtitle = null;
        var body = new List<string>();
        var bullets = new List<OutlineBullet>();
        OutlineTable? table = null;
        OutlineImage? image = null;
        bool quote = false;
        SourceSpan titleSpan = default;
        SourceSpan subtitleSpan = default;
        SourceSpan bodySpan = default;
        SourceSpan tableSpan = default;
        SourceSpan imageSpan = default;
        SourceSpan slideSpan = default;
        SourceSpan notesSpan = default;
        var bulletSources = new List<OutlineSource>();
        foreach (BlockNode block in chunk.Blocks)
        {
            slideSpan = slideSpan.Union(block.Span);
            if (DirectiveMapper.HoldsNotes(block))
            {
                notesSpan = notesSpan.Union(block.Span);
            }
        }

        SlideDirectives directives = DirectiveMapper.Read(chunk.Blocks);
        foreach ((MarkdownNode node, string message) in directives.Problems)
        {
            Note(node, message);
        }

        var queue = new Queue<BlockNode>(chunk.Blocks);
        while (queue.TryDequeue(out BlockNode? block))
        {
            if (block is InlineContentBlockNode or TableNode or ListNode)
            {
                foreach (ImageNode picture in block.Descendants().OfType<ImageNode>())
                {
                    if (await ImageAsync(picture, cancellationToken).ConfigureAwait(false) is not { } found)
                    {
                        continue;
                    }

                    if (image is null)
                    {
                        image = found;
                        imageSpan = picture.Span;
                    }
                    else
                    {
                        Note(picture, "A slide takes one image; '" + MessageText.Sanitize(found.Source) + "' is left out.");
                    }
                }
            }

            switch (block)
            {
                case HeadingNode heading when title is null:
                    title = Plain(heading);
                    titleSpan = heading.Span;
                    break;
                case HeadingNode heading:
                    body.Add("**" + Text(heading, item) + "**");
                    bodySpan = bodySpan.Union(heading.Span);
                    break;
                case ParagraphNode paragraph:
                    bool isSubtitle = chunk.Kind == SlideChunkKind.Title && subtitle is null && title is not null;
                    if ((isSubtitle ? Plain(paragraph) : Text(paragraph, item)) is { Length: > 0 } text)
                    {
                        if (isSubtitle)
                        {
                            subtitle = text;
                            subtitleSpan = paragraph.Span;
                        }
                        else
                        {
                            body.Add(text);
                            bodySpan = bodySpan.Union(paragraph.Span);
                        }
                    }

                    break;
                case ListNode list:
                    int before = body.Count;
                    bullets.AddRange(Bullets(list, body, item, item + "/bullets", bullets.Count, bulletSources));
                    if (body.Count > before)
                    {
                        // Code inside the list became text of the body.
                        bodySpan = bodySpan.Union(list.Span);
                    }

                    break;
                case TableNode grid when table is null:
                    tableSpan = grid.Span;
                    table = new OutlineTable
                    {
                        HeaderRow = true,
                        Rows = [.. grid.Children.OfType<TableRowNode>().Select(row => (IReadOnlyList<string>)[.. row.Children.OfType<TableCellNode>().Select(Plain)])],
                    };
                    break;
                case TableNode grid:
                    Note(grid, "A slide takes one table; this one is left out.");
                    break;
                case BlockQuoteNode quoted:
                    quote = true;
                    foreach (BlockNode inner in quoted.Children.OfType<BlockNode>())
                    {
                        queue.Enqueue(inner);
                    }

                    break;
                case MathBlockNode or FencedCodeBlockNode { Language: MathMapper.Language }:
                    bodySpan = bodySpan.Union(block.Span);
                    body.Add(_math.Map(item, block, ((CodeBlockNode)block).Literal, isDisplay: true));
                    break;
                case CodeBlockNode code:
                    bodySpan = bodySpan.Union(code.Span);
                    if (code is FencedCodeBlockNode { Language.Length: > 0 } fenced)
                    {
                        _code.Add(new OutlineCode(item, fenced.Language, fenced.Literal));
                    }

                    body.Add(string.Join("\n\n", code.Literal.TrimEnd('\n').Split('\n').Select(static line => line.Length == 0 ? string.Empty : InlineMapper.Code(line))));
                    break;
                case HtmlBlockNode html when DirectiveMapper.HasOtherHtml(html.Literal):
                    Note(html, "HTML is left out.");
                    break;
                default:
                    break;
            }
        }

        AddSource(item, slideSpan);
        AddSource(item + "/title", titleSpan);
        AddSource(item + "/subtitle", subtitleSpan);
        AddSource(item + "/body", bodySpan);
        if (bulletSources.Count > 0)
        {
            _sources.Add(new OutlineSource(item + "/bullets", bulletSources.Min(static source => source.StartLine), bulletSources.Max(static source => source.EndLine)));
            _sources.AddRange(bulletSources);
        }

        AddSource(item + "/notes", directives.Notes is null ? default : notesSpan);
        AddSource(item + "/table", tableSpan);
        AddSource(item + "/image", imageSpan);
        return new OutlineSlide
        {
            Kind = chunk.Kind switch
            {
                SlideChunkKind.Title => SlideKind.Title,
                SlideChunkKind.Section => SlideKind.Section,
                _ => quote ? SlideKind.Quote : null,
            },
            Layout = directives.Layout,
            Title = title,
            Subtitle = subtitle,
            Body = body.Count == 0 ? null : string.Join("\n\n", body),
            Bullets = bullets,
            Notes = directives.Notes,
            Table = table,
            Image = image,
        };
    }

    // The items of a list with the items of the lists inside them; other blocks of an item join its text.
    private List<OutlineBullet> Bullets(ListNode list, List<string> body, string slide, string parent, int first, List<OutlineSource> sources)
    {
        var result = new List<OutlineBullet>();
        foreach (ListItemNode item in list.Children.OfType<ListItemNode>())
        {
            string pointer = parent + "/" + Number(first + result.Count);
            sources.Add(new OutlineSource(pointer, item.Span.StartLine + _lineOffset, item.Span.EndLine + _lineOffset));
            var text = new List<string>();
            var inner = new List<OutlineBullet>();
            foreach (MarkdownNode block in item.Children)
            {
                if (block is ListNode nested)
                {
                    inner.AddRange(Bullets(nested, body, slide, pointer + "/items", inner.Count, sources));
                }
                else if (block is InlineContentBlockNode content)
                {
                    text.Add(Text(content, slide));
                }
                else if (block is MathBlockNode math)
                {
                    text.Add(_math.Map(slide, math, math.Literal, isDisplay: false));
                }
                else if (block is CodeBlockNode code)
                {
                    body.Add(InlineMapper.Code(code.Literal.TrimEnd('\n')));
                }
            }

            result.Add(new OutlineBullet { Text = string.Join(' ', text), Items = inner });
        }

        return result;
    }

    private async Task<OutlineImage?> ImageAsync(ImageNode image, CancellationToken cancellationToken)
    {
        string source = image.Destination;
        if (!source.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && !_images.ContainsKey(source))
        {
            ResourceResolution? resolution = null;
            if (_options.ResourceResolver is { } resolver)
            {
                Uri? address = Uri.TryCreate(source, UriKind.Absolute, out Uri? absolute) ? absolute : null;
                var request = new ResourceRequest(ResourceKind.Image, ResourcePurpose.Import, source, address, null, null, null, null, s_imageTypes, MaxImageBytes);
                resolution = await resolver.ResolveAsync(request, cancellationToken).ConfigureAwait(false);
            }

            if (resolution is not ResourceResolution.Provided provided)
            {
                Note(image, "The image '" + MessageText.Sanitize(source) + "' was not resolved and is left out; nothing is fetched.");
                return null;
            }

            _images.Add(source, provided.Content);
        }

        string alt = InlineMapper.Plain(image);
        return new OutlineImage { Source = source, AltText = alt.Length == 0 ? null : alt };
    }
}
