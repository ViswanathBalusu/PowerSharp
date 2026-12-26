// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;

namespace PowerSharp.Import.Html;

/// <summary>A parsed document with everything that its conversion needs: the styles, the addresses, the limits and the diagnostics.</summary>
internal sealed class HtmlConversion
{
    private readonly ClipboardFragment _fragment;
    private readonly HashSet<HtmlNode> _around;
    private readonly HashSet<string> _properties;
    private readonly HashSet<string> _elements;
    private readonly Dictionary<FormatKey, InlineFormat> _formats = [];
    private readonly ImportLimit _maxParagraphs;
    private StyleMapper? _shapeMapper;

    /// <summary>Initializes the conversion of a document.</summary>
    /// <param name="fragment">The document and the part of it that is imported.</param>
    /// <param name="options">The options.</param>
    /// <param name="baseFontSizePoints">The font size that relative sizes start from.</param>
    /// <param name="guard">The guard of the limits.</param>
    /// <param name="diagnostics">The diagnostics of the import.</param>
    internal HtmlConversion(ClipboardFragment fragment, HtmlImportOptions options, double baseFontSizePoints, LimitGuard guard, ImportDiagnosticAggregator diagnostics)
    {
        _fragment = fragment;
        _around = new HashSet<HtmlNode>(ReferenceEqualityComparer.Instance);
        for (HtmlNode? node = fragment.IsPartial && fragment.Nodes.Count > 0 ? fragment.Nodes[0].Parent : null; node is not null; node = node.Parent)
        {
            _ = _around.Add(node);
        }

        _properties = new HashSet<string>(StringComparer.Ordinal);
        _elements = new HashSet<string>(StringComparer.Ordinal);
        Options = options;
        _maxParagraphs = options.Limits[HtmlLimitKind.MaxParagraphs];
        Guard = guard;
        Diagnostics = diagnostics;
        Cascade = Cascade.Create(
            fragment.Document.Root,
            options.Limits,
            guard,
            diagnostics,
            new CascadeOptions { BaseFontSizePoints = baseFontSizePoints, ApplyStyleElements = options.ApplyStyleElements });
        Links = new LinkMapper(LinkMapper.FindBase(options.BaseUri, fragment.Document, fragment.SourceUrl), options.AllowedUrlSchemes, diagnostics);
    }

    // The same document with another base size, without its pictures: a cell or a caption has the text of an image.
    private HtmlConversion(HtmlConversion other, double baseFontSizePoints)
    {
        _fragment = other._fragment;
        _around = other._around;
        _properties = other._properties;
        _elements = other._elements;
        Options = other.Options;
        _maxParagraphs = other._maxParagraphs;
        Guard = other.Guard;
        Diagnostics = other.Diagnostics;
        Cascade = other.Cascade.WithBaseSize(baseFontSizePoints);
        Links = other.Links;
        TablesAsShapes = other.TablesAsShapes;
    }

    /// <summary>Gets the document.</summary>
    internal HtmlDocument Document => _fragment.Document;

    /// <summary>Gets the options of the content.</summary>
    internal HtmlImportOptions Options { get; }

    /// <summary>Gets the styles of the document.</summary>
    internal Cascade Cascade { get; }

    /// <summary>Gets the addresses of the document.</summary>
    internal LinkMapper Links { get; }

    /// <summary>Gets the guard of the limits.</summary>
    internal LimitGuard Guard { get; }

    /// <summary>Gets the diagnostics of the import.</summary>
    internal ImportDiagnosticAggregator Diagnostics { get; }

    /// <summary>Gets the images of the document, or <see langword="null"/> when none become pictures.</summary>
    internal ResourceLoader? Resources { get; set; }

    /// <summary>Gets a value indicating whether tables become shapes.</summary>
    internal bool TablesAsShapes { get; init; }

    /// <summary>Gets a value indicating whether images become pictures.</summary>
    internal bool UsesPictures => Resources is not null;

