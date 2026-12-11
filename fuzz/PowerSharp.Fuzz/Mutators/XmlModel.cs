// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>The text encodings of an XML document that the XML mutator reads and writes.</summary>
internal enum XmlEncodingKind
{
    Utf8,
    Utf16LittleEndian,
    Utf16BigEndian,
    Latin1,
}

/// <summary>What a raw node holds.</summary>
internal enum XmlRawKind
{
    Text,
    Comment,
    CData,
    ProcessingInstruction,
    Declaration,
    DocumentType,
    Other,
}

internal abstract class XmlNode
{
}

/// <summary>A node that the mutator keeps as text: character data, comments, CDATA sections, processing instructions, the declaration, the document type, and tokens it could not read.</summary>
internal sealed class XmlRawNode(XmlRawKind kind, string text) : XmlNode
{
    public XmlRawKind Kind { get; } = kind;

    public string Text { get; set; } = text;
}

internal sealed class XmlAttribute(string name, string value)
{
    public string Name { get; set; } = name;

    /// <summary>Gets or sets the value as written (references are not decoded).</summary>
    public string Value { get; set; } = value;

    public char Quote { get; set; } = '"';

    /// <summary>Gets or sets text that is written instead of the attribute, for malformed ones.</summary>
    public string? Literal { get; set; }

    public bool IsNamespaceDeclaration => Literal is null && (Name == "xmlns" || Name.StartsWith("xmlns:", StringComparison.Ordinal));

    public XmlAttribute Clone()
    {
        return new XmlAttribute(Name, Value) { Quote = Quote, Literal = Literal };
    }
}

internal sealed class XmlElement(string name) : XmlNode
{
    public string Name { get; set; } = name;

    public List<XmlAttribute> Attributes { get; } = [];

    public List<XmlNode> Children { get; } = [];

    public bool SelfClosing { get; set; }

    /// <summary>Gets or sets whether the element's end tag is absent from the text.</summary>
    public bool MissingEnd { get; set; }

    /// <summary>Gets or sets the name written in the end tag when it differs from the name of the start tag.</summary>
    public string? EndName { get; set; }

    public string Prefix => Name.Contains(':', StringComparison.Ordinal) ? Name[..Name.IndexOf(':', StringComparison.Ordinal)] : string.Empty;

    public string LocalName => Name.Contains(':', StringComparison.Ordinal) ? Name[(Name.IndexOf(':', StringComparison.Ordinal) + 1)..] : Name;

    /// <summary>Copies the element and everything below it.</summary>
    public XmlElement Clone()
    {
        XmlElement result = CopyShallow();
        var pending = new Stack<(XmlElement Source, XmlElement Copy)>();
        pending.Push((this, result));
        while (pending.Count > 0)
        {
            (XmlElement source, XmlElement copy) = pending.Pop();
            foreach (XmlNode child in source.Children)
            {
                if (child is XmlElement element)
                {
                    XmlElement childCopy = element.CopyShallow();
                    copy.Children.Add(childCopy);
                    pending.Push((element, childCopy));
                }
                else
                {
                    var raw = (XmlRawNode)child;
                    copy.Children.Add(new XmlRawNode(raw.Kind, raw.Text));
                }
            }
        }

        return result;
    }

    private XmlElement CopyShallow()
    {
        var copy = new XmlElement(Name) { SelfClosing = SelfClosing, MissingEnd = MissingEnd, EndName = EndName };
        copy.Attributes.AddRange(Attributes.Select(static attribute => attribute.Clone()));
        return copy;
    }
}
/// <summary>An element with the context a mutation needs.</summary>
internal sealed class XmlElementInfo(XmlElement element, XmlElement? parent, List<XmlNode> siblings, Dictionary<string, string> scope, int depth)
{
    public XmlElement Element { get; } = element;

    public XmlElement? Parent { get; } = parent;

    public List<XmlNode> Siblings { get; } = siblings;

    /// <summary>Gets the namespace declarations in scope at the element, including its own: prefix (empty for the default namespace) to URI.</summary>
    public Dictionary<string, string> Scope { get; } = scope;

    public int Depth { get; } = depth;
}

