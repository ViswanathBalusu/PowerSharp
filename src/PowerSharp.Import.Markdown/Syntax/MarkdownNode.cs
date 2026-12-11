// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Markdown.Syntax;

/// <summary>
/// The base of every node of the Markdown syntax tree.
/// </summary>
/// <remarks>
/// <para>
/// The tree follows CommonMark 0.31.2 and the GitHub Flavored Markdown extensions. A node belongs to at most one
/// parent; adding a node that already has a parent, or one that is an ancestor of the new parent, throws. Nodes
/// compare by reference. Properties are read-only except where the parsers fill a node while they read the source
/// (<see cref="Span"/>, the literal of text and code nodes, list tightness); those setters are internal.
/// </para>
/// <para>
/// The tree is a syntax tree, not a document model: it keeps what the source said (the fence length of a code
/// block, the kind of an autolink) and nothing is resolved except where a property says so.
/// </para>
/// </remarks>
internal abstract class MarkdownNode
{
    private List<MarkdownNode>? _children;

    private protected MarkdownNode(SourceSpan span)
    {
        Span = span;
    }

    /// <summary>Gets the source region of the node, or <see cref="SourceSpan.None"/> when it has none.</summary>
    public SourceSpan Span { get; internal set; }

    /// <summary>Gets the parent node, or <see langword="null"/> for a root.</summary>
    public MarkdownNode? Parent { get; private set; }

    /// <summary>Gets the child nodes in source order. Leaf nodes have none.</summary>
    public IReadOnlyList<MarkdownNode> Children => _children ?? (IReadOnlyList<MarkdownNode>)Array.Empty<MarkdownNode>();

    /// <summary>Calls the method of <paramref name="visitor"/> that belongs to the concrete type of the node.</summary>
    /// <param name="visitor">The visitor.</param>
    public abstract void Accept(MarkdownVisitor visitor);

    /// <summary>Enumerates the node and all its descendants in document order (parents before children).</summary>
    /// <returns>The nodes. The enumeration does not recurse, so deep trees are safe.</returns>
    public IEnumerable<MarkdownNode> DescendantsAndSelf()
    {
        var pending = new Stack<MarkdownNode>();
        pending.Push(this);
        while (pending.Count > 0)
        {
            MarkdownNode node = pending.Pop();
            yield return node;
            IReadOnlyList<MarkdownNode> children = node.Children;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                pending.Push(children[i]);
            }
        }
    }

    /// <summary>Enumerates all descendants in document order, not the node itself.</summary>
    /// <returns>The nodes.</returns>
    public IEnumerable<MarkdownNode> Descendants()
    {
        bool first = true;
        foreach (MarkdownNode node in DescendantsAndSelf())
        {
            if (first)
            {
                first = false;
                continue;
            }

            yield return node;
        }
    }

    private protected void AppendChild(MarkdownNode child)
    {
        InsertChild(_children?.Count ?? 0, child);
    }

    private protected void InsertChild(int index, MarkdownNode child)
    {
        ArgumentNullException.ThrowIfNull(child);
        int count = _children?.Count ?? 0;
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, count);
        if (child.Parent is not null)
        {
            throw new InvalidOperationException("The node already has a parent; remove it from there first.");
        }

        // A node without a parent can be an ancestor of this node only if it is the root of this node's tree, and then it
        // has children. So a node without children needs no walk up the ancestors, which keeps building a deep tree from
        // the top down (the block parser does) linear instead of quadratic in the depth.
        if (ReferenceEquals(child, this) || (child._children is { Count: > 0 } && HasAncestor(child)))
        {
            throw new InvalidOperationException("A node cannot become a child of itself or of one of its descendants.");
        }

        _children ??= [];
        _children.Insert(index, child);
        child.Parent = this;
    }

    private bool HasAncestor(MarkdownNode candidate)
    {
        for (MarkdownNode? ancestor = Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ReferenceEquals(ancestor, candidate))
            {
                return true;
            }
        }

        return false;
    }

    private protected bool RemoveChild(MarkdownNode child)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (_children is null || !ReferenceEquals(child.Parent, this))
        {
            return false;
        }

        // The parsers remove the last child (a paragraph that became a heading or a definition); search from the end.
        int index = _children.LastIndexOf(child);
        if (index < 0)
        {
            return false;
        }

        _children.RemoveAt(index);
        child.Parent = null;
        return true;
    }

    private protected void ClearChildren()
    {
        if (_children is null)
        {
            return;
        }

        foreach (MarkdownNode child in _children)
        {
            child.Parent = null;
        }

        _children.Clear();
    }
}

