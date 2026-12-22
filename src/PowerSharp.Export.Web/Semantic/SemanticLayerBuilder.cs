// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Media;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Export.Web.Semantic;

/// <summary>A piece of the content of a slide in reading order.</summary>
/// <param name="Role"><see cref="StructureRole.P"/> for a paragraph, <see cref="StructureRole.Table"/> or <see cref="StructureRole.Figure"/>.</param>
/// <param name="Reference">The ref of the paragraph or the shape.</param>
/// <param name="Shape">The ref of the shape.</param>
internal sealed record SemanticBlock(StructureRole Role, string Reference, string Shape);

/// <summary>The content of a slide.</summary>
/// <param name="Title">The ref of the title shape, or <see langword="null"/>.</param>
/// <param name="Blocks">Everything else.</param>
internal sealed record SemanticPage(string? Title, IReadOnlyList<SemanticBlock> Blocks);

/// <summary>
/// Builds the semantic layer (T30.03.04, FR-WEB-025, FR-WEB-028, spec 30 section 6.2). What belongs to it, and in which order, is what the structure tags and
/// element markers of the scene say, as in tagged PDF: artifacts, such as footers, decorative shapes and the shapes of the layout, are not in it. The
/// content of a block comes from the model.
/// </summary>
internal sealed class SemanticLayerBuilder
{
    private const int MaxDepth = 64;
    private const string TextStep = "/text";
    private const string ParagraphStep = "/para:";

    private readonly HtmlExportSession _session;
    private readonly SemanticTextWriter _text;
    private readonly SemanticTableWriter _tables;
    private readonly SemanticFigureWriter _figures;

    /// <summary>Creates the builder of an export.</summary>
    /// <param name="session">The export.</param>
    public SemanticLayerBuilder(HtmlExportSession session)
    {
        _session = session;
        _text = new SemanticTextWriter(session);
        _tables = new SemanticTableWriter(session, _text);
        _figures = new SemanticFigureWriter(session, _text);
    }

    /// <summary>Reads the content of a slide from its scene.</summary>
    public SemanticPage Collect(RenderedSlide slide)
    {
        DisplayList list = slide.Scene.DisplayList;
        var reader = new TagReader(list);
        reader.Read(list.Commands, list.Payloads, 0);
        return reader.Complete(this);
    }

    /// <summary>Writes the text of the title into the heading that was just started.</summary>
    public void WriteTitle(HtmlWriter writer, RenderedSlide slide, SemanticPage content)
    {
        Paragraph[] paragraphs = content.Title is null ? [] : [.. GetParagraphs(content.Title).Where(SemanticTextWriter.HasContent)];
        if (paragraphs.Length == 0)
        {
            _ = writer.Text(slide.Entry.Title);
            return;
        }

        _ = writer.Attribute("data-ref", content.Title!);
        _text.WriteAttributes(writer, paragraphs[0], withReference: false);
        for (int i = 0; i < paragraphs.Length; i++)
        {
            if (i != 0)
            {
                _ = writer.Text(" ");
            }

            _text.WriteContent(writer, paragraphs[i], slide.Entry.PageIndex, (Resolve(content.Title!) as Shape)?.ClickAction, isTitle: true);
        }
    }