/// <summary>
/// An XML document read leniently into a tree of elements and raw nodes, so that a mutation works on structure whatever the input is, and
/// written back. Reading never fails: what is not an element, an attribute or a recognised token stays a raw node. Element nesting deeper than
/// <see cref="MaxDepth"/> stays text. No operation recurses on the depth of the document.
/// </summary>
internal sealed class XmlModel
{
    public const int MaxDepth = 100_000;

    private XmlModel()
    {
    }

    public List<XmlNode> Nodes { get; } = [];

    public XmlEncodingKind Encoding { get; set; }

    public bool Bom { get; set; }

    /// <summary>Gets or sets the length in characters to which the written document is cut, or <see langword="null"/> for no cut.</summary>
    public int? TruncateTo { get; set; }

    public XmlElement? Root => Nodes.OfType<XmlElement>().FirstOrDefault();

    /// <summary>Creates the document the mutator starts from when it is given no element: a small, conforming OPC-style part.</summary>
    public static XmlModel CreateDefault(FuzzRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        string[] samples =
        [
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><p:cSld><p:spTree><p:sp><p:spPr><a:xfrm rot=\"0\"><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm></p:spPr><p:txBody><a:p><a:r><a:t>text</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:sld>",
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"urn:t\" Target=\"slides/slide1.xml\"/></Relationships>",
            "<r><a x=\"1\"/><b>t</b></r>",
        ];
        return Parse(System.Text.Encoding.UTF8.GetBytes(samples[random.Next(samples.Length)]));
    }

    /// <summary>Reads a document from bytes.</summary>
    /// <param name="input">The bytes, in any encoding; bytes that are not valid UTF-8 are read as ISO 8859-1.</param>
    /// <returns>The document.</returns>
    public static XmlModel Parse(ReadOnlySpan<byte> input)
    {
        var model = new XmlModel();
        string text = model.Decode(input);
        model.ParseText(text);
        return model;
    }

    /// <summary>Renders one element and everything below it as text.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The text.</returns>
    public static string ElementText(XmlElement element)
    {
        var text = new StringBuilder();
        WriteNodes(text, [element]);
        return text.ToString();
    }

    /// <summary>Escapes a value for an attribute written with a quote character.</summary>
    /// <param name="value">The plain text.</param>
    /// <param name="quote">The quote character.</param>
    /// <returns>The text with its markup characters replaced by references.</returns>
    public static string EscapeAttribute(string value, char quote)
    {
        var text = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            _ = c switch
            {
                '&' => text.Append("&amp;"),
                '<' => text.Append("&lt;"),
                '>' => text.Append("&gt;"),
                '\t' => text.Append("&#9;"),
                '\n' => text.Append("&#10;"),
                '\r' => text.Append("&#13;"),
                _ when c == quote => text.Append(quote == '"' ? "&quot;" : "&apos;"),
                _ => text.Append(c),
            };
        }

