// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Import.Html;

/// <summary>The kinds of nodes in the tree that <see cref="HtmlTreeBuilder"/> builds.</summary>
internal enum HtmlNodeKind
{
    /// <summary>The document: the root, whose children are comments before and after the <c>html</c> element and that element.</summary>
    Document = 0,

    /// <summary>An element of the HTML namespace: <see cref="HtmlNode.Name"/>, <see cref="HtmlNode.Attributes"/> and <see cref="HtmlNode.Children"/>.</summary>
    Element = 1,

    /// <summary>A run of text: <see cref="HtmlNode.Text"/>. Adjacent text is merged, so two text nodes are never siblings.</summary>
    Text = 2,

    /// <summary>A comment: <see cref="HtmlNode.Text"/> holds its data. Comments are kept so that clipboard fragment markers can be found.</summary>
    Comment = 3,
}

/// <summary>
/// A node of the HTML document tree (spec 31 FR-IMP-346, section 6.12): the document, an element, a text run or a comment. Only HTML elements appear; foreign
/// content and the other skipped subtrees are not in the tree.
/// </summary>
/// <remarks>
/// The tree builder creates and links the nodes; after <see cref="HtmlTreeBuilder.Build"/> returns the tree does not change. The members that walk the tree
/// (<see cref="Descendants"/>, <see cref="TextContent"/>) iterate with an explicit stack, so a deep tree cannot exhaust the call stack.
/// </remarks>
internal sealed class HtmlNode
{
    private readonly List<HtmlNode>? _children;
    private string _text;
    private StringBuilder? _pendingText;

    private HtmlNode(HtmlNodeKind kind, string? name, HtmlAttribute[] attributes, string text, int level)
    {
        Kind = kind;
        Name = name;
        Attributes = attributes;
        _text = text;
        Level = level;
        if (kind is HtmlNodeKind.Document or HtmlNodeKind.Element)
        {
            _children = [];
        }
    }

    /// <summary>Gets the kind of the node.</summary>
    public HtmlNodeKind Kind { get; }

    /// <summary>Gets the local name of an element, ASCII-lowercased; <see langword="null"/> for the other kinds.</summary>
    public string? Name { get; }

    /// <summary>Gets the attributes of an element in source order (the first of duplicates wins); empty for the other kinds.</summary>
    public IReadOnlyList<HtmlAttribute> Attributes { get; private set; }

    /// <summary>Gets the parent node, or <see langword="null"/> for the document.</summary>
    public HtmlNode? Parent { get; private set; }

    /// <summary>Gets the child nodes in document order; empty for text and comments.</summary>
    public IReadOnlyList<HtmlNode> Children => _children ?? (IReadOnlyList<HtmlNode>)[];

    /// <summary>Gets the characters of a text node or the data of a comment; empty for the other kinds.</summary>
    public string Text
    {
        get
        {
            if (_pendingText is not null)
            {
                _text = _pendingText.ToString();
                _pendingText = null;
            }

            return _text;
        }
    }

    /// <summary>
    /// Gets the nesting level of an element as <see cref="HtmlImportLimits.MaxNestingDepth"/> counts it: 0 for the document, <c>html</c>, <c>head</c> and
    /// <c>body</c>, 1 for their children, and one more per element below; the level of the parent for text and comments.
    /// </summary>
    public int Level { get; }

    /// <summary>Gets a value indicating whether this is a <c>p</c> element that the tree builder created before a table to hold text found outside its cells.</summary>
    public bool IsFosterParagraph { get; private init; }

    /// <summary>Gets or sets a value indicating whether the element is on the tree builder's stack of open elements; used only while the tree is built.</summary>
    internal bool IsOpen { get; set; }

    /// <summary>Gets or sets what gave the element its <see cref="Path"/>.</summary>
    internal ElementPaths? PathOwner { get; set; }

    /// <summary>Gets or sets the number that <see cref="ElementPaths"/> gave the element.</summary>
    internal int Path { get; set; }

    /// <summary>Gets the first child, or <see langword="null"/> when there is none.</summary>
    public HtmlNode? FirstChild => _children is { Count: > 0 } children ? children[0] : null;

    /// <summary>Gets the last child, or <see langword="null"/> when there is none.</summary>
    public HtmlNode? LastChild => _children is { Count: > 0 } children ? children[^1] : null;

    /// <summary>Gets the concatenated text of all text nodes below this node in document order (comments are not text).</summary>
    public string TextContent
    {
        get
        {
            if (Kind == HtmlNodeKind.Text)
            {
                return Text;
            }

            var builder = new StringBuilder();
            foreach (HtmlNode node in Descendants())
            {
                if (node.Kind == HtmlNodeKind.Text)
                {
                    builder.Append(node.Text);
                }
            }

            return builder.ToString();
        }
    }

