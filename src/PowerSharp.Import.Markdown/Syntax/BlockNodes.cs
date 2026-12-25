// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Markdown.Syntax;

/// <summary>The kind of a list (CommonMark 0.31.2, section 5.3).</summary>
internal enum ListKind
{
    /// <summary>A bullet list; items start with <c>-</c>, <c>+</c> or <c>*</c>.</summary>
    Bullet,

    /// <summary>An ordered list; items start with a number and <c>.</c> or <c>)</c>.</summary>
    Ordered,
}

/// <summary>The kinds of HTML block (CommonMark 0.31.2, section 4.6); the values are the condition numbers of the specification.</summary>
internal enum HtmlBlockKind
{
    /// <summary>Condition 1: a <c>script</c>, <c>pre</c>, <c>style</c> or <c>textarea</c> start tag, ended by its end tag.</summary>
    RawTextElement = 1,

    /// <summary>Condition 2: an HTML comment.</summary>
    Comment = 2,

    /// <summary>Condition 3: a processing instruction.</summary>
    ProcessingInstruction = 3,

    /// <summary>Condition 4: a declaration such as <c>&lt;!DOCTYPE html&gt;</c>.</summary>
    Declaration = 4,

    /// <summary>Condition 5: a CDATA section.</summary>
    CData = 5,

    /// <summary>Condition 6: a tag of a block-level element, ended by a blank line.</summary>
    BlockElement = 6,

    /// <summary>Condition 7: any other complete open or closing tag alone on its line, ended by a blank line.</summary>
    CompleteTag = 7,
}

/// <summary>The alignment of a table column (GitHub Flavored Markdown, tables extension).</summary>
internal enum TableAlignment
{
    /// <summary>The delimiter row has no colon: the renderer decides.</summary>
    None,

    /// <summary>Left aligned (<c>:---</c>).</summary>
    Left,

    /// <summary>Centered (<c>:---:</c>).</summary>
    Center,

    /// <summary>Right aligned (<c>---:</c>).</summary>
    Right,
}

/// <summary>The root of a syntax tree: the blocks of one Markdown source.</summary>
internal sealed class DocumentNode : ContainerBlockNode
{
    /// <summary>Creates an empty document.</summary>
    /// <param name="span">The source region, or <see cref="SourceSpan.None"/> for an empty source.</param>
    public DocumentNode(SourceSpan span)
        : base(span)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitDocument(this);
    }
}

/// <summary>A block quote (CommonMark 0.31.2, section 5.1).</summary>
internal sealed class BlockQuoteNode : ContainerBlockNode
{
    /// <summary>Creates an empty block quote.</summary>
    /// <param name="span">The source region.</param>
    public BlockQuoteNode(SourceSpan span)
        : base(span)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitBlockQuote(this);
    }
}

/// <summary>A list (CommonMark 0.31.2, section 5.3); its children are <see cref="ListItemNode"/> instances.</summary>
internal sealed class ListNode : BlockNode
{
    private ListNode(SourceSpan span, ListKind kind, char marker, int startNumber, bool isTight)
        : base(span)
    {
        Kind = kind;
        Marker = marker;
        StartNumber = startNumber;
        IsTight = isTight;
    }

    /// <summary>Gets the kind of the list.</summary>
    public ListKind Kind { get; }

    /// <summary>Gets the bullet character (<c>-</c>, <c>+</c> or <c>*</c>) of a bullet list, or the delimiter (<c>.</c> or <c>)</c>) of an ordered list.</summary>
    public char Marker { get; }

    /// <summary>Gets the number of the first item of an ordered list, or 0 for a bullet list.</summary>
    public int StartNumber { get; }

    /// <summary>Gets a value that tells whether the list is tight: no blank line between its items or between the direct children of an item.</summary>
    public bool IsTight { get; internal set; }

