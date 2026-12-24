// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Import.Markdown.FrontMatter;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Import.Markdown.Mapping;

/// <summary>Something of the source that the outline does not hold, with its line.</summary>
internal sealed record OutlineNote(int Line, string Message);

/// <summary>The outline of a document, the images the resolver gave by source, and what was left out.</summary>
internal sealed record OutlineResult(DeckOutline Outline, IReadOnlyDictionary<string, ResourceContent> Images, IReadOnlyList<OutlineNote> Notes);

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

    private OutlineMapper(MarkdownImportOptions options, int lineOffset)
    {
        _options = options;
        _lineOffset = lineOffset;
    }

    public static async Task<OutlineResult> MapAsync(string markdown, MarkdownImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        options ??= new MarkdownImportOptions();
        FrontMatterResult front = FrontMatterReader.Read(markdown);
        var mapper = new OutlineMapper(options, front.BodyStartLine - 1);
        mapper._notes.AddRange(front.Problems.Select(static problem => new OutlineNote(problem.Line, problem.Message)));

        DocumentNode document = Parsing.MarkdownParser.Parse(front.Body).Document;
        IReadOnlyList<SlideChunk> chunks = SlideSplitter.Split(document, options.SplitOn);
        var slides = new List<OutlineSlide>();
        foreach (SlideChunk chunk in chunks)
        {
            if (slides.Count == MaxSlides)
            {
                mapper.Note(chunk.Blocks[0], "The document has more than " + MaxSlides.ToString(System.Globalization.CultureInfo.InvariantCulture) + " slides; the rest is left out.");
                break;
            }

            slides.Add(await mapper.SlideAsync(chunk, cancellationToken).ConfigureAwait(false));
        }

        var outline = new DeckOutline
        {
            Title = front.Values.GetValueOrDefault("title") as string ?? slides.FirstOrDefault(static slide => slide.Kind == SlideKind.Title)?.Title,
            Template = front.Values.GetValueOrDefault("template") as string,
            Theme = front.Values.GetValueOrDefault("theme") as string,
            Slides = slides,
        };
        return new OutlineResult(outline, mapper._images, mapper._notes);
    }

    private void Note(MarkdownNode node, string message)
    {
        _notes.Add(new OutlineNote(node.Span.StartLine + _lineOffset, message));
    }

    private async Task<OutlineSlide> SlideAsync(SlideChunk chunk, CancellationToken cancellationToken)
    {
        string? title = null;
        string? subtitle = null;
        var body = new List<string>();
        var bullets = new List<OutlineBullet>();
        OutlineTable? table = null;
        OutlineImage? image = null;
        bool quote = false;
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
                    title = InlineMapper.Plain(heading);
                    break;
                case HeadingNode heading:
                    body.Add("**" + InlineMapper.Markdown(heading) + "**");
                    break;
                case ParagraphNode paragraph:
                    if (InlineMapper.Markdown(paragraph) is { Length: > 0 } text)
                    {
                        if (chunk.Kind == SlideChunkKind.Title && subtitle is null && title is not null)
                        {
                            subtitle = InlineMapper.Plain(paragraph);
                        }
                        else
                        {
                            body.Add(text);
                        }
                    }

                    break;
                case ListNode list:
                    bullets.AddRange(Bullets(list, body));
                    break;
                case TableNode grid when table is null:
                    table = new OutlineTable
                    {
                        HeaderRow = true,
                        Rows = [.. grid.Children.OfType<TableRowNode>().Select(static row => (IReadOnlyList<string>)[.. row.Children.OfType<TableCellNode>().Select(InlineMapper.Plain)])],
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
                case CodeBlockNode code:
                    body.Add(string.Join("\n\n", code.Literal.TrimEnd('\n').Split('\n').Select(static line => line.Length == 0 ? string.Empty : InlineMapper.Code(line))));
                    break;
                case HtmlBlockNode html when DirectiveMapper.HasOtherHtml(html.Literal):
                    Note(html, "HTML is left out.");
                    break;
                default:
                    break;
            }
        }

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
    private static List<OutlineBullet> Bullets(ListNode list, List<string> body)
    {
        var result = new List<OutlineBullet>();
        foreach (ListItemNode item in list.Children.OfType<ListItemNode>())
        {
            var text = new List<string>();
            var inner = new List<OutlineBullet>();
            foreach (MarkdownNode block in item.Children)
            {
                if (block is ListNode nested)
                {
                    inner.AddRange(Bullets(nested, body));
                }
                else if (block is InlineContentBlockNode content)
                {
                    text.Add(InlineMapper.Markdown(content));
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