    /// <summary>Tells whether the node is an element with a name.</summary>
    /// <param name="name">The lowercase name.</param>
    /// <returns><see langword="true"/> for an element named <paramref name="name"/>.</returns>
    public bool IsElement(string name)
    {
        return Kind == HtmlNodeKind.Element && string.Equals(Name, name, StringComparison.Ordinal);
    }

    /// <summary>Gets the value of an attribute of an element.</summary>
    /// <param name="name">The lowercase name.</param>
    /// <returns>The value, or <see langword="null"/> when the element has no such attribute.</returns>
    public string? GetAttribute(string name)
    {
        foreach (HtmlAttribute attribute in Attributes)
        {
            if (string.Equals(attribute.Name, name, StringComparison.Ordinal))
            {
                return attribute.Value;
            }
        }

        return null;
    }

    /// <summary>Enumerates the nodes below this node in document order (pre-order), without this node, iteratively.</summary>
    /// <returns>The descendants.</returns>
    public IEnumerable<HtmlNode> Descendants()
    {
        if (_children is null || _children.Count == 0)
        {
            yield break;
        }

        var stack = new Stack<(HtmlNode Node, int Index)>();
        stack.Push((this, 0));
        while (stack.Count > 0)
        {
            (HtmlNode node, int index) = stack.Pop();
            List<HtmlNode> children = node._children!;
            if (index >= children.Count)
            {
                continue;
            }

            stack.Push((node, index + 1));
            HtmlNode child = children[index];
            yield return child;
            if (child._children is { Count: > 0 })
            {
                stack.Push((child, 0));
            }
        }
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Kind switch
        {
            HtmlNodeKind.Document => "#document",
            HtmlNodeKind.Element => "<" + Name + ">",
            HtmlNodeKind.Comment => "<!--" + Text + "-->",
            _ => Text,
        };
    }

    internal static HtmlNode CreateDocument()
    {
        return new HtmlNode(HtmlNodeKind.Document, null, [], string.Empty, 0);
    }

    internal static HtmlNode CreateElement(string name, HtmlAttribute[] attributes, int level, bool fosterParagraph = false)
    {
        return new HtmlNode(HtmlNodeKind.Element, name, attributes, string.Empty, level) { IsFosterParagraph = fosterParagraph };
    }

    internal static HtmlNode CreateComment(string data, int level)
    {
        return new HtmlNode(HtmlNodeKind.Comment, null, [], data, level);
    }

    // Appends a child, or inserts it before a child of this node.
    internal void Insert(HtmlNode child, HtmlNode? before)
    {
        List<HtmlNode> children = _children!;
        child.Parent = this;
        int index = before is null ? -1 : children.LastIndexOf(before);
        if (index < 0)
        {
            children.Add(child);
        }
        else
        {
            children.Insert(index, child);
        }
    }

    // "Insert a character": text goes into the text node just before the insertion point when there is one, else into a new text node.
    internal void InsertText(ReadOnlySpan<char> text, HtmlNode? before)
    {
        if (text.IsEmpty)
        {
            return;
        }

        List<HtmlNode> children = _children!;
        int index = before is null ? children.Count : children.LastIndexOf(before);
        if (index < 0)
        {
            index = children.Count;
        }

        if (index > 0 && children[index - 1] is { Kind: HtmlNodeKind.Text } previous)
        {
            previous.AppendText(text);
            return;
        }

        var node = new HtmlNode(HtmlNodeKind.Text, null, [], text.ToString(), Level) { Parent = this };
        children.Insert(index, node);
    }

    // Adds the attributes that the element does not have yet (a repeated <html> or <body> start tag), at most up to a total count.
    internal bool MergeAttributes(IReadOnlyList<HtmlAttribute> attributes, int maxCount)
    {
        if (attributes.Count == 0)
        {
            return true;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (HtmlAttribute attribute in Attributes)
        {
            names.Add(attribute.Name);
        }

        List<HtmlAttribute>? merged = null;
        bool dropped = false;
        foreach (HtmlAttribute attribute in attributes)
        {
            if (!names.Add(attribute.Name))
            {
                continue;
            }

            merged ??= [.. Attributes];
            if (merged.Count >= maxCount)
            {
                dropped = true;
                break;
            }

            merged.Add(attribute);
        }

        if (merged is not null)
        {
            Attributes = merged.ToArray();
        }

        return !dropped;
    }

    // Gets the child just before a child of this node, or null.
    internal HtmlNode? ChildBefore(HtmlNode child)
    {
        int index = _children is null ? -1 : _children.LastIndexOf(child);
        return index > 0 ? _children![index - 1] : null;
    }

    private void AppendText(ReadOnlySpan<char> text)
    {
        _pendingText ??= new StringBuilder(_text);
        _pendingText.Append(text);
    }
}
