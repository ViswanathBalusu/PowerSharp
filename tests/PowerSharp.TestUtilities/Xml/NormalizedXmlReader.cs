// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Testing.Harness;

/// <summary>
/// Reads a document into a <see cref="NormalizedXmlTree"/> (T36.03.01, FR-TST-110, FR-TST-114, FR-TST-115). It uses the XML reader of the runtime with DTDs prohibited and no
/// resolver, not the readers of the library, so that the harness does not judge the library with its own code.
/// </summary>
/// <remarks>
/// <para>
/// <b>Whitespace.</b> Whitespace-only text is dropped only when all of these hold: the element may have element-only content (the caller says which elements may, from the scope
/// of rule NR-36-08), it has at least one child element, none of its text has another character, and <c>xml:space="preserve"</c> is not in force. So the spaces in
/// <c>&lt;a:t&gt;  &lt;/a:t&gt;</c>, in mixed content and in elements of a vocabulary that is not listed (a custom XML part, for example) are content and are compared.
/// </para>
/// </remarks>
public static class NormalizedXmlReader
{
    /// <summary>The deepest nesting that is read; a deeper document is refused like a malformed one.</summary>
    public const int MaxDepth = 1000;

    /// <summary>Reads a document.</summary>
    /// <param name="stream">The document; it is read to the end and not closed.</param>
    /// <param name="mayHaveElementOnlyContent">
    /// Tells whether an element belongs to a vocabulary in which whitespace between child elements has no meaning. <see langword="null"/> keeps all whitespace.
    /// </param>
    /// <returns>The tree.</returns>
    /// <exception cref="XmlException">The document is not well-formed, has a document type declaration, or is nested deeper than <see cref="MaxDepth"/>.</exception>
    public static NormalizedXmlTree Read(Stream stream, Predicate<XName>? mayHaveElementOnlyContent = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var reader = XmlReader.Create(stream, CreateSettings());
        return Read(reader, mayHaveElementOnlyContent);
    }

    /// <summary>Reads a document from text; an encoding named in the XML declaration has no effect.</summary>
    /// <param name="text">The document; it is read to the end and not closed.</param>
    /// <param name="mayHaveElementOnlyContent">As for <see cref="Read(Stream, Predicate{XName})"/>.</param>
    /// <returns>The tree.</returns>
    /// <exception cref="XmlException">As for <see cref="Read(Stream, Predicate{XName})"/>.</exception>
    public static NormalizedXmlTree Read(TextReader text, Predicate<XName>? mayHaveElementOnlyContent = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var reader = XmlReader.Create(text, CreateSettings());
        return Read(reader, mayHaveElementOnlyContent);
    }

