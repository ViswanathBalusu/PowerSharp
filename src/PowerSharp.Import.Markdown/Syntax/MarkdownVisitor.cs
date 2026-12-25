// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Markdown.Syntax;

/// <summary>
/// Walks a syntax tree. Every <c>Visit</c> method of a node type calls <see cref="DefaultVisit"/>, which visits the
/// children in order; override a method to act on a node, and call the base method to continue into its children.
/// </summary>
/// <remarks>The order is depth first and parents before children, which is document order.</remarks>
internal abstract class MarkdownVisitor
{
    /// <summary>Visits a node and, by default, its descendants.</summary>
    /// <param name="node">The node.</param>
    public virtual void Visit(MarkdownNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Accept(this);
    }

    /// <summary>Visits the children of a node in order.</summary>
    /// <param name="node">The parent.</param>
    protected virtual void VisitChildren(MarkdownNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        IReadOnlyList<MarkdownNode> children = node.Children;
        for (int i = 0; i < children.Count; i++)
        {
            Visit(children[i]);
        }
    }

    /// <summary>Called by every <c>Visit</c> method that is not overridden; visits the children.</summary>
    /// <param name="node">The node.</param>
    protected virtual void DefaultVisit(MarkdownNode node)
    {
        VisitChildren(node);
    }

    /// <summary>Visits a document.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitDocument(DocumentNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a block quote.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitBlockQuote(BlockQuoteNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a list.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitList(ListNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a list item.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitListItem(ListItemNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a thematic break.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitThematicBreak(ThematicBreakNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits an ATX heading.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitAtxHeading(AtxHeadingNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a setext heading.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitSetextHeading(SetextHeadingNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits an indented code block.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitIndentedCodeBlock(IndentedCodeBlockNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a fenced code block.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitFencedCodeBlock(FencedCodeBlockNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a formula that stands alone.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitMathBlock(MathBlockNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits an HTML block.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitHtmlBlock(HtmlBlockNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a link reference definition.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitLinkReferenceDefinition(LinkReferenceDefinitionNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a paragraph.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitParagraph(ParagraphNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a table.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitTable(TableNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a table row.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitTableRow(TableRowNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a table cell.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitTableCell(TableCellNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits text.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitText(TextNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a code span.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitCodeSpan(CodeSpanNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a formula in text.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitMathSpan(MathSpanNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits emphasis.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitEmphasis(EmphasisNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits strong emphasis.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitStrong(StrongNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits strikethrough.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitStrikethrough(StrikethroughNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a link.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitLink(LinkNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits an image.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitImage(ImageNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits an autolink.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitAutolink(AutolinkNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits raw inline HTML.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitRawHtml(RawHtmlNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a soft break.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitSoftBreak(SoftBreakNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a hard break.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitHardBreak(HardBreakNode node)
    {
        DefaultVisit(node);
    }

    /// <summary>Visits a task-list marker.</summary>
    /// <param name="node">The node.</param>
    public virtual void VisitTaskListMarker(TaskListMarkerNode node)
    {
        DefaultVisit(node);
    }
}
