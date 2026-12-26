// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;

namespace PowerSharp.Import.Html;

/// <summary>What the blocks of a document are for.</summary>
internal enum FlowTarget
{
    /// <summary>A text body, where the rows of a table are paragraphs and an image is its alternative text at most.</summary>
    Text = 0,

    /// <summary>Slides, where tables and pictures are shapes when the options say so.</summary>
    Slides = 1,
}

/// <summary>
/// Walks through a styled document and makes the flow of paragraphs, tables and pictures (spec 31 section 6.10): block elements end paragraphs, text between blocks is a paragraph
/// of its own, and blocks without content make none (FR-IMP-360). What is hidden is left out (FR-IMP-367).
/// </summary>
/// <remarks>Nothing recurses on the document, so its nesting is bounded by <see cref="HtmlImportLimits.MaxNestingDepth"/> and not by the stack of the thread.</remarks>
internal sealed class BlockBuilder
{
    private readonly HtmlConversion _conversion;
    private readonly FlowTarget _target;
    private readonly WhiteSpace _text = new();
    private readonly List<HtmlBlock> _main = [];
    private readonly List<ListState> _lists = [];
    private readonly List<HtmlPictureBlock> _pictures = [];
    private readonly bool _keepsUndeclared;

    private List<HtmlBlock> _output;
    private HtmlTextBlock? _last;
    private SpaceChain _after;
    private SpaceChain _before;
    private ListMarker? _marker;
    private int _markerDepth;
    private int _cellDepth;

    private BlockBuilder(HtmlConversion conversion, FlowTarget target)
    {
        _conversion = conversion;
        _target = target;
        _output = _main;
        _keepsUndeclared = !conversion.Options.InheritTargetFormatting;
    }

    private enum FrameKind
    {
        /// <summary>An inline element, or one that only groups others.</summary>
        Inline = 0,

        /// <summary>A block.</summary>
        Block = 1,

        /// <summary>A row of a table in a text body.</summary>
        Row = 2,

        /// <summary>A cell of such a row.</summary>
        Cell = 3,

        /// <summary>A block inside a cell, which only separates words.</summary>
        CellBlock = 4,

        /// <summary>A figure whose images are pictures.</summary>
        Figure = 5,

        /// <summary>The caption of such a figure.</summary>
        Caption = 6,

        /// <summary>The element whose content is read, whose own box is not part of it.</summary>
        Root = 7,
    }

    /// <summary>Makes the blocks of the whole document or of the fragment in it.</summary>
    /// <param name="conversion">The document and the options.</param>
    /// <param name="target">What the blocks are for.</param>
    /// <returns>The blocks in document order.</returns>
    internal static List<HtmlBlock> Build(HtmlConversion conversion, FlowTarget target)
    {
        HtmlNode html = conversion.Document.Html;
        ComputedStyle style = conversion.Cascade.Compute(html, conversion.Cascade.InitialStyle);
        var builder = new BlockBuilder(conversion, target);
        if (style.Display != DisplayKind.None)
        {
            InlineFormat format = conversion.Derive(new InlineFormat(conversion.Cascade.InitialStyle), html, style, isInline: false);
            builder.Walk(new Frame(html, FrameKind.Root, format, [conversion.Document.Body]));
        }

        return builder._main;
    }

    /// <summary>Makes the paragraphs of the content of one element, such as a cell or a caption of a table shape.</summary>
    /// <param name="conversion">The document and the options.</param>
    /// <param name="element">The element.</param>
    /// <param name="format">Its formatting.</param>
    /// <returns>The paragraphs.</returns>
    internal static List<HtmlTextBlock> BuildContent(HtmlConversion conversion, HtmlNode element, InlineFormat format)
    {
        var builder = new BlockBuilder(conversion, FlowTarget.Text);

        // The margins and the padding of the element are those of the cell, not of its text.
        builder.Walk(new Frame(element, FrameKind.Root, format, element.Children));
        return [.. builder._main.Cast<HtmlTextBlock>()];
    }

    private void Walk(Frame root)
    {
        var stack = new Stack<Frame>();
        stack.Push(root);
        while (stack.TryPeek(out Frame? frame))
        {
            if (frame.Next < frame.Children.Count)
            {
                HtmlNode child = frame.Children[frame.Next++];
                if (!_conversion.Contains(child))
                {
                    continue;
                }

                if (child.Kind == HtmlNodeKind.Text)
                {
                    AddText(child.Text, frame);
                }
                else if (child.Kind == HtmlNodeKind.Element && Enter(child, frame) is { } entered)
                {
                    stack.Push(entered);
                }

                continue;
            }

            Leave(frame);
            stack.Pop();
        }

        Flush(root);
        if (_last is { } last)
        {
            last.SpaceAfter = _after.Total;
        }
    }