    private static XmlReaderSettings CreateSettings()
    {
        return new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            CloseInput = false,
            IgnoreWhitespace = false,
            IgnoreComments = false,
            IgnoreProcessingInstructions = false,
            CheckCharacters = true,
        };
    }

    private static NormalizedXmlTree Read(XmlReader reader, Predicate<XName>? mayHaveElementOnlyContent)
    {
        NameCache names = new(mayHaveElementOnlyContent);
        string declaration = string.Empty;
        List<string> ignored = [];
        NormalizedXmlElement? root = null;
        NormalizedXmlElement? current = null;
        StringBuilder text = new();
        Stack<bool> preserve = new();

        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.XmlDeclaration:
                    declaration = reader.Value;
                    break;

                case XmlNodeType.Element:
                    if (reader.Depth >= MaxDepth)
                    {
                        throw new XmlException(string.Create(CultureInfo.InvariantCulture, $"The document is nested deeper than {MaxDepth} elements."));
                    }

                    FlushText(current, text);
                    bool isEmpty = reader.IsEmptyElement;
                    NormalizedXmlElement element = ReadElement(reader, current, names);
                    current?.MutableNodes.Add(element);
                    root ??= element;
                    if (!isEmpty)
                    {
                        // An empty-element tag has no content, so only an element with an end tag needs its xml:space. The reader stands on the element here.
                        preserve.Push(reader.XmlSpace == XmlSpace.Preserve);
                        current = element;
                    }

                    break;

                case XmlNodeType.EndElement:
                    FlushText(current, text);
                    DropInsignificantWhitespace(current!, preserve.Pop(), names);
                    current = current!.Parent;
                    break;

                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    if (current is not null)
                    {
                        text.Append(reader.Value);
                    }

                    break;

                case XmlNodeType.Comment:
                    ignored.Add("<!--" + reader.Value + "-->");
                    break;

                case XmlNodeType.ProcessingInstruction:
                    ignored.Add("<?" + reader.Name + " " + reader.Value + "?>");
                    break;

                default:
                    throw new XmlException(string.Create(CultureInfo.InvariantCulture, $"The document has a node of type {reader.NodeType}, which a package part cannot have."));
            }
        }

        return new NormalizedXmlTree(root!, declaration, ignored);
    }

    private static NormalizedXmlElement ReadElement(XmlReader reader, NormalizedXmlElement? parent, NameCache names)
    {
        XName name = names.Current(reader);
        string prefix = reader.Prefix;
        List<NormalizedXmlAttribute>? attributes = null;
        List<KeyValuePair<string, string>>? declarations = null;
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (string.Equals(reader.NamespaceURI, XNamespace.Xmlns.NamespaceName, StringComparison.Ordinal))
                {
                    string declared = reader.Prefix.Length == 0 ? string.Empty : reader.LocalName;
                    (declarations ??= []).Add(new KeyValuePair<string, string>(declared, reader.Value));
                }
                else
                {
                    (attributes ??= []).Add(new NormalizedXmlAttribute(names.Current(reader), reader.Value));
                }
            }
            while (reader.MoveToNextAttribute());
            reader.MoveToElement();
        }

        return new NormalizedXmlElement(parent, name, prefix, attributes is null ? [] : [.. attributes], declarations is null ? [] : [.. declarations]);
    }

    private static void FlushText(NormalizedXmlElement? element, StringBuilder text)
    {
        if (text.Length > 0)
        {
            element!.MutableNodes.Add(new NormalizedXmlText(element, text.ToString()));
            text.Clear();
        }
    }

    private static void DropInsignificantWhitespace(NormalizedXmlElement element, bool preserve, NameCache names)
    {
        if (element.Nodes.Count == 0)
        {
            return;
        }

        List<NormalizedXmlNode> nodes = element.MutableNodes;
        bool hasElement = false;
        int whitespace = 0;
        foreach (NormalizedXmlNode node in nodes)
        {
            if (node is not NormalizedXmlText text)
            {
                hasElement = true;
            }
            else if (IsXmlWhitespace(text.Value))
            {
                whitespace += text.Value.Length;
            }
            else
            {
                return;
            }
        }

        if (whitespace == 0 || !hasElement || preserve || !names.MayHaveElementOnlyContent(element.Name))
        {
            return;
        }

        nodes.RemoveAll(static node => node is NormalizedXmlText);
        element.IgnoredWhitespace = whitespace;
    }

    // The four characters of the S production of XML. char.IsWhiteSpace would also take a no-break space, which is text.
    private static bool IsXmlWhitespace(string value)
    {
        return value.AsSpan().IndexOfAnyExcept(" \t\r\n") < 0;
    }

    // A part has few names and many elements. The reader hands out one string object for each name, so the object identifies it; another object only costs a second entry.
    private sealed class NameCache(Predicate<XName>? mayHaveElementOnlyContent) : IEqualityComparer<(string Namespace, string LocalName)>
    {
        private readonly Dictionary<XName, bool> _elementOnly = [];
        private Dictionary<(string Namespace, string LocalName), XName>? _names;

        public XName Current(XmlReader reader)
        {
            _names ??= new(this);
            (string Namespace, string LocalName) key = (reader.NamespaceURI, reader.LocalName);
            if (!_names.TryGetValue(key, out XName? name))
            {
                name = XNamespace.Get(key.Namespace).GetName(key.LocalName);
                _names.Add(key, name);
            }

            return name;
        }

        public bool MayHaveElementOnlyContent(XName element)
        {
            if (!_elementOnly.TryGetValue(element, out bool result))
            {
                result = mayHaveElementOnlyContent is not null && mayHaveElementOnlyContent(element);
                _elementOnly.Add(element, result);
            }

            return result;
        }

        public bool Equals((string Namespace, string LocalName) x, (string Namespace, string LocalName) y)
        {
            return ReferenceEquals(x.LocalName, y.LocalName) && ReferenceEquals(x.Namespace, y.Namespace);
        }

        public int GetHashCode((string Namespace, string LocalName) obj)
        {
            return RuntimeHelpers.GetHashCode(obj.LocalName) ^ (RuntimeHelpers.GetHashCode(obj.Namespace) * 31);
        }
    }
}
