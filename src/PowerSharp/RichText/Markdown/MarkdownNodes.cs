// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.RichText.Markdown;

/// <summary>What a <see cref="MarkdownBlock"/> is.</summary>
internal enum MarkdownBlockKind
{
    /// <summary>A paragraph outside lists.</summary>
    Paragraph,

    /// <summary>A bullet list item, with its first paragraph.</summary>
    BulletItem,

    /// <summary>An ordered list item, with its first paragraph.</summary>
    OrderedItem,

    /// <summary>A further paragraph of the list item in front of it.</summary>
    ItemParagraph,
}

/// <summary>What a <see cref="MarkdownInline"/> is.</summary>
internal enum MarkdownInlineKind
{
    /// <summary>Text.</summary>
    Text,

    /// <summary>A hard line break.</summary>
    HardBreak,
}

/// <summary>The formatting of a stretch of text.</summary>
[Flags]
internal enum MarkdownStyles
{
    /// <summary>Plain text.</summary>
    None = 0,

    /// <summary>Strong emphasis.</summary>
    Strong = 1,

    /// <summary>Emphasis.</summary>
    Emphasis = 2,

    /// <summary>Strikethrough.</summary>
    Strikethrough = 4,

    /// <summary>A code span.</summary>
    Code = 8,
}

/// <summary>The constructs outside the subset; each stays in the text as it was written.</summary>
internal enum MarkdownConstruct
{
    /// <summary>An ATX or setext heading.</summary>
    Heading,

    /// <summary>A line of a block quote.</summary>
    BlockQuote,

    /// <summary>An indented or fenced code block.</summary>
    CodeBlock,

    /// <summary>A thematic break.</summary>
    ThematicBreak,

    /// <summary>A GFM table.</summary>
    Table,

    /// <summary>The check box of a GFM task list item.</summary>
    TaskListItem,

    /// <summary>A link reference definition; links that refer to it stay literal too.</summary>
    LinkReferenceDefinition,

    /// <summary>An HTML block or raw inline HTML.</summary>
    Html,

    /// <summary>An image.</summary>
    Image,

    /// <summary>A link in angle brackets.</summary>
    Autolink,

    /// <summary>A list item nested deeper than <see cref="MarkdownSubsetParser.MaxListDepth"/>.</summary>
    DeepListItem,
}

/// <summary>A link: the target and title with escapes and references resolved.</summary>
/// <param name="Destination">The target as written, not percent-encoded; it may be empty.</param>
/// <param name="Title">The title, or <see langword="null"/>.</param>
internal sealed record MarkdownLink(string Destination, string? Title);

/// <summary>
/// A stretch of text with one formatting, or a hard line break. Nested emphasis is flat, because text can only be bold or not: each stretch has the
/// union of the styles around it, and neighbours differ in formatting or link.
/// </summary>
/// <param name="Kind">The kind.</param>
/// <param name="Text">The text with escapes and references resolved and soft line breaks as spaces; empty for a break.</param>
/// <param name="Styles">The formatting.</param>
/// <param name="Link">The link the text belongs to, or <see langword="null"/>. Stretches of one link share the instance.</param>
internal readonly record struct MarkdownInline(MarkdownInlineKind Kind, string Text, MarkdownStyles Styles, MarkdownLink? Link);

/// <summary>A paragraph or list item.</summary>
internal sealed class MarkdownBlock
{
    /// <summary>Creates a block.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="depth">The nesting depth of the list, 0 for an outermost one and for paragraphs outside lists.</param>
    /// <param name="startsList">Whether it is the first item of its list.</param>
    /// <param name="firstNumber">The number of the first item of its list; 0 unless it is an ordered item.</param>
    public MarkdownBlock(MarkdownBlockKind kind, int depth, bool startsList = false, int firstNumber = 0)
    {
        Kind = kind;
        Depth = depth;
        StartsList = startsList;
        FirstNumber = firstNumber;
    }

    /// <summary>Gets the kind.</summary>
    public MarkdownBlockKind Kind { get; }

    /// <summary>Gets the nesting depth of the list the block is in, from 0.</summary>
    public int Depth { get; }

    /// <summary>Gets a value that tells whether the block is the first item of a list.</summary>
    public bool StartsList { get; }

    /// <summary>Gets the number of the first item of the ordered list; CommonMark ignores the numbers of the other items.</summary>
    public int FirstNumber { get; }

    /// <summary>Gets or sets the content.</summary>
    public IReadOnlyList<MarkdownInline> Inlines { get; set; } = [];
}

/// <summary>A construct that was kept as text.</summary>
/// <param name="Construct">The construct.</param>
/// <param name="Line">The line it starts in, from 1.</param>
internal readonly record struct MarkdownWarning(MarkdownConstruct Construct, int Line);

/// <summary>The result of <see cref="MarkdownSubsetParser"/>.</summary>
/// <param name="Blocks">The blocks in document order; a list item is followed by the blocks nested in it.</param>
/// <param name="Warnings">The constructs outside the subset; those of inline content follow the block they are in.</param>
internal sealed record MarkdownSubset(IReadOnlyList<MarkdownBlock> Blocks, IReadOnlyList<MarkdownWarning> Warnings);