    private void AddText(string text, Frame frame)
    {
        if (frame.Format.Style.Visibility == VisibilityKind.Visible)
        {
            _conversion.Guard.Tick();
            _text.Append(text, frame.Format);
        }
    }

    // Returns the frame whose children come next, or null when the element is done.
    private Frame? Enter(HtmlNode element, Frame parent)
    {
        ComputedStyle style = _conversion.Cascade.Compute(element, parent.Format.Style);
        if (style.Display == DisplayKind.None)
        {
            return null;
        }

        bool isInline = style.Display is DisplayKind.Inline or DisplayKind.InlineBlock or DisplayKind.InlineTable or DisplayKind.Contents;
        InlineFormat format = _conversion.Derive(parent.Format, element, style, isInline);
        switch (element.Name)
        {
            case "br":
                if (style.Visibility == VisibilityKind.Visible)
                {
                    _text.AppendBreak(format);
                }

                return null;
            case "wbr" or "col" or "colgroup":
                return null;
            case "img":
                AddImage(element, format);
                return null;
            case "hr":
                Flush(parent);
                return null;
            case "a" when _conversion.Links.Map(element) is { } link:
                format = format with { Link = link };
                break;
            case "q":
                // The quotation marks of the UA style sheet, which are generated content.
                format = format with { QuoteDepth = format.QuoteDepth + 1 };
                AddQuote(format, isOpening: true);
                break;
            default:
                break;
        }

        if (isInline && style.IsDeclared(CssProperty.VerticalAlign) && style.VerticalAlign.Kind is VerticalAlignKind.Top or VerticalAlignKind.TextTop or VerticalAlignKind.Middle or VerticalAlignKind.Bottom or VerticalAlignKind.TextBottom)
        {
            _conversion.ReportCss("vertical-align");
        }

        if (element.IsElement("table"))
        {
            return EnterTable(element, format, parent);
        }

        if (InlineTables.IsRowGroup(element))
        {
            return parent.Below(element, FrameKind.Inline, format);
        }

        if (element.IsElement("tr"))
        {
            return EnterRow(element, format, parent);
        }

        if (InlineTables.IsCell(element) && parent.Kind == FrameKind.Row)
        {
            if (parent.CellCount++ > 0)
            {
                _text.AppendCellTab(parent.Format);
            }

            if (style.BackgroundColor.Alpha > 0)
            {
                _conversion.ReportCss("background-color");
            }

            _cellDepth++;
            return parent.Below(element, FrameKind.Cell, format);
        }

        if (isInline)
        {
            return parent.Below(element, FrameKind.Inline, format);
        }

        if (_cellDepth > 0)
        {
            _text.AppendSpace(format);
            return parent.Below(element, FrameKind.CellBlock, format);
        }

        return EnterBlock(element, format, parent);
    }

    private Frame EnterBlock(HtmlNode element, InlineFormat format, Frame parent)
    {
        Flush(parent);
        ComputedStyle style = format.Style;
        Frame frame = parent.Below(element, FrameKind.Block, format);
        if (style.BackgroundColor.Alpha > 0)
        {
            _conversion.ReportCss("background-color");
        }

        if (HeadingLevel(element) is var level and > 0)
        {
            frame.HeadingLevel = level;
            frame.HeadingStyle = style;
        }

        AddLeftMargin(frame, style);
        OpenSpace(element, style);
        if (ListMapper.IsList(element))
        {
            _lists.Add(ListMapper.Open(element, style, _conversion.ReportCss));
            frame.ListDepth++;
            frame.OpensList = true;
        }
        else if (style.Display == DisplayKind.ListItem)
        {
            if (frame.ListDepth == 0)
            {
                // A browser counts items without a list too.
                _lists.Add(new ListState(null, style, 1));
                frame.ListDepth++;
                frame.OpensList = true;
            }

            _marker = ListMapper.Next(_lists[^1], element, style, _conversion.ReportCss);
            _markerDepth = frame.ListDepth;
            frame.HasMarker = true;
        }
        else if (_target == FlowTarget.Slides && _conversion.UsesPictures)
        {
            frame.Kind = element.IsElement("figure") ? FrameKind.Figure : element.IsElement("figcaption") && parent.Figure is not null ? FrameKind.Caption : FrameKind.Block;
            if (frame.Kind == FrameKind.Figure)
            {
                frame.Figure = new FigureState();
            }
            else if (frame.Kind == FrameKind.Caption)
            {
                frame.Outer = _output;
                _output = [];
                (frame.OuterLast, _last) = (_last, null);
                (frame.OuterAfter, _after) = (_after, default);
            }
        }

        return frame;
    }

