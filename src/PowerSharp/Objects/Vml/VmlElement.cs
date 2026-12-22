// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx.Vml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Objects.Vml;

/// <summary>
/// A VML element and its content, read from an untrusted drawing part. The tree is built without recursion and holds at most <see cref="MaxNodes"/> nodes at a depth of at most <see cref="MaxDepth"/>.
/// </summary>
internal sealed class VmlElement
{
    /// <summary>The most elements and texts of one diagram.</summary>
    internal const int MaxNodes = 20_000;

    /// <summary>The deepest nesting of one diagram.</summary>
    internal const int MaxDepth = 32;

    private const string VmlNamespace = "urn:schemas-microsoft-com:vml";

    private VmlElement(string name, bool isOffice)
    {
        Name = name;
        IsOffice = isOffice;
    }

    /// <summary>Gets the local name in lower case, or an empty string for text.</summary>
    public string Name { get; }

    /// <summary>Gets whether the element is of the Office extensions.</summary>
    public bool IsOffice { get; }

    /// <summary>Gets the text of a text node.</summary>
    public string Text { get; private init; } = string.Empty;

    /// <summary>Gets the attributes without namespace by name, and those of the Office extensions as <c>o:name</c>.</summary>
    public Dictionary<string, string> Attributes { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the children in order.</summary>
    public List<VmlElement> Children { get; } = [];

    /// <summary>Gets an attribute.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public string? Get(string name)
    {
        return Attributes.GetValueOrDefault(name);
    }

    /// <summary>Reads the shape with an identifier, and the shape types that the part defines before or behind it.</summary>
    /// <param name="scope">The operation, whose limits apply to the XML.</param>
    /// <param name="partName">The part that diagnostics name.</param>
    /// <param name="content">The bytes of the part.</param>
    /// <param name="shapeId">The identifier (<c>id</c> or <c>o:spid</c>).</param>
    /// <returns>The shape and the <c>o:spt</c> of each shape type by identifier, or <see langword="null"/> when the part has no such shape, is not well-formed, or is over a limit.</returns>
    public static (VmlElement Shape, Dictionary<string, string> ShapeTypes)? Find(OperationScope scope, string partName, byte[] content, string shapeId)
    {
        ArgumentNullException.ThrowIfNull(content);
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        VmlElement? shape = null;
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, partName);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != VmlNamespace)
                {
                    continue;
                }

                if (reader.LocalName == "shapetype" && reader.GetAttribute("id") is { } typeId && reader.GetAttribute("spt", VmlValues.OfficeNamespace) is { } spt)
                {
                    types[typeId] = spt;
                }
                else if (shape is null && (reader.GetAttribute("id") == shapeId || reader.GetAttribute("spid", VmlValues.OfficeNamespace) == shapeId))
                {
                    if (ReadTree(reader, types) is not { } tree)
                    {
                        return null;
                    }

                    shape = tree;
                }
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return shape is null ? null : (shape, types);
    }

    // The reader is on the start tag, and ends on the end of the element.
    private static VmlElement? ReadTree(XmlReader reader, Dictionary<string, string> shapeTypes)
    {
        VmlElement root = Create(reader);
        if (reader.IsEmptyElement)
        {
            return root;
        }

        var open = new Stack<VmlElement>();
        open.Push(root);
        int count = 1;
        while (open.Count > 0 && reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    bool isEmpty = reader.IsEmptyElement;
                    VmlElement child = Create(reader);
                    open.Peek().Children.Add(child);
                    if (child is { Name: "shapetype", IsOffice: false } && child.Get("id") is { } typeId && child.Get("o:spt") is { } shapeType)
                    {
                        shapeTypes[typeId] = shapeType;
                    }

                    if (!isEmpty)
                    {
                        open.Push(child);
                    }

                    break;
                case XmlNodeType.EndElement:
                    _ = open.Pop();
                    continue;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace:
                    open.Peek().Children.Add(new VmlElement(string.Empty, false) { Text = reader.Value });
                    break;
                default:
                    continue;
            }

            if (++count > MaxNodes || open.Count > MaxDepth)
            {
                return null;
            }
        }

        return root;
    }

    private static VmlElement Create(XmlReader reader)
    {
        var element = new VmlElement(reader.LocalName.ToLowerInvariant(), reader.NamespaceURI == VmlValues.OfficeNamespace);
        while (reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI.Length == 0)
            {
                element.Attributes[reader.LocalName] = reader.Value;
            }
            else if (reader.NamespaceURI == VmlValues.OfficeNamespace)
            {
                element.Attributes["o:" + reader.LocalName] = reader.Value;
            }
        }

        _ = reader.MoveToElement();
        return element;
    }
}