    /// <summary>Gets a conversion of the same document for text of another size, such as that of tables and text boxes.</summary>
    /// <param name="baseFontSizePoints">The font size that relative sizes start from.</param>
    /// <returns>The conversion.</returns>
    internal HtmlConversion WithBaseSize(double baseFontSizePoints)
    {
        return new HtmlConversion(this, baseFontSizePoints);
    }

    /// <summary>Gets the formatting of an element, derived from those of all elements around it.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The formatting.</returns>
    internal InlineFormat FormatOf(HtmlNode element)
    {
        var path = new Stack<HtmlNode>();
        for (HtmlNode? node = element; node is { Kind: HtmlNodeKind.Element }; node = node.Parent)
        {
            path.Push(node);
        }

        var format = new InlineFormat(Cascade.InitialStyle);
        foreach (HtmlNode node in path)
        {
            format = Derive(format, node, Cascade.Compute(node, format.Style), isInline: false);
        }

        return format;
    }

    /// <summary>Gets the formatting of an element below one with a known formatting. Elements with the same style in the same place share it.</summary>
    /// <param name="parent">The formatting of the element around it.</param>
    /// <param name="element">The element.</param>
    /// <param name="style">Its style.</param>
    /// <param name="isInline">Whether it is a part of a line.</param>
    /// <returns>The formatting.</returns>
    internal InlineFormat Derive(InlineFormat parent, HtmlNode element, ComputedStyle style, bool isInline)
    {
        // Without a style of its own it is mostly that of the parent. The other two depend on more than the style.
        if (ReferenceEquals(style, parent.Style) || element.Name is "sub" or "sup" or "bdo" || element.GetAttribute("lang") is not null || element.GetAttribute("xml:lang") is not null)
        {
            return parent.Derive(element, style, isInline);
        }

        var key = new FormatKey(parent, style, isInline);
        if (!_formats.TryGetValue(key, out InlineFormat? known))
        {
            known = parent.Derive(element, style, isInline);
            _formats.Add(key, known);
        }

        return known;
    }

    /// <summary>Gets what makes the text of table cells and of text boxes, whose surroundings are neither bold nor italic.</summary>
    /// <returns>The mapper.</returns>
    internal StyleMapper GetShapeMapper()
    {
        return _shapeMapper ??= new StyleMapper(this);
    }

    /// <summary>Tells whether a node belongs to what is imported, or is an element around it, whose styles it inherits.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when it does, wholly or in part.</returns>
    internal bool Contains(HtmlNode node)
    {
        return !_fragment.IsPartial || _fragment.Contains(node) || _around.Contains(node);
    }

    /// <summary>Counts one paragraph, picture or table against <see cref="HtmlImportLimits.MaxParagraphs"/>.</summary>
    internal void CountParagraph()
    {
        _ = Guard.Charge(_maxParagraphs, 1);
    }

    /// <summary>Reports a property or an attribute that is ignored, once per name (PS3131).</summary>
    /// <param name="name">The name.</param>
    internal void ReportCss(string name)
    {
        if (_properties.Add(name))
        {
            Diagnostics.Report(DiagnosticDescriptors.HtmlCssIgnored, [new KeyValuePair<string, string>("property", name)]);
        }
    }

    /// <summary>Reports an element whose meaning is lost, once per name (PS3130).</summary>
    /// <param name="name">The name.</param>
    internal void ReportElement(string name)
    {
        if (_elements.Add(name))
        {
            Diagnostics.Report(DiagnosticDescriptors.HtmlElementIgnored, [new KeyValuePair<string, string>("element", name)]);
        }
    }

    // By reference: formats and styles are shared, not equal.
    private readonly struct FormatKey(InlineFormat parent, ComputedStyle style, bool isInline) : IEquatable<FormatKey>
    {
        private readonly InlineFormat _parent = parent;
        private readonly ComputedStyle _style = style;
        private readonly bool _isInline = isInline;

        public bool Equals(FormatKey other)
        {
            return ReferenceEquals(_parent, other._parent) && ReferenceEquals(_style, other._style) && _isInline == other._isInline;
        }

        public override bool Equals(object? obj)
        {
            return obj is FormatKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(RuntimeHelpers.GetHashCode(_parent), RuntimeHelpers.GetHashCode(_style), _isInline);
        }
    }
}
