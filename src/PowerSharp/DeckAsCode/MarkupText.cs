// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using LinqLoadOptions = System.Xml.Linq.LoadOptions;

namespace PowerSharp.DeckAsCode;

/// <summary>
/// Writes parts of an XML document as text without the namespace declarations that a file has once for all of them, reads them again, and tells whether two elements say the same.
/// </summary>
internal static class MarkupText
{
    private const int MaxDepth = 256;

    private static readonly XmlReaderSettings s_settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = false };

    /// <summary>Loads a part.</summary>
    public static XElement Load(Stream stream)
    {
        using var reader = XmlReader.Create(stream, s_settings);
        return XElement.Load(reader, LinqLoadOptions.PreserveWhitespace);
    }

    /// <summary>Reads a document. What walks the elements does so by calling itself, so the depth is limited here.</summary>
    /// <exception cref="XmlException">The text is no document, has a document type or is nested too deeply.</exception>
    public static XElement Parse(string text)
    {
        return Parse(text, out _);
    }

    /// <summary>
    /// Writes the text of a part in one way: the same content gives the same text, whether a save wrote its elements or copied them with the declarations and spaces that they had (spec 40 FR-ENH-022).
    /// </summary>
    /// <param name="text">The text of the part.</param>
    /// <returns>The text; <paramref name="text"/> itself when it has something outside of its root element, is nested deeper than markup of a deck, or is no XML.</returns>
    public static string Normalize(string text)
    {
        try
        {
            XElement root = Parse(text.TrimStart('\uFEFF'), out bool isAlone);
            return isAlone ? "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n" + Write(root, new Dictionary<string, string>(StringComparer.Ordinal)) : text;
        }
        catch (XmlException)
        {
            return text;
        }
    }

    /// <summary>Gets the prefixes of a document: those of its root, then those inside of it that are not taken.</summary>
    public static SortedDictionary<string, string> Namespaces(XElement root)
    {
        var scope = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (XElement element in root.DescendantsAndSelf())
        {
            foreach (XAttribute declaration in element.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration))
            {
                string prefix = PrefixOf(declaration);
                if (prefix.Length > 0 || element == root)
                {
                    _ = scope.TryAdd(prefix, declaration.Value);
                }
            }
        }

        return scope;
    }

    /// <summary>Writes an element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="scope">The prefixes that the file declares.</param>
    public static string Write(XElement element, IDictionary<string, string> scope)
    {
        var text = new StringBuilder();
        Write(text, element, new Dictionary<string, string>(scope, StringComparer.Ordinal));
        return text.ToString();
    }

    /// <summary>Reads an element.</summary>
    /// <exception cref="XmlException">The text is not one element.</exception>
    public static XElement Read(string markup, IDictionary<string, string> scope)
    {
        var text = new StringBuilder("<scope");
        foreach ((string prefix, string value) in scope)
        {
            _ = text.Append(prefix.Length == 0 ? " xmlns" : " xmlns:" + XmlConvert.VerifyNCName(prefix)).Append("=\"").Append(SecurityElement.Escape(value)).Append('"');
        }

        _ = text.Append('>').Append(markup).Append("</scope>");
        XElement root = Parse(text.ToString());
        XElement[] elements = [.. root.Elements()];
        if (elements.Length != 1 || root.Nodes().Any(static node => node is XText { Value: var value } && !string.IsNullOrWhiteSpace(value)))
        {
            throw new XmlException("The markup must be exactly one element.");
        }

        elements[0].Remove();
        return elements[0];
    }

    /// <summary>Checks an element whose texts come from a document: JSON has characters that XML does not have.</summary>
    /// <returns>The element.</returns>
    /// <exception cref="XmlException">A text or an attribute has such a character.</exception>
    public static XElement Verify(XElement element)
    {
        foreach (XElement inside in element.DescendantsAndSelf())
        {
            foreach (XAttribute attribute in inside.Attributes())
            {
                _ = XmlConvert.VerifyXmlChars(attribute.Value);
            }

            foreach (XText text in inside.Nodes().OfType<XText>())
            {
                _ = XmlConvert.VerifyXmlChars(text.Value);
            }
        }

        return element;
    }

    /// <summary>Writes what an element says, whatever its prefixes and the order of its attributes are.</summary>
    public static string Canonical(XElement element)
    {
        var text = new StringBuilder();
        Canonical(text, element);
        return text.ToString();
    }

    private static XElement Parse(string text, out bool isAlone)
    {
        isAlone = true;
        using (var reader = XmlReader.Create(new StringReader(text), s_settings))
        {
            while (reader.Read())
            {
                if (reader.Depth > MaxDepth)
                {
                    throw new XmlException("The markup is nested deeper than " + MaxDepth.ToString(CultureInfo.InvariantCulture) + " elements.");
                }

                isAlone &= reader.Depth > 0 || reader.NodeType is not (XmlNodeType.Comment or XmlNodeType.ProcessingInstruction);
            }
        }

        using var second = XmlReader.Create(new StringReader(text), s_settings);
        return XElement.Load(second, LinqLoadOptions.PreserveWhitespace);
    }

    private static void Canonical(StringBuilder text, XElement element)
    {
        _ = text.Append('<').Append(element.Name);
        foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).OrderBy(static attribute => attribute.Name.ToString(), StringComparer.Ordinal))
        {
            _ = text.Append(' ').Append(attribute.Name).Append("=\"");
            Escape(text, attribute.Value, isAttribute: true);
            _ = text.Append('"');
        }

        _ = text.Append('>');
        bool hasElements = element.HasElements;
        foreach (XNode node in element.Nodes())
        {
            switch (node)
            {
                case XElement child:
                    Canonical(text, child);
                    break;
                case XText { Value: var value } when !hasElements || !string.IsNullOrWhiteSpace(value):
                    Escape(text, value, isAttribute: false);
                    break;
                case XText:
                    break;
                default:
                    _ = text.Append(node);
                    break;
            }
        }

        _ = text.Append("</>");
    }

    private static void Write(StringBuilder text, XElement element, Dictionary<string, string> scope)
    {
        Dictionary<string, string> inner = scope;
        var declared = new StringBuilder();
        foreach (XAttribute declaration in element.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration))
        {
            string prefix = PrefixOf(declaration);
            if (!inner.TryGetValue(prefix, out string? known) ? declaration.Value.Length > 0 : known != declaration.Value)
            {
                Declare(prefix, declaration.Value);
            }
        }

        string name = NameOf(element.Name, isAttribute: false);
        var attributes = new StringBuilder();
        foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
        {
            _ = attributes.Append(' ').Append(NameOf(attribute.Name, isAttribute: true)).Append("=\"");
            Escape(attributes, attribute.Value, isAttribute: true);
            _ = attributes.Append('"');
        }

        _ = text.Append('<').Append(name).Append(declared).Append(attributes);
        if (element.IsEmpty)
        {
            _ = text.Append("/>");
            return;
        }

        _ = text.Append('>');
        foreach (XNode node in element.Nodes())
        {
            switch (node)
            {
                case XElement child:
                    Write(text, child, inner);
                    break;
                case XText content:
                    Escape(text, content.Value, isAttribute: false);
                    break;
                default:
                    _ = text.Append(node);
                    break;
            }
        }

        _ = text.Append("</").Append(name).Append('>');

        void Declare(string prefix, string value)
        {
            if (ReferenceEquals(inner, scope))
            {
                inner = new Dictionary<string, string>(scope, StringComparer.Ordinal);
            }

            inner[prefix] = value;
            _ = declared.Append(prefix.Length == 0 ? " xmlns" : " xmlns:" + prefix).Append("=\"");
            Escape(declared, value, isAttribute: true);
            _ = declared.Append('"');
        }

        string NameOf(XName full, bool isAttribute)
        {
            string value = full.NamespaceName;
            if (value.Length == 0)
            {
                if (!isAttribute && inner.TryGetValue(string.Empty, out string? outer) && outer.Length > 0)
                {
                    Declare(string.Empty, string.Empty);
                }

                return full.LocalName;
            }

            if (value == XNamespace.Xml.NamespaceName)
            {
                return "xml:" + full.LocalName;
            }

            string? prefix = inner.Where(pair => pair.Value == value && !(isAttribute && pair.Key.Length == 0)).Select(static pair => pair.Key).Order(StringComparer.Ordinal).FirstOrDefault();
            if (prefix is null)
            {
                int number = 1;
                while (inner.ContainsKey(prefix = "ns" + number.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                {
                    number++;
                }

                Declare(prefix, value);
            }

            return prefix.Length == 0 ? full.LocalName : prefix + ":" + full.LocalName;
        }
    }

    private static string PrefixOf(XAttribute declaration)
    {
        return declaration.Name.NamespaceName.Length == 0 ? string.Empty : declaration.Name.LocalName;
    }

    private static void Escape(StringBuilder text, string value, bool isAttribute)
    {
        foreach (char c in value)
        {
            _ = c switch
            {
                '&' => text.Append("&amp;"),
                '<' => text.Append("&lt;"),
                '>' => text.Append("&gt;"),
                '\r' => text.Append("&#13;"),
                '"' when isAttribute => text.Append("&quot;"),
                '\n' when isAttribute => text.Append("&#10;"),
                '\t' when isAttribute => text.Append("&#9;"),
                _ => text.Append(c),
            };
        }
    }
}