    private Frame? EnterTable(HtmlNode element, InlineFormat format, Frame parent)
    {
        if (_cellDepth > 0)
        {
            _text.AppendSpace(format);
            return parent.Below(element, FrameKind.CellBlock, format, InlineTables.InDisplayOrder(element));
        }

        // A table in a list item, a heading or a caption is a shape too: only one in a cell of another is not of the top level.
        if (_target == FlowTarget.Slides && _conversion.TablesAsShapes)
        {
            if (format.Style.Visibility != VisibilityKind.Visible)
            {
                return null;
            }

            if (TableGrid.Read(element, format, _conversion) is { } grid)
            {
                Flush(parent);
                CloseGap();
                _conversion.CountParagraph();
                _output.Add(new HtmlTableBlock(element, grid));
                return null;
            }

            // Without cells there is nothing but a caption, and a table with too many cells is a sequence of rows.
            if (element.Descendants().Any(InlineTables.IsCell))
            {
                _conversion.ReportElement("table");
            }
        }

        Flush(parent);
        Frame frame = parent.Below(element, FrameKind.Block, format, InlineTables.InDisplayOrder(element));
        if (format.Style.BackgroundColor.Alpha > 0)
        {
            _conversion.ReportCss("background-color");
        }

        AddLeftMargin(frame, format.Style);
        OpenSpace(element, format.Style);
        return frame;
    }

    private Frame EnterRow(HtmlNode element, InlineFormat format, Frame parent)
    {
        if (_cellDepth > 0)
        {
            _text.AppendSpace(format);
            return parent.Below(element, FrameKind.CellBlock, format);
        }

        Flush(parent);
        return parent.Below(element, FrameKind.Row, format);
    }

    private void Leave(Frame frame)
    {
        if (frame.Element.IsElement("q"))
        {
            AddQuote(frame.Format, isOpening: false);
        }

        switch (frame.Kind)
        {
            case FrameKind.Inline or FrameKind.Root:
                return;
            case FrameKind.Cell:
                _cellDepth--;
                return;
            case FrameKind.CellBlock:
                _text.AppendSpace(frame.Format);
                return;
            case FrameKind.Row:
                Flush(frame, isKept: frame.CellCount > 0);
                return;
            default:
                break;
        }

        Flush(frame);
        if (frame.OpensList)
        {
            _lists.RemoveAt(_lists.Count - 1);
        }

        if (frame.Kind == FrameKind.Caption)
        {
            // The space after its last paragraph is that of the caption alone.
            CloseGap();
            frame.Figure!.Caption.AddRange(_output);
            _output = frame.Outer!;
            _last = frame.OuterLast;
            _after = frame.OuterAfter;
        }
        else if (frame.Kind == FrameKind.Figure)
        {
            EndFigure(frame);
        }

        CloseSpace(frame.Element, frame.Format.Style);

        // A marker without text goes with its item.
        if (frame.HasMarker)
        {
            _marker = null;
        }
    }

    // The caption belongs to the last picture of the figure. Without a picture its text is ordinary text.
    private void EndFigure(Frame frame)
    {
        FigureState figure = frame.Figure!;
        if (figure.Caption.Count == 0)
        {
            return;
        }

        if (figure.Picture is { } picture)
        {
            picture.Caption = [.. figure.Caption.OfType<HtmlTextBlock>()];
            _output.AddRange(figure.Caption.Where(static block => block is not HtmlTextBlock));
            return;
        }

        CloseGap();
        _output.AddRange(figure.Caption);
    }