        return text.ToString();
    }

    /// <summary>Escapes character data.</summary>
    /// <param name="value">The plain text.</param>
    /// <returns>The text with its markup characters replaced by references.</returns>
    public static string EscapeText(string value)
    {
        return value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
    }

    /// <summary>Gets whether a character can appear in an XML 1.0 document.</summary>
    /// <param name="c">The UTF-16 code unit.</param>
    /// <returns><see langword="true"/> for a legal character (surrogates count as legal: they are half of one).</returns>
    public static bool IsXmlChar(char c)
    {
        return c is '\t' or '\n' or '\r' || (c >= 0x20 && c != (char)0xFFFE && c != (char)0xFFFF);
    }

    /// <summary>Formats a code point as a hexadecimal character reference.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>The reference.</returns>
    public static string CharacterReference(int codePoint)
    {
        return "&#x" + codePoint.ToString("X", CultureInfo.InvariantCulture) + ";";
    }

    /// <summary>Writes the document.</summary>
    /// <returns>The bytes.</returns>
    public byte[] Serialize()
    {
        string text = ToText();
        if (TruncateTo is { } length && length < text.Length)
        {
            text = text[..Math.Max(0, length)];
        }

        byte[] body = Encoding switch
        {
            XmlEncodingKind.Utf16LittleEndian => System.Text.Encoding.Unicode.GetBytes(text),
            XmlEncodingKind.Utf16BigEndian => System.Text.Encoding.BigEndianUnicode.GetBytes(text),
            XmlEncodingKind.Latin1 => System.Text.Encoding.Latin1.GetBytes(text),
            _ => new UTF8Encoding(false).GetBytes(text),
        };
        if (!Bom)
        {
            return body;
        }

        byte[] preamble = Encoding switch
        {
            XmlEncodingKind.Utf16LittleEndian => [0xFF, 0xFE],
            XmlEncodingKind.Utf16BigEndian => [0xFE, 0xFF],
            _ => [0xEF, 0xBB, 0xBF],
        };
        return [.. preamble, .. body];
    }

    /// <summary>Lists every element in document order with its context.</summary>
    public List<XmlElementInfo> Flatten()
    {
        List<XmlElementInfo> result = [];
        var stack = new Stack<(List<XmlNode> Siblings, int Index, XmlElement? Parent, Dictionary<string, string> Scope, int Depth)>();
        stack.Push((Nodes, 0, null, [], 0));
        while (stack.Count > 0)
        {
            (List<XmlNode> siblings, int index, XmlElement? parent, Dictionary<string, string> scope, int depth) = stack.Pop();
            if (index >= siblings.Count)
            {
                continue;
            }

            stack.Push((siblings, index + 1, parent, scope, depth));
            if (siblings[index] is not XmlElement element)
            {
                continue;
            }

            var own = new Dictionary<string, string>(scope, StringComparer.Ordinal);
            foreach (XmlAttribute attribute in element.Attributes.Where(static attribute => attribute.IsNamespaceDeclaration))
            {
                own[attribute.Name == "xmlns" ? string.Empty : attribute.Name[6..]] = attribute.Value;
            }

            result.Add(new XmlElementInfo(element, parent, siblings, own, depth));
            stack.Push((element.Children, 0, element, own, depth + 1));
        }

        return result;
    }

    /// <summary>Renders the document as text.</summary>
    /// <returns>The text.</returns>
    public string ToText()
    {
        var text = new StringBuilder();
        WriteNodes(text, Nodes);
        return text.ToString();
    }

    /// <summary>Makes text safe to write into the document: with the ISO 8859-1 encoding, characters it cannot hold become character references.</summary>
    /// <param name="text">Character data or an attribute value.</param>
    /// <returns>The text as it can be written.</returns>
    public string Fit(string text)
    {
        return Encoding == XmlEncodingKind.Latin1 ? EscapeBeyondLatin1(text) : text;
    }

    /// <summary>Replaces every character beyond ISO 8859-1 in character data and attribute values by a character reference, so that a switch to that encoding keeps the content.</summary>
    public void EscapeBeyondLatin1()
    {
        foreach (XmlElementInfo info in Flatten())
        {
            foreach (XmlAttribute attribute in info.Element.Attributes.Where(static attribute => attribute.Literal is null))
            {
                attribute.Value = EscapeBeyondLatin1(attribute.Value);
            }

            foreach (XmlRawNode node in info.Element.Children.OfType<XmlRawNode>().Where(static node => node.Kind == XmlRawKind.Text))
            {
                node.Text = EscapeBeyondLatin1(node.Text);
            }
        }
    }

    private static string EscapeBeyondLatin1(string text)
    {
        if (text.All(static c => c <= 0xFF))
        {
            return text;
        }

        var result = new StringBuilder(text.Length + 16);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c <= 0xFF)
            {
                _ = result.Append(c);
            }
            else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = result.Append(CharacterReference(char.ConvertToUtf32(c, text[++i])));
            }
            else
            {
                _ = result.Append(CharacterReference(char.IsSurrogate(c) ? 0xFFFD : c));
            }
        }

        return result.ToString();
    }

    private static void WriteNodes(StringBuilder text, List<XmlNode> nodes)
    {
        var stack = new Stack<(List<XmlNode> Nodes, int Index, XmlElement? Owner)>();
        stack.Push((nodes, 0, null));
        while (stack.Count > 0)
        {
            (List<XmlNode> list, int index, XmlElement? owner) = stack.Pop();
            if (index >= list.Count)
            {
                if (owner is { MissingEnd: false })
                {
                    _ = text.Append("</").Append(owner.EndName ?? owner.Name).Append('>');
                }

                continue;
            }

            stack.Push((list, index + 1, owner));
            if (list[index] is XmlRawNode raw)
            {
                _ = text.Append(raw.Text);
                continue;
            }

            var element = (XmlElement)list[index];
            _ = text.Append('<').Append(element.Name);
            foreach (XmlAttribute attribute in element.Attributes)
            {
                _ = text.Append(' ');
                _ = attribute.Literal is not null
                    ? text.Append(attribute.Literal)
                    : text.Append(attribute.Name).Append('=').Append(attribute.Quote).Append(attribute.Value).Append(attribute.Quote);
            }

            if (element.SelfClosing)
            {
                _ = text.Append("/>");
                continue;
            }

            _ = text.Append('>');
            stack.Push((element.Children, 0, element));
        }
    }
    private string Decode(ReadOnlySpan<byte> input)
    {
        if (input.StartsWith(new byte[] { 0xFF, 0xFE }))
        {
            (Encoding, Bom) = (XmlEncodingKind.Utf16LittleEndian, true);
            return System.Text.Encoding.Unicode.GetString(input[2..]);
        }

        if (input.StartsWith(new byte[] { 0xFE, 0xFF }))
        {
            (Encoding, Bom) = (XmlEncodingKind.Utf16BigEndian, true);
            return System.Text.Encoding.BigEndianUnicode.GetString(input[2..]);
        }

        if (input.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
        {
            (Encoding, Bom) = (XmlEncodingKind.Utf8, true);
            input = input[3..];
        }
        else if (input.StartsWith(new byte[] { 0x3C, 0x00, 0x3F, 0x00 }))
        {
            Encoding = XmlEncodingKind.Utf16LittleEndian;
            return System.Text.Encoding.Unicode.GetString(input);
        }
        else if (input.StartsWith(new byte[] { 0x00, 0x3C, 0x00, 0x3F }))
        {
            Encoding = XmlEncodingKind.Utf16BigEndian;
            return System.Text.Encoding.BigEndianUnicode.GetString(input);
        }

        string head = System.Text.Encoding.Latin1.GetString(input[..Math.Min(input.Length, 200)]);
        bool declaredLatin1 = head.StartsWith("<?xml", StringComparison.Ordinal)
            && (head.Contains("iso-8859-1", StringComparison.OrdinalIgnoreCase) || head.Contains("latin1", StringComparison.OrdinalIgnoreCase));
        if (!declaredLatin1)
        {
            try
            {
                string utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(input);
                Encoding = XmlEncodingKind.Utf8;
                return utf8;
            }
            catch (ArgumentException)
            {
                // Not UTF-8: every byte is kept as one character.
            }
        }

        Encoding = XmlEncodingKind.Latin1;
        Bom = false;
        return System.Text.Encoding.Latin1.GetString(input);
    }

    private void ParseText(string s)
    {
        var open = new List<XmlElement>();
        int position = 0;
        while (position < s.Length)
        {
            List<XmlNode> target = open.Count == 0 ? Nodes : open[^1].Children;
            if (s[position] != '<')
            {
                int next = s.IndexOf('<', position);
                int stop = next < 0 ? s.Length : next;
                target.Add(new XmlRawNode(XmlRawKind.Text, s[position..stop]));
                position = stop;
                continue;
            }

            if (s.AsSpan(position).StartsWith("<!--", StringComparison.Ordinal))
            {
                position = AddUntil(target, s, position, "-->", XmlRawKind.Comment);
            }
            else if (s.AsSpan(position).StartsWith("<![CDATA[", StringComparison.Ordinal))
            {
                position = AddUntil(target, s, position, "]]>", XmlRawKind.CData);
            }
            else if (s.AsSpan(position).StartsWith("<?", StringComparison.Ordinal))
            {
                bool declaration = position == 0 && s.StartsWith("<?xml", StringComparison.Ordinal) && s.Length > 5 && (char.IsWhiteSpace(s[5]) || s[5] == '?');
                position = AddUntil(target, s, position, "?>", declaration ? XmlRawKind.Declaration : XmlRawKind.ProcessingInstruction);
            }
            else if (s.AsSpan(position).StartsWith("<!DOCTYPE", StringComparison.Ordinal))
            {
                position = AddDocumentType(target, s, position);
            }
            else if (s.AsSpan(position).StartsWith("</", StringComparison.Ordinal))
            {
                position = CloseElement(open, target, s, position);
            }
            else
            {
                position = OpenElement(open, target, s, position);
            }
        }

        foreach (XmlElement element in open)
        {
            element.MissingEnd = true;
        }
    }

    private static int AddUntil(List<XmlNode> target, string s, int start, string terminator, XmlRawKind kind)
    {
        int end = s.IndexOf(terminator, start + 2, StringComparison.Ordinal);
        int stop = end < 0 ? s.Length : end + terminator.Length;
        target.Add(new XmlRawNode(end < 0 ? XmlRawKind.Other : kind, s[start..stop]));
        return stop;
    }

    private static int AddDocumentType(List<XmlNode> target, string s, int start)
    {
        int i = start + 9;
        int depth = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '[')
            {
                depth++;
            }
            else if (c == ']')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if ((c == '"' || c == '\'') && depth > 0)
            {
                int close = s.IndexOf(c, i + 1);
                i = close < 0 ? s.Length : close;
            }
            else if (c == '>' && depth == 0)
            {
                i++;
                break;
            }

            i++;
        }

        int stop = Math.Min(i, s.Length);
        target.Add(new XmlRawNode(XmlRawKind.DocumentType, s[start..stop]));
        return stop;
    }

    private static int CloseElement(List<XmlElement> open, List<XmlNode> target, string s, int start)
    {
        int end = s.IndexOf('>', start);
        if (end < 0)
        {
            target.Add(new XmlRawNode(XmlRawKind.Other, s[start..]));
            return s.Length;
        }

        string name = s[(start + 2)..end].Trim();
        int index = open.FindLastIndex(element => element.Name == name);
        if (index < 0)
        {
            target.Add(new XmlRawNode(XmlRawKind.Other, s[start..(end + 1)]));
            return end + 1;
        }

        for (int i = open.Count - 1; i > index; i--)
        {
            open[i].MissingEnd = true;
        }

        open.RemoveRange(index, open.Count - index);
        return end + 1;
    }

    private static int OpenElement(List<XmlElement> open, List<XmlNode> target, string s, int start)
    {
        int i = start + 1;
        int nameStart = i;
        while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != '/' && s[i] != '>' && s[i] != '<')
        {
            i++;
        }

        if (i == nameStart || !(char.IsLetter(s[nameStart]) || s[nameStart] is '_' or ':') || open.Count >= MaxDepth)
        {
            return AddOther(target, s, start);
        }

        var element = new XmlElement(s[nameStart..i]);
        while (true)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i]))
            {
                i++;
            }

            if (i >= s.Length)
            {
                return AddOther(target, s, start);
            }

            if (s[i] == '>')
            {
                i++;
                break;
            }

            if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '>')
            {
                element.SelfClosing = true;
                i += 2;
                break;
            }

            int attributeStart = i;
            while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != '=' && s[i] != '/' && s[i] != '>' && s[i] != '<')
            {
                i++;
            }

            string attributeName = s[attributeStart..i];
            while (i < s.Length && char.IsWhiteSpace(s[i]))
            {
                i++;
            }

            if (attributeName.Length == 0 || i >= s.Length || s[i] != '=')
            {
                return AddOther(target, s, start);
            }

            i++;
            while (i < s.Length && char.IsWhiteSpace(s[i]))
            {
                i++;
            }

            if (i >= s.Length || (s[i] != '"' && s[i] != '\''))
            {
                return AddOther(target, s, start);
            }

            char quote = s[i];
            int close = s.IndexOf(quote, i + 1);
            if (close < 0)
            {
                return AddOther(target, s, start);
            }

            element.Attributes.Add(new XmlAttribute(attributeName, s[(i + 1)..close]) { Quote = quote });
            i = close + 1;
        }

        target.Add(element);
        if (!element.SelfClosing)
        {
            open.Add(element);
        }

        return i;
    }

    /// <summary>Keeps a token that is not a tag as text: up to and including the next <c>&gt;</c>, or just the <c>&lt;</c>.</summary>
    private static int AddOther(List<XmlNode> target, string s, int start)
    {
        int end = s.IndexOf('>', start + 1);
        int next = s.IndexOf('<', start + 1);
        int stop = end >= 0 && (next < 0 || end < next) ? end + 1 : start + 1;
        target.Add(new XmlRawNode(XmlRawKind.Other, s[start..stop]));
        return stop;
    }
}