    /// <summary>Writes the layer, unless the options ask for none or the slide has nothing beside its title.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="page">Its content.</param>
    /// <param name="media">Its media. What has a player is not written a second time.</param>
    /// <param name="ct">Cancels the writing of files.</param>
    public void Write(HtmlWriter writer, RenderedSlide slide, SemanticPage page, IReadOnlyList<MediaItem> media, CancellationToken ct)
    {
        SemanticPage content = page with { Blocks = [.. page.Blocks.Where(block => !media.Any(item => item.Source is not null && item.Reference == block.Shape))] };
        if (_session.Options.SemanticLayer == HtmlSemanticLayer.None || content.Blocks.Count == 0)
        {
            return;
        }

        int index = slide.Entry.PageIndex;
        _ = writer.StartElement("div").Attribute("class", _session.Options.SemanticLayer == HtmlSemanticLayer.Visible ? "ps-text" : "ps-text ps-hidden").NewLine();
        for (int i = 0; i < content.Blocks.Count;)
        {
            SemanticBlock block = content.Blocks[i];
            WriteShapeHook(writer, slide.Entry, block.Shape, isStart: true);
            if (block.Role == StructureRole.P)
            {
                // The paragraphs of a shape are one text: a list does not go on in the next shape.
                int end = i;
                while (end < content.Blocks.Count && content.Blocks[end].Role == StructureRole.P && content.Blocks[end].Shape == block.Shape)
                {
                    end++;
                }

                IEnumerable<Paragraph> paragraphs = content.Blocks.Skip(i).Take(end - i).Select(item => Resolve(item.Reference)).OfType<Paragraph>();
                _text.WriteParagraphs(writer, paragraphs, index, (Resolve(block.Shape) as Shape)?.ClickAction);
                WriteShapeHook(writer, slide.Entry, block.Shape, isStart: false);
                i = end;
                continue;
            }

            switch (Resolve(block.Reference))
            {
                case Table table when block.Role == StructureRole.Table:
                    _tables.Write(writer, table, block.Reference, index);
                    break;
                case Shape shape:
                    _figures.Write(writer, slide, shape, block.Reference, media.FirstOrDefault(item => item.Reference == block.Reference)?.Link, ct);
                    break;
                default:
                    break;
            }

            WriteShapeHook(writer, slide.Entry, block.Shape, isStart: false);
            i++;
        }

        _ = writer.EndElement().NewLine();
    }

    /// <summary>Calls a hook of the caller before or after what a shape says.</summary>
    public void WriteShapeHook(HtmlWriter writer, SlideEntry slide, string? shape, bool isStart)
    {
        if (shape is null || _session.Options.SemanticLayer == HtmlSemanticLayer.None)
        {
            return;
        }

        if (isStart)
        {
            _session.Hooks.StartShape(writer, slide, Resolve(shape) as Shape, shape);
        }
        else
        {
            _session.Hooks.EndShape(writer, slide, Resolve(shape) as Shape, shape);
        }
    }

    /// <summary>Gets the text of a slide on one line, without its title.</summary>
    public string GetText(SemanticPage content)
    {
        return HtmlExportSession.OneLine(string.Join(' ', content.Blocks.Select(block => Resolve(block.Reference) switch
        {
            Paragraph paragraph => paragraph.Text,
            Table table => string.Join(' ', table.Rows.SelectMany(static row => row.Cells).SelectMany(static cell => cell.TextBody?.Paragraphs ?? []).Select(static paragraph => paragraph.Text)),
            Shape shape => SemanticFigureWriter.GetLabel(shape),
            _ => string.Empty,
        })));
    }

    private object? Resolve(string reference)
    {
        return ElementRef.TryParse(reference, out ElementRef? parsed) ? parsed.Resolve(_session.Presentation).Node : null;
    }

    private IReadOnlyList<Paragraph> GetParagraphs(string shape)
    {
        return Resolve(shape) is AutoShape { TextBody: { } body } ? body.Paragraphs : [];
    }

    // Walks the commands of a page and notes the tags and markers.
    private sealed class TagReader(DisplayList page)
    {
        private readonly List<string> _elements = [];
        private readonly List<OpenTag> _tags = [];
        private readonly List<(OpenTag Top, SemanticBlock Block)> _blocks = [];
        private readonly HashSet<string> _paragraphs = new(StringComparer.Ordinal);
        private readonly List<StructureTag> _order = [];
        private int _artifacts;
        private string? _title;

        public void Read(ReadOnlySpan<Command> commands, CommandPayloads payloads, int depth)
        {
            foreach (Command command in commands)
            {
                switch (command.Opcode)
                {
                    case Opcode.BeginArtifact:
                        _artifacts++;
                        break;
                    case Opcode.EndArtifact:
                        _artifacts--;
                        break;
                    case Opcode.BeginElement:
                        BeginElement(command.AsBeginElement(payloads).ElementRef);
                        break;
                    case Opcode.EndElement:
                        _elements.RemoveAt(_elements.Count - 1);
                        break;
                    case Opcode.BeginTag:
                        BeginTag((StructureTag)page.Resources.Tags[command.AsBeginTag().Tag]);
                        break;
                    case Opcode.EndTag:
                        EndTag();
                        break;
                    case Opcode.DrawList when depth < MaxDepth:
                        SubList list = page.Resources.SubLists[command.AsDrawList(payloads).SubList];
                        Read(list.Commands, list.Payloads, depth + 1);
                        break;
                    default:
                        break;
                }
            }
        }