    // The paragraph so far belongs to the block around the element that starts, or to the one that ends.
    private void Flush(Frame frame, bool isKept = false)
    {
        IReadOnlyList<HtmlInline>? items = _text.Finish();
        if (items is null && !isKept)
        {
            FlushPictures(frame);
            return;
        }

        _conversion.CountParagraph();
        items ??= [];
        HtmlTextBlock block = new()
        {
            Items = items,
            Format = frame.BlockFormat,
            HeadingLevel = frame.HeadingLevel,
            HeadingStyle = frame.HeadingStyle,
            ListDepth = frame.ListDepth,
            Marker = _markerDepth == frame.ListDepth ? _marker : null,
            MarginLeft = frame.MarginLeft,
            Override = OverrideOf(items),
        };
        if (block.Marker is not null)
        {
            _marker = null;
        }

        Interrupt(block);
        SpaceChain.Collapse(ref _after, ref _before);
        if (_last is { } last)
        {
            last.SpaceAfter = _after.Total;
        }

        block.SpaceBefore = _before.Total;
        _before = default;
        _after = default;
        _last = block;
        _output.Add(block);
        FlushPictures(frame);
    }

    // Images stand after the paragraph that has them.
    private void FlushPictures(Frame frame)
    {
        if (_pictures.Count == 0)
        {
            return;
        }

        CloseGap();
        foreach (HtmlPictureBlock picture in _pictures)
        {
            _output.Add(picture);
            if (frame.Figure is { } figure)
            {
                figure.Picture = picture;
            }
        }

        _pictures.Clear();
    }

    // What stands next is no paragraph, so the space after the last one is known.
    private void CloseGap()
    {
        if (_last is { } last)
        {
            last.SpaceAfter = _after.Total;
        }

        _last = null;
        _after = default;
        _before = default;
    }

    // A paragraph without a number, or one with a number of a list further out, ends the counting of the lists at its level and below (NumberingSequencer).
    private void Interrupt(HtmlTextBlock block)
    {
        bool isNumbered = block.Marker?.Bullet is RichText.Bullet.AutoNumber;
        int level = Math.Min(Math.Max(block.ListDepth, 1), StyleMapper.MaxLevel + 1);
        for (int i = _lists.Count - 1; i >= 0 && Math.Min(i + 1, StyleMapper.MaxLevel + 1) >= level; i--)
        {
            if (!(isNumbered && i == block.ListDepth - 1))
            {
                _lists[i].IsInterrupted = true;
            }
        }
    }

    // bdo is approximated by the direction of the paragraph, when all of its text is in one (FR-IMP-366).
    private TextDirection? OverrideOf(IReadOnlyList<HtmlInline> items)
    {
        TextDirection? direction = null;
        bool isFirst = true;
        bool isMixed = false;
        foreach (HtmlInline item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Text))
            {
                continue;
            }

