// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace PowerSharp.Imaging.Svg;

/// <summary>A node of the SVG element tree: an <see cref="SvgElement"/> or a run of character data (<see cref="SvgText"/>).</summary>
internal abstract class SvgNode
{
    /// <summary>Initializes a node.</summary>
    /// <param name="parent">The element that contains the node, or <see langword="null"/> for the root element.</param>
    private protected SvgNode(SvgElement? parent)
    {
        Parent = parent;
    }

    /// <summary>Gets the element that contains the node; <see langword="null"/> for the root element.</summary>
    internal SvgElement? Parent { get; }
}

/// <summary>A run of character data in an element, in document order between its child elements (entities expanded, CDATA merged).</summary>
internal sealed class SvgText : SvgNode
{
    /// <summary>Initializes a text node.</summary>
    /// <param name="parent">The element that contains the text.</param>
    /// <param name="data">The characters.</param>
    internal SvgText(SvgElement parent, string data)
        : base(parent)
    {
        Data = data;
    }

    /// <summary>Gets the characters as the document has them; <c>xml:space</c> handling is the business of text layout.</summary>
    internal string Data { get; }
}

/// <summary>An attribute that the loader kept: the local name (<c>xml:space</c>, <c>xml:lang</c> and <c>xml:base</c> with their prefix) and the value.</summary>
/// <param name="Name">The name; <c>href</c> for both <c>href</c> and <c>xlink:href</c> (FR-IMG-525).</param>
/// <param name="Value">The value after XML attribute-value normalization, with entities expanded.</param>
internal readonly record struct SvgAttribute(string Name, string Value);

/// <summary>
/// An element of the SVG tree (FR-IMG-501): recognized by its local name in the SVG namespace, with the attributes that the loader keeps
/// (no event attributes, no foreign-namespace attributes) and its child nodes in document order.
/// </summary>
/// <remarks>
/// The loader builds the tree once and does not change it afterwards, so a tree is safe to read from several threads. The tree holds
/// no resolved references: <c>href</c>, <c>clip-path</c> and the like are strings that later stages resolve through
/// <see cref="SvgDocument.GetElementById"/>.
/// </remarks>
internal sealed class SvgElement : SvgNode
{
    private readonly SvgAttribute[] _attributes;
    private List<SvgNode>? _nodes;

    /// <summary>Initializes an element.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="attributes">The kept attributes; the element keeps the array.</param>
    /// <param name="parent">The parent element, or <see langword="null"/> for the root.</param>
    /// <param name="inTextContent">Whether the element is a <c>text</c> element or inside one.</param>
    internal SvgElement(string name, SvgAttribute[] attributes, SvgElement? parent, bool inTextContent)
        : base(parent)
    {
        Name = name;
        _attributes = attributes;
        Depth = parent is null ? 1 : parent.Depth + 1;
        IsInTextContent = inTextContent;
    }

    /// <summary>Gets the local name in the SVG namespace, for example <c>rect</c>.</summary>
    internal string Name { get; }

    /// <summary>Gets the nesting level: 1 for the root element, 2 for its children, and so on.</summary>
    internal int Depth { get; }

    /// <summary>Gets a value that tells whether the element is a <c>text</c> element or lies inside one, where whitespace-only text is kept.</summary>
    internal bool IsInTextContent { get; }

    /// <summary>Gets the kept attributes in document order.</summary>
    internal ReadOnlySpan<SvgAttribute> Attributes => _attributes;

    /// <summary>Gets the value of the <c>id</c> attribute, or <see langword="null"/> when the element has none.</summary>
    internal string? Id => GetAttribute(SvgNames.Id);

    /// <summary>Gets the child nodes (elements and text) in document order.</summary>
    internal IReadOnlyList<SvgNode> Nodes => _nodes ?? (IReadOnlyList<SvgNode>)[];

    /// <summary>Gets the child elements in document order.</summary>
    internal IEnumerable<SvgElement> ChildElements
    {
        get
        {
            if (_nodes is null)
            {
                yield break;
            }

            foreach (SvgNode node in _nodes)
            {
                if (node is SvgElement element)
                {
                    yield return element;
                }
            }
        }
    }

    /// <summary>Gets the characters of the direct text children, joined; empty when the element has none (the content of <c>style</c>, <c>title</c> and <c>desc</c>).</summary>
    internal string TextContent
    {
        get
        {
            if (_nodes is null)
            {
                return string.Empty;
            }

            var builder = new StringBuilder();
            foreach (SvgNode node in _nodes)
            {
                if (node is SvgText text)
                {
                    builder.Append(text.Data);
                }
            }

            return builder.ToString();
        }
    }

    /// <summary>Gets the value of an attribute.</summary>
    /// <param name="name">The name as stored: the local name, <c>href</c> for <c>xlink:href</c> too, or <c>xml:space</c>.</param>
    /// <returns>The value, or <see langword="null"/> when the element does not have the attribute.</returns>
    internal string? GetAttribute(string name)
    {
        return TryGetAttribute(name, out string? value) ? value : null;
    }

    /// <summary>Gets the value of an attribute.</summary>
    /// <param name="name">The name as stored: the local name, <c>href</c> for <c>xlink:href</c> too, or <c>xml:space</c>.</param>
    /// <param name="value">The value when the element has the attribute.</param>
    /// <returns><see langword="true"/> when the element has the attribute.</returns>
    internal bool TryGetAttribute(string name, [NotNullWhen(true)] out string? value)
    {
        foreach (SvgAttribute attribute in _attributes)
        {
            if (string.Equals(attribute.Name, name, StringComparison.Ordinal))
            {
                value = attribute.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    /// <summary>Appends a child node; only the loader calls it, while it builds the tree.</summary>
    /// <param name="node">The node, whose <see cref="SvgNode.Parent"/> is this element.</param>
    internal void Append(SvgNode node)
    {
        (_nodes ??= []).Add(node);
    }
}
