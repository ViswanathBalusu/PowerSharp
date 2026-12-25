// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Markdown.Syntax;

/// <summary>The kind of an autolink.</summary>
internal enum AutolinkKind
{
    /// <summary>A URI in angle brackets, <c>&lt;https://example.com&gt;</c> (CommonMark 0.31.2, section 6.5).</summary>
    Uri,

    /// <summary>An e-mail address in angle brackets, <c>&lt;user@example.com&gt;</c>.</summary>
    Email,

    /// <summary>A GFM extended autolink that starts with <c>www.</c>.</summary>
    ExtendedWww,

    /// <summary>A GFM extended autolink that starts with a URL scheme such as <c>https://</c>.</summary>
    ExtendedUrl,

    /// <summary>A GFM extended autolink that is a bare e-mail address.</summary>
    ExtendedEmail,
}

/// <summary>Plain text (CommonMark 0.31.2, section 6.13). Escapes and character references are resolved.</summary>
internal sealed class TextNode : InlineNode
{
    private string _literal;

    /// <summary>Creates a text node.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="literal">The text.</param>
    public TextNode(SourceSpan span, string literal)
        : base(span)
    {
        ArgumentNullException.ThrowIfNull(literal);
        _literal = literal;
    }

    /// <summary>Gets the text.</summary>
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
        visitor.VisitText(this);
    }
}

/// <summary>A code span (CommonMark 0.31.2, section 6.1).</summary>
internal sealed class CodeSpanNode : InlineNode
{
    private string _literal;

    /// <summary>Creates a code span.</summary>
    /// <param name="span">The source region, including the backtick strings.</param>
    /// <param name="literal">The code, with line endings converted to spaces and one enclosing space stripped as the specification requires.</param>
    public CodeSpanNode(SourceSpan span, string literal)
        : base(span)
    {
        ArgumentNullException.ThrowIfNull(literal);
        _literal = literal;
    }

    /// <summary>Gets the code.</summary>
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
        visitor.VisitCodeSpan(this);
    }
}

/// <summary>A formula between dollar signs in text, an extension that is off by default.</summary>
internal sealed class MathSpanNode : InlineNode
{
    /// <summary>Creates a formula.</summary>
    /// <param name="span">The source region, including the dollar signs.</param>
    /// <param name="literal">The LaTeX between them, with line endings converted to spaces.</param>
    public MathSpanNode(SourceSpan span, string literal)
        : base(span)
    {
        ArgumentNullException.ThrowIfNull(literal);
        Literal = literal;
    }

    /// <summary>Gets the LaTeX.</summary>
    public string Literal { get; }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitMathSpan(this);
    }
}

/// <summary>Emphasis (CommonMark 0.31.2, section 6.2).</summary>
internal sealed class EmphasisNode : InlineContainerNode
{
    /// <summary>Creates empty emphasis.</summary>
    /// <param name="span">The source region, including the delimiters.</param>
    public EmphasisNode(SourceSpan span)
        : base(span)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitEmphasis(this);
    }
}

/// <summary>Strong emphasis (CommonMark 0.31.2, section 6.2).</summary>
internal sealed class StrongNode : InlineContainerNode
{
    /// <summary>Creates empty strong emphasis.</summary>
    /// <param name="span">The source region, including the delimiters.</param>
    public StrongNode(SourceSpan span)
        : base(span)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitStrong(this);
    }
}

/// <summary>GFM strikethrough, written with one or two tildes.</summary>
internal sealed class StrikethroughNode : InlineContainerNode
{
    /// <summary>Creates empty strikethrough.</summary>
    /// <param name="span">The source region, including the delimiters.</param>
    public StrikethroughNode(SourceSpan span)
        : base(span)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitStrikethrough(this);
    }
}

/// <summary>A link (CommonMark 0.31.2, section 6.3); the children are the link text.</summary>
internal sealed class LinkNode : InlineContainerNode
{
    /// <summary>Creates a link without text.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="destination">The destination, without angle brackets, with escapes and entities resolved. For a reference link it is the destination of the definition.</param>
    /// <param name="title">The title, or <see langword="null"/> when there is none.</param>
    public LinkNode(SourceSpan span, string destination, string? title = null)
        : base(span)
    {
        ArgumentNullException.ThrowIfNull(destination);
        Destination = destination;
        Title = title;
    }