    /// <summary>Creates a bullet list.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="marker">The bullet character: <c>-</c>, <c>+</c> or <c>*</c>.</param>
    /// <param name="isTight">Whether the list is tight.</param>
    /// <returns>The list.</returns>
    /// <exception cref="ArgumentException"><paramref name="marker"/> is not a bullet character.</exception>
    public static ListNode CreateBullet(SourceSpan span, char marker, bool isTight = true)
    {
        if (marker is not ('-' or '+' or '*'))
        {
            throw new ArgumentException("A bullet marker is '-', '+' or '*'.", nameof(marker));
        }

        return new ListNode(span, ListKind.Bullet, marker, 0, isTight);
    }

    /// <summary>Creates an ordered list.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="delimiter">The delimiter after the number: <c>.</c> or <c>)</c>.</param>
    /// <param name="startNumber">The number of the first item, at most nine digits.</param>
    /// <param name="isTight">Whether the list is tight.</param>
    /// <returns>The list.</returns>
    /// <exception cref="ArgumentException"><paramref name="delimiter"/> is not an ordered-list delimiter.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="startNumber"/> is negative or has more than nine digits.</exception>
    public static ListNode CreateOrdered(SourceSpan span, char delimiter, int startNumber = 1, bool isTight = true)
    {
        if (delimiter is not ('.' or ')'))
        {
            throw new ArgumentException("An ordered-list delimiter is '.' or ')'.", nameof(delimiter));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(startNumber);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(startNumber, 999_999_999);
        return new ListNode(span, ListKind.Ordered, delimiter, startNumber, isTight);
    }

    /// <summary>Adds an item after the last one.</summary>
    /// <param name="item">The item, which must not have a parent.</param>
    public void Append(ListItemNode item)
    {
        AppendChild(item);
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitList(this);
    }
}

/// <summary>A list item (CommonMark 0.31.2, section 5.2). A GFM task item starts with a <see cref="TaskListMarkerNode"/> in its first paragraph.</summary>
internal sealed class ListItemNode : ContainerBlockNode
{
    /// <summary>Creates an empty list item.</summary>
    /// <param name="span">The source region.</param>
    public ListItemNode(SourceSpan span)
        : base(span)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitListItem(this);
    }
}

/// <summary>A thematic break (CommonMark 0.31.2, section 4.1).</summary>
internal sealed class ThematicBreakNode : BlockNode
{
    /// <summary>Creates a thematic break.</summary>
    /// <param name="span">The source region.</param>
    public ThematicBreakNode(SourceSpan span)
        : base(span)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitThematicBreak(this);
    }
}

/// <summary>The base of the two heading forms; the children are inline nodes.</summary>
internal abstract class HeadingNode : InlineContentBlockNode
{
    private protected HeadingNode(SourceSpan span, int level)
        : base(span)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 6);
        Level = level;
    }

    /// <summary>Gets the heading level, from 1 to 6.</summary>
    public int Level { get; }
}

/// <summary>An ATX heading, written with leading <c>#</c> characters (CommonMark 0.31.2, section 4.2).</summary>
internal sealed class AtxHeadingNode : HeadingNode
{
    /// <summary>Creates an ATX heading.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="level">The level, from 1 to 6.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is outside 1 to 6.</exception>
    public AtxHeadingNode(SourceSpan span, int level)
        : base(span, level)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitAtxHeading(this);
    }
}

/// <summary>A setext heading, underlined with <c>=</c> (level 1) or <c>-</c> (level 2) (CommonMark 0.31.2, section 4.3).</summary>
internal sealed class SetextHeadingNode : HeadingNode
{
    /// <summary>Creates a setext heading.</summary>
    /// <param name="span">The source region, including the underline.</param>
    /// <param name="level">The level: 1 or 2.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not 1 or 2.</exception>
    public SetextHeadingNode(SourceSpan span, int level)
        : base(span, level)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 2);
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitSetextHeading(this);
    }
}

/// <summary>The base of the two code block forms.</summary>
internal abstract class CodeBlockNode : BlockNode
{
    private string _literal = string.Empty;

    private protected CodeBlockNode(SourceSpan span, string literal)
        : base(span)
    {
        ArgumentNullException.ThrowIfNull(literal);
        _literal = literal;
    }

