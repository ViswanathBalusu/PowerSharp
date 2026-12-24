// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Charts;

/// <summary>An element of a chart document. Titles have their text with its formatting; the table of the data is not in this tree.</summary>
internal sealed class OdfChartNode
{
    private readonly Dictionary<(OdfNamespace, string), string> _attributes = [];
    private readonly List<OdfChartNode> _children = [];

    private OdfChartNode(XmlReader reader, OdfPartContext part)
    {
        Part = part;
        Namespace = OdfNamespaces.Identify(reader.NamespaceURI);
        LocalName = reader.LocalName;
        Location = part.Locate(reader);
        while (reader.MoveToNextAttribute())
        {
            OdfNamespace ns = OdfNamespaces.Identify(reader.NamespaceURI);
            if (ns != OdfNamespace.Unknown)
            {
                _ = _attributes.TryAdd((ns, reader.LocalName), reader.Value);
            }
        }

        _ = reader.MoveToElement();
    }

    public OdfPartContext Part { get; }

    public OdfNamespace Namespace { get; }

    public string LocalName { get; }

    public DiagnosticLocation? Location { get; }

    public IReadOnlyList<OdfChartNode> Children => _children;

    /// <summary>Gets the text of a title or a label, or <see langword="null"/>.</summary>
    public TextBody? Text { get; private set; }

    /// <summary>Gets the table of the chart, or <see langword="null"/>.</summary>
    public LocalTable? Table { get; private set; }

    /// <summary>Reads an element.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="part">The part.</param>
    /// <returns>The element with its children.</returns>
    public static OdfChartNode Read(XmlReader reader, OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(part);
        part.Scope.Cancellation.ThrowIfCancellationRequested();
        var node = new OdfChartNode(reader, part);
        if (node.Is("title") || node.Is("subtitle") || node.Is("footer") || node.Is("data-label"))
        {
            OdfTextBodyBuilder text = part.BeginCellText(node.FindLayers());
            bool hasText = false;
            OdfXmlWalk.ReadChildren(reader, child =>
            {
                if (text.TryReadChild(child))
                {
                    hasText = true;
                }
                else
                {
                    child.Skip();
                }
            });
            node.Text = hasText ? text.Complete() : null;
            return node;
        }

        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (OdfNamespaces.IsElement(child, OdfNamespace.Table, "table") && node.Is("chart"))
            {
                node.Table = LocalTableReader.Read(child, part);
            }
            else
            {
                node._children.Add(Read(child, part));
            }
        });
        return node;
    }

    /// <summary>Tells whether this is an element of the chart namespace.</summary>
    /// <param name="localName">The local name.</param>
    /// <returns>The answer.</returns>
    public bool Is(string localName)
    {
        return Namespace == OdfNamespace.Chart && LocalName == localName;
    }

    public string? Get(OdfNamespace ns, string localName)
    {
        return _attributes.TryGetValue((ns, localName), out string? value) ? value.Trim() : null;
    }

    /// <summary>Gets an attribute of the chart namespace.</summary>
    /// <param name="localName">The local name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public string? Get(string localName)
    {
        return Get(OdfNamespace.Chart, localName);
    }

    public Length? GetLength(OdfNamespace ns, string localName)
    {
        return OdfLength.TryRead(Get(ns, localName), Part.Scope, (OdfNamespaces.PrefixOf(ns) ?? "?") + ":" + localName, Location, out Length value) && value.IsCoordinate ? value : null;
    }

    public OdfChartNode? Find(string localName)
    {
        return _children.FirstOrDefault(child => child.Is(localName));
    }

    public IEnumerable<OdfChartNode> FindAll(string localName)
    {
        return _children.Where(child => child.Is(localName));
    }

    /// <summary>Takes the text, which can go to one owner only.</summary>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public TextBody? TakeText()
    {
        TextBody? text = Text;
        Text = null;
        return text;
    }

    /// <summary>Gets the style that the element names.</summary>
    /// <returns>The style; one without any property when there is none.</returns>
    public OdfChartStyle GetStyle()
    {
        return new OdfChartStyle(Part, FindStyle(), FindLayers(), Location);
    }

    private OdfStyle? FindStyle()
    {
        return Part.Document.Resolver.TryFindReferenced(OdfStyleFamily.Chart, Get("style-name"), Part.Source, Location, out OdfStyle style) ? style : null;
    }

    private OdfStyleLayers FindLayers()
    {
        return OdfStyleLayers.Create(Part.Document.Resolver, Part.Document.Index).WithChain(FindStyle()).WithDefault("chart");
    }
}