    /// <summary>Gets the link destination.</summary>
    public string Destination { get; }

    /// <summary>Gets the link title, or <see langword="null"/> when there is none.</summary>
    public string? Title { get; }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitLink(this);
    }
}

/// <summary>An image (CommonMark 0.31.2, section 6.4); the children are the image description.</summary>
internal sealed class ImageNode : InlineContainerNode
{
    /// <summary>Creates an image without description.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="destination">The image destination, without angle brackets, with escapes and entities resolved.</param>
    /// <param name="title">The title, or <see langword="null"/> when there is none.</param>
    public ImageNode(SourceSpan span, string destination, string? title = null)
        : base(span)
    {
        ArgumentNullException.ThrowIfNull(destination);
        Destination = destination;
        Title = title;
    }

    /// <summary>Gets the image destination.</summary>
    public string Destination { get; }

    /// <summary>Gets the image title, or <see langword="null"/> when there is none.</summary>
    public string? Title { get; }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitImage(this);
    }
}

/// <summary>An autolink (CommonMark 0.31.2, section 6.5, and the GFM extended autolinks).</summary>
internal sealed class AutolinkNode : InlineNode
{
    /// <summary>Creates an autolink.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="kind">The kind of autolink.</param>
    /// <param name="destination">The link destination as an <c>href</c> would hold it: an e-mail address gets the <c>mailto:</c> scheme, a <c>www.</c> link gets <c>http://</c>.</param>
    /// <param name="text">The text as written, which is what a reader sees.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value.</exception>
    public AutolinkNode(SourceSpan span, AutolinkKind kind, string destination, string text)
        : base(span)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(text);
        Kind = kind;
        Destination = destination;
        Text = text;
    }

    /// <summary>Gets the kind of autolink.</summary>
    public AutolinkKind Kind { get; }

    /// <summary>Gets the link destination.</summary>
    public string Destination { get; }

    /// <summary>Gets the link text as written.</summary>
    public string Text { get; }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitAutolink(this);
    }
}

/// <summary>Raw inline HTML (CommonMark 0.31.2, section 6.6).</summary>
internal sealed class RawHtmlNode : InlineNode
{
    /// <summary>Creates a raw HTML node.</summary>
    /// <param name="span">The source region.</param>
    /// <param name="literal">The HTML as written.</param>
    public RawHtmlNode(SourceSpan span, string literal)
        : base(span)
    {
        ArgumentNullException.ThrowIfNull(literal);
        Literal = literal;
    }

    /// <summary>Gets the HTML as written.</summary>
    public string Literal { get; }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitRawHtml(this);
    }
}

/// <summary>A soft line break (CommonMark 0.31.2, section 6.7).</summary>
internal sealed class SoftBreakNode : InlineNode
{
    /// <summary>Creates a soft break.</summary>
    /// <param name="span">The source region.</param>
    public SoftBreakNode(SourceSpan span)
        : base(span)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitSoftBreak(this);
    }
}

/// <summary>A hard line break (CommonMark 0.31.2, section 6.7).</summary>
internal sealed class HardBreakNode : InlineNode
{
    /// <summary>Creates a hard break.</summary>
    /// <param name="span">The source region.</param>
    public HardBreakNode(SourceSpan span)
        : base(span)
    {
    }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitHardBreak(this);
    }
}

/// <summary>The GFM task-list marker, <c>[ ]</c> or <c>[x]</c>, at the start of the first paragraph of a list item.</summary>
internal sealed class TaskListMarkerNode : InlineNode
{
    /// <summary>Creates a task-list marker.</summary>
    /// <param name="span">The source region of the marker.</param>
    /// <param name="isChecked">Whether the box is checked.</param>
    public TaskListMarkerNode(SourceSpan span, bool isChecked)
        : base(span)
    {
        IsChecked = isChecked;
    }

    /// <summary>Gets a value that tells whether the box is checked.</summary>
    public bool IsChecked { get; }

    /// <inheritdoc />
    public override void Accept(MarkdownVisitor visitor)
    {
        visitor.VisitTaskListMarker(this);
    }
}