/// <summary>The base of the block nodes: containers and leaves that make up the structure of a document.</summary>
internal abstract class BlockNode : MarkdownNode
{
    private protected BlockNode(SourceSpan span)
        : base(span)
    {
    }
}

/// <summary>The base of the inline nodes: the content of paragraphs, headings and table cells.</summary>
internal abstract class InlineNode : MarkdownNode
{
    private protected InlineNode(SourceSpan span)
        : base(span)
    {
    }
}

/// <summary>A block whose children are blocks (document, block quote, list item).</summary>
internal abstract class ContainerBlockNode : BlockNode
{
    private protected ContainerBlockNode(SourceSpan span)
        : base(span)
    {
    }

    /// <summary>Adds a block after the last child.</summary>
    /// <param name="block">The block, which must not have a parent.</param>
    public void Append(BlockNode block)
    {
        AppendChild(block);
    }

    /// <summary>Inserts a block at a position.</summary>
    /// <param name="index">The index in <see cref="MarkdownNode.Children"/>.</param>
    /// <param name="block">The block, which must not have a parent.</param>
    public void Insert(int index, BlockNode block)
    {
        InsertChild(index, block);
    }

    /// <summary>Removes a child block.</summary>
    /// <param name="block">The block.</param>
    /// <returns><see langword="true"/> when it was a child of this node.</returns>
    public bool Remove(BlockNode block)
    {
        return RemoveChild(block);
    }
}

/// <summary>A block whose children are inline nodes (paragraph, heading, table cell).</summary>
internal abstract class InlineContentBlockNode : BlockNode
{
    private protected InlineContentBlockNode(SourceSpan span)
        : base(span)
    {
    }

    /// <summary>
    /// Gets the inline source text that the block parser left for the inline phase, or <see langword="null"/> for a
    /// node that was not read from a source. Children that already exist when the inline phase starts (the task-list
    /// marker of a list item) are not part of this text and stay in front of the inlines parsed from it.
    /// </summary>
    public RawInlineContent? RawContent { get; internal set; }

    /// <summary>Adds an inline node after the last child.</summary>
    /// <param name="inline">The inline node, which must not have a parent.</param>
    public void Append(InlineNode inline)
    {
        AppendChild(inline);
    }

    /// <summary>Inserts an inline node at a position.</summary>
    /// <param name="index">The index in <see cref="MarkdownNode.Children"/>.</param>
    /// <param name="inline">The inline node, which must not have a parent.</param>
    public void Insert(int index, InlineNode inline)
    {
        InsertChild(index, inline);
    }

    /// <summary>Removes a child inline node.</summary>
    /// <param name="inline">The inline node.</param>
    /// <returns><see langword="true"/> when it was a child of this node.</returns>
    public bool Remove(InlineNode inline)
    {
        return RemoveChild(inline);
    }

    /// <summary>Removes all children.</summary>
    public void Clear()
    {
        ClearChildren();
    }
}

/// <summary>An inline whose children are inline nodes (emphasis, strong emphasis, strikethrough, link, image).</summary>
internal abstract class InlineContainerNode : InlineNode
{
    private protected InlineContainerNode(SourceSpan span)
        : base(span)
    {
    }

    /// <summary>Adds an inline node after the last child.</summary>
    /// <param name="inline">The inline node, which must not have a parent.</param>
    public void Append(InlineNode inline)
    {
        AppendChild(inline);
    }

    /// <summary>Inserts an inline node at a position.</summary>
    /// <param name="index">The index in <see cref="MarkdownNode.Children"/>.</param>
    /// <param name="inline">The inline node, which must not have a parent.</param>
    public void Insert(int index, InlineNode inline)
    {
        InsertChild(index, inline);
    }

    /// <summary>Removes a child inline node.</summary>
    /// <param name="inline">The inline node.</param>
    /// <returns><see langword="true"/> when it was a child of this node.</returns>
    public bool Remove(InlineNode inline)
    {
        return RemoveChild(inline);
    }

    /// <summary>Removes all children.</summary>
    public void Clear()
    {
        ClearChildren();
    }
}