    /// <summary>Gets the content of the block: its lines with the indentation or fence removed, line endings normalized to LF.</summary>
    public string Literal
    {
        get => _literal;
        internal set
        {
            ArgumentNullException.ThrowIfNull(value);
            _literal = value;
        }
    }
}

/// <summary>A formula between two pairs of dollar signs that stands alone, an extension of the importer.</summary>
internal sealed class MathBlockNode : CodeBlockNode
{
    /// <summary>Creates a formula.</summary>
    /// <param name="span">The source region, including the dollar signs.</param>
    /// <param name="literal">The LaTeX between them.</param>
    public MathBlockNode(SourceSpan span, string literal = "")
        : base(span, literal)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitMathBlock(this);
    }
}

/// <summary>An indented code block (CommonMark 0.31.2, section 4.4).</summary>
internal sealed class IndentedCodeBlockNode : CodeBlockNode
{
    /// <summary>Creates an indented code block.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="literal">The content.</param>
    public IndentedCodeBlockNode(SourceSpan span, string literal = "")
        : base(span, literal)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitIndentedCodeBlock(this);
    }
}

/// <summary>A fenced code block (CommonMark 0.31.2, section 4.5).</summary>
internal sealed class FencedCodeBlockNode : CodeBlockNode
{
    /// <summary>Creates a fenced code block.</summary>
    /// <param name="span">The source region, including both fences.</param>
    /// <param name="fenceCharacter">The fence character: a backtick or a tilde.</param>
    /// <param name="fenceLength">The number of fence characters of the opening fence, at least 3.</param>
    /// <param name="info">The info string after the opening fence, with escapes and entities resolved.</param>
    /// <param name="literal">The content.</param>
    /// <exception cref="ArgumentException"><paramref name="fenceCharacter"/> is neither a backtick nor a tilde.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fenceLength"/> is below 3.</exception>
    public FencedCodeBlockNode(SourceSpan span, char fenceCharacter, int fenceLength, string info = "", string literal = "")
        : base(span, literal)
    {
        if (fenceCharacter is not ('`' or '~'))
        {
            throw new ArgumentException("A fence is made of backticks or tildes.", nameof(fenceCharacter));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(fenceLength, 3);
        ArgumentNullException.ThrowIfNull(info);
        FenceCharacter = fenceCharacter;
        FenceLength = fenceLength;
        Info = info;
    }

    /// <summary>Gets the fence character, a backtick or a tilde.</summary>
    public char FenceCharacter { get; }

    /// <summary>Gets the length of the opening fence.</summary>
    public int FenceLength { get; }

    /// <summary>Gets the info string, trimmed, or the empty string.</summary>
    public string Info { get; }

    /// <summary>Gets the first word of <see cref="Info"/>, which renderers use as the language name, or the empty string.</summary>
    public string Language
    {
        get
        {
            ReadOnlySpan<char> info = Info.AsSpan().Trim();
            int end = info.IndexOfAny(' ', '\t');
            return (end < 0 ? info : info[..end]).ToString();
        }
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitFencedCodeBlock(this);
    }
}

/// <summary>An HTML block (CommonMark 0.31.2, section 4.6).</summary>
internal sealed class HtmlBlockNode : BlockNode
{
    private string _literal;

    /// <summary>Creates an HTML block.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="kind">The start condition that opened the block.</param>
    /// <param name="literal">The raw HTML, line endings normalized to LF.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value.</exception>
    public HtmlBlockNode(SourceSpan span, HtmlBlockKind kind, string literal = "")
        : base(span)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        ArgumentNullException.ThrowIfNull(literal);
        Kind = kind;
        _literal = literal;
    }

    /// <summary>Gets the start condition that opened the block.</summary>
    public HtmlBlockKind Kind { get; }

    /// <summary>Gets the raw HTML of the block.</summary>
    public string Literal
    {
        get => _literal;
        internal set
        {
            ArgumentNullException.ThrowIfNull(value);
            _literal = value;
        }
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitHtmlBlock(this);
    }
}