            isMixed |= !isFirst && item.Format.Override != direction;
            direction = isFirst ? item.Format.Override : direction ?? item.Format.Override;
            isFirst = false;
        }

        if (!isMixed)
        {
            return direction;
        }

        _conversion.ReportElement("bdo");
        return null;
    }

    private void AddQuote(InlineFormat format, bool isOpening)
    {
        if (format.Style.Visibility == VisibilityKind.Visible)
        {
            bool isOuter = format.QuoteDepth % 2 == 1;
            _text.Append(isOpening ? isOuter ? "\u201C" : "\u2018" : isOuter ? "\u201D" : "\u2019", format);
        }
    }

    private void AddImage(HtmlNode element, InlineFormat format)
    {
        if (format.Style.Visibility != VisibilityKind.Visible)
        {
            return;
        }

        string? alt = element.GetAttribute("alt");
        if (_conversion.Options.Images == HtmlImagePolicy.Ignore)
        {
            _conversion.Diagnostics.Report(DiagnosticDescriptors.HtmlImageDropped);
            return;
        }

        if (_target == FlowTarget.Slides && _conversion.UsesPictures && _conversion.Resources?.Load(element) is { } image)
        {
            _conversion.CountParagraph();
            _pictures.Add(new HtmlPictureBlock
            {
                Image = image,
                AltText = alt,
                Width = SizeOf(element, format.Style, CssProperty.Width),
                Height = SizeOf(element, format.Style, CssProperty.Height),
                Link = format.Link,
            });
            return;
        }

        // An image without alternative text leaves nothing in the text, so that is a loss like an ignored one.
        if (alt is null)
        {
            _conversion.Diagnostics.Report(DiagnosticDescriptors.HtmlImageDropped);
            return;
        }

        _text.Append(alt, format);
    }

    // CSS wins over the attribute, whose value is a number of pixels or a percentage (HTML section 2.3.4.4).
    internal static CssSize SizeOf(HtmlNode element, ComputedStyle style, CssProperty property)
    {
        CssSize size = property == CssProperty.Width ? style.Width : style.Height;
        if (style.OriginOf(property) == StyleOrigin.Author)
        {
            return size;
        }

        return element.GetAttribute(property == CssProperty.Width ? "width" : "height") is { } text && HtmlDimension.TryParse(text, out CssSize attribute) ? attribute : size;
    }

    private static int HeadingLevel(HtmlNode element)
    {
        return element.Name is ['h', >= '1' and <= '6'] name ? name[1] - '0' : 0;
    }

    private void AddLeftMargin(Frame frame, ComputedStyle style)
    {
        foreach ((CssProperty property, double points) in (ReadOnlySpan<(CssProperty, double)>)[(CssProperty.MarginLeft, style.MarginPoints(BoxSide.Left)), (CssProperty.PaddingLeft, style.PaddingPoints(BoxSide.Left))])
        {
            if (Take(frame.Element, style, property, points) is { } declared)
            {
                frame.MarginLeft = (frame.MarginLeft ?? 0) + declared;
            }
        }
    }

    private void OpenSpace(HtmlNode element, ComputedStyle style)
    {
        _before.AddMargin(Take(element, style, CssProperty.MarginTop, style.MarginPoints(BoxSide.Top)));
        _before.AddPadding(Take(element, style, CssProperty.PaddingTop, style.PaddingPoints(BoxSide.Top)));
    }

    private void CloseSpace(HtmlNode element, ComputedStyle style)
    {
        double? padding = Take(element, style, CssProperty.PaddingBottom, style.PaddingPoints(BoxSide.Bottom));
        double? margin = Take(element, style, CssProperty.MarginBottom, style.MarginPoints(BoxSide.Bottom));

        // The space of a block without content goes to what follows it.
        if (_last is null || _before.IsTouched)
        {
            _before.AddPadding(padding);
            _before.AddMargin(margin);
        }
        else
        {
            _after.AddPadding(padding);
            _after.AddMargin(margin);
        }
    }

    // The value when it has to be written (FR-IMP-369). The margin of the page around the body has no place in a text body.
    private double? Take(HtmlNode element, ComputedStyle style, CssProperty property, double points)
    {
        StyleOrigin origin = style.OriginOf(property);
        return origin >= StyleOrigin.UserAgentSemantic || (_keepsUndeclared && !(origin == StyleOrigin.UserAgent && element.Name is "body" or "html")) ? points : null;
    }

    /// <summary>What is known of the figure around an element.</summary>
    private sealed class FigureState
    {
        /// <summary>Gets or sets the last picture.</summary>
        internal HtmlPictureBlock? Picture { get; set; }

        /// <summary>Gets the caption.</summary>
        internal List<HtmlBlock> Caption { get; } = [];
    }

    /// <summary>An element whose children are being read.</summary>
    private sealed class Frame(HtmlNode element, FrameKind kind, InlineFormat format, IReadOnlyList<HtmlNode> children)
    {
        internal HtmlNode Element { get; } = element;

        internal FrameKind Kind { get; set; } = kind;

        internal InlineFormat Format { get; } = format;

        /// <summary>Gets the formatting of the nearest block, which a paragraph between the blocks has.</summary>
        internal InlineFormat BlockFormat { get; private init; } = format;

        internal IReadOnlyList<HtmlNode> Children { get; } = children;

        internal int Next { get; set; }

        internal int CellCount { get; set; }

        internal int HeadingLevel { get; set; }

        internal ComputedStyle? HeadingStyle { get; set; }

        internal int ListDepth { get; set; }

        internal bool OpensList { get; set; }

        internal bool HasMarker { get; set; }

        internal double? MarginLeft { get; set; }

        internal FigureState? Figure { get; set; }

        internal List<HtmlBlock>? Outer { get; set; }

        internal HtmlTextBlock? OuterLast { get; set; }

        internal SpaceChain OuterAfter { get; set; }

        internal Frame Below(HtmlNode child, FrameKind kind, InlineFormat format, IReadOnlyList<HtmlNode>? children = null)
        {
            return new Frame(child, kind, format, children ?? child.Children)
            {
                HeadingLevel = HeadingLevel,
                HeadingStyle = HeadingStyle,
                ListDepth = ListDepth,
                MarginLeft = MarginLeft,
                Figure = Figure,
                BlockFormat = kind == FrameKind.Inline ? BlockFormat : format,
            };
        }
    }
}