        public SemanticPage Complete(SemanticLayerBuilder builder)
        {
            // The reading order of the tags holds among the children of the page.
            IEnumerable<SemanticBlock> blocks = _order.Any(static tag => tag.ReadingOrder is not null)
                ? StructureTag.OrderSiblings(_order.ToArray()).SelectMany(index => _blocks.Where(item => ReferenceEquals(item.Top.Tag, _order[index])).Select(static item => item.Block))
                : _blocks.Select(static item => item.Block);
            return new SemanticPage(_title, [.. blocks.Where(block => block.Role != StructureRole.Figure || (builder.Resolve(block.Reference) is Shape shape && SemanticFigureWriter.IsMeaningful(shape)))
                .SelectMany(block => block.Role == StructureRole.P && !block.Reference.Contains(ParagraphStep, StringComparison.Ordinal)
                    ? builder.GetParagraphs(block.Shape).Where(static paragraph => ElementRef.TryOf(paragraph, out _)).Select(paragraph => new SemanticBlock(StructureRole.P, ElementRef.Of(paragraph).ToString(), block.Shape))
                    : [block])]);
        }

        private void BeginElement(string reference)
        {
            _elements.Add(reference);
            if (_artifacts > 0 || _tags.Count == 0)
            {
                return;
            }

            if (_tags.Exists(static tag => tag.IsLeaf))
            {
                OpenTag leaf = _tags.Find(static tag => tag.IsLeaf)!;
                Name(leaf);
                return;
            }

            int paragraph = reference.IndexOf(ParagraphStep, StringComparison.Ordinal);
            int text = reference.IndexOf(TextStep, StringComparison.Ordinal);
            if (paragraph < 0 || text < 0)
            {
                return;
            }

            int end = reference.IndexOf('/', paragraph + 1);
            string name = end < 0 ? reference : reference[..end];
            _tags[^1].HasParagraph = true;
            if (_paragraphs.Add(name))
            {
                Add(new SemanticBlock(StructureRole.P, name, reference[..text]));
            }
        }

        private void BeginTag(StructureTag tag)
        {
            bool isLeaf = tag.Role is StructureRole.Table or StructureRole.Figure or (>= StructureRole.H1 and <= StructureRole.H6);
            var open = new OpenTag(tag, isLeaf && !_tags.Exists(static outer => outer.IsLeaf));
            _tags.Add(open);
            if (_tags.Count == 2)
            {
                _order.Add(tag);
            }

            if (_artifacts == 0 && open.IsLeaf && _elements.Count > 0)
            {
                Name(open);
            }
        }

        private void EndTag()
        {
            OpenTag tag = _tags[^1];

            // Bent text is one element without markers for its paragraphs.
            if (_artifacts == 0 && tag.Tag is { Role: StructureRole.P, ActualText: not null } && !tag.HasParagraph && GetShape() is { } shape && !_tags.Exists(static outer => outer.IsLeaf))
            {
                Add(new SemanticBlock(StructureRole.P, shape, shape));
            }

            _tags.RemoveAt(_tags.Count - 1);
        }

        // The shape is around the tag or, for one that is drawn as a whole, the first marker in it.
        private void Name(OpenTag leaf)
        {
            if (leaf.IsNamed || GetShape() is not { } shape)
            {
                return;
            }

            leaf.IsNamed = true;
            if (leaf.Tag.Role is StructureRole.Table or StructureRole.Figure)
            {
                Add(new SemanticBlock(leaf.Tag.Role, shape, shape));
            }
            else
            {
                _title ??= shape;
            }
        }

        private void Add(SemanticBlock block)
        {
            _blocks.Add((_tags[Math.Min(1, _tags.Count - 1)], block));
        }

        private string? GetShape()
        {
            for (int i = _elements.Count - 1; i >= 0; i--)
            {
                int text = _elements[i].IndexOf(TextStep, StringComparison.Ordinal);
                string reference = text < 0 ? _elements[i] : _elements[i][..text];
                if (reference.Contains("/shape:", StringComparison.Ordinal))
                {
                    return reference;
                }
            }

            return null;
        }
    }

    private sealed class OpenTag(StructureTag tag, bool isLeaf)
    {
        public StructureTag Tag { get; } = tag;

        // A table, a figure or the title: what is inside is a part of it.
        public bool IsLeaf { get; } = isLeaf;

        public bool IsNamed { get; set; }

        public bool HasParagraph { get; set; }
    }
}