/// <summary>A link reference definition (CommonMark 0.31.2, section 4.7). It produces no output but stays in the tree with its position.</summary>
internal sealed class LinkReferenceDefinitionNode : BlockNode
{
    /// <summary>Creates a link reference definition.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="label">The link label as written, without the brackets.</param>
    /// <param name="destination">The link destination, without angle brackets, with escapes and entities resolved.</param>
    /// <param name="title">The link title with escapes and entities resolved, or <see langword="null"/> when there is none.</param>
    public LinkReferenceDefinitionNode(SourceSpan span, string label, string destination, string? title = null)
        : base(span)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(destination);
        Label = label;
        Destination = destination;
        Title = title;
    }

    /// <summary>Gets the link label as written, without the brackets.</summary>
    public string Label { get; }

    /// <summary>Gets the link destination.</summary>
    public string Destination { get; }

    /// <summary>Gets the link title, or <see langword="null"/> when there is none.</summary>
    public string? Title { get; }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitLinkReferenceDefinition(this);
    }
}

/// <summary>A paragraph (CommonMark 0.31.2, section 4.8); the children are inline nodes.</summary>
internal sealed class ParagraphNode : InlineContentBlockNode
{
    /// <summary>Creates an empty paragraph.</summary>
    /// <param name="span">The source region.</param>
    public ParagraphNode(SourceSpan span)
        : base(span)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitParagraph(this);
    }
}

/// <summary>A GFM table; its children are <see cref="TableRowNode"/> instances, the header row first.</summary>
internal sealed class TableNode : BlockNode
{
    /// <summary>Creates an empty table.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="columnAlignments">The alignment of each column, as given by the delimiter row. The column count is its length.</param>
    public TableNode(SourceSpan span, IEnumerable<TableAlignment> columnAlignments)
        : base(span)
    {
        ArgumentNullException.ThrowIfNull(columnAlignments);
        ColumnAlignments = [.. columnAlignments];
    }

    /// <summary>Gets the alignment of each column.</summary>
    public IReadOnlyList<TableAlignment> ColumnAlignments { get; }

    /// <summary>Adds a row after the last one.</summary>
    /// <param name="row">The row, which must not have a parent.</param>
    public void Append(TableRowNode row)
    {
        AppendChild(row);
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitTable(this);
    }
}

/// <summary>
/// A row of a GFM table; its children are <see cref="TableCellNode"/> instances. The parser does not pad a body row
/// that has fewer cells than the table has columns, and it drops the cells beyond the last column (GFM spec 4.10); a
/// consumer treats the missing cells, from <see cref="MarkdownNode.Children"/> count up to the length of
/// <see cref="TableNode.ColumnAlignments"/>, as empty cells. A source of short rows would otherwise grow the tree by
/// the column count for every few characters.
/// </summary>
internal sealed class TableRowNode : BlockNode
{
    /// <summary>Creates an empty row.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="isHeader">Whether this is the header row.</param>
    public TableRowNode(SourceSpan span, bool isHeader = false)
        : base(span)
    {
        IsHeader = isHeader;
    }

    /// <summary>Gets a value that tells whether this is the header row.</summary>
    public bool IsHeader { get; }

    /// <summary>Adds a cell after the last one.</summary>
    /// <param name="cell">The cell, which must not have a parent.</param>
    public void Append(TableCellNode cell)
    {
        AppendChild(cell);
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitTableRow(this);
    }
}

/// <summary>A cell of a GFM table; the children are inline nodes.</summary>
internal sealed class TableCellNode : InlineContentBlockNode
{
    /// <summary>Creates an empty cell.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="alignment">The alignment of the column the cell belongs to.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="alignment"/> is not a defined value.</exception>
    public TableCellNode(SourceSpan span, TableAlignment alignment = TableAlignment.None)
        : base(span)
    {
        if (!Enum.IsDefined(alignment))
        {
            throw new ArgumentOutOfRangeException(nameof(alignment));
        }

        Alignment = alignment;
    }

    /// <summary>Gets the alignment of the column the cell belongs to.</summary>
    public TableAlignment Alignment { get; }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitTableCell(this);
    }
}
