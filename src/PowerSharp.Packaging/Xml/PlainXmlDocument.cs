// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Unicode;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Packaging.Xml;

/// <summary>What a node of a <see cref="PlainXmlDocument"/> is.</summary>
internal enum PlainXmlKind : byte
{
    Element,
    EndElement,
    Text,
    WhiteSpace,
    Declaration,
}

/// <summary>What is special about a node or an attribute.</summary>
[Flags]
internal enum PlainXmlFlags : byte
{
    None = 0,

    /// <summary>The element has an empty tag.</summary>
    Empty = 1,

    /// <summary>The tag declares namespaces; its end tag has the flag too.</summary>
    Declares = 2,

    /// <summary>An attribute of the tag has a prefix.</summary>
    Prefixed = 4,

    /// <summary>The value has references to the predefined entities.</summary>
    References = 8,

    /// <summary>The value has line ends with a carriage return.</summary>
    Returns = 16,

    /// <summary>An XML writer would not write the node like this; the end of an empty tag does not count.</summary>
    Unusual = 32,
}

/// <summary>A node. The places are those of bytes.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct PlainXmlNode
{
    /// <summary>Where the name or the text begins.</summary>
    public int Start;

    /// <summary>Behind the tag or the text.</summary>
    public int End;

    /// <summary>The number of the name (<see cref="PlainXmlNames"/>).</summary>
    public int Name;

    /// <summary>The number of the first attribute.</summary>
    public int FirstAttribute;

    /// <summary>The node of the end tag, or of the start tag for an end tag; the node itself for an empty tag.</summary>
    public int Partner;

    public ushort AttributeCount;
    public PlainXmlKind Kind;
    public PlainXmlFlags Flags;
}

/// <summary>An attribute. The places are those of bytes; the quotation mark stands in front of the value.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct PlainXmlAttribute
{
    public int NameStart;
    public int Name;
    public int Start;
    public int Length;
    public PlainXmlFlags Flags;
}

/// <summary>
/// A whole XML part as a list of the places of its nodes in its bytes, which one pass over the bytes makes. Reading a part is mostly the work of the framework reader, which decodes, copies and checks every character; most parts are
/// plain: UTF-8, elements with attributes in quotation marks, and text.
/// </summary>
/// <remarks>
/// The scan accepts a part only when it knows that the framework reader reads the same nodes from it without an error and that no limit of <see cref="ResourceLimits"/> is exceeded. Everything else is refused, whether it is
/// malformed or only seldom: a document type declaration, comments, processing instructions, CDATA, references to characters, names that are not ASCII, attributes of the <c>xml</c> namespace, forbidden characters and encodings other
/// than UTF-8. The caller then reads the part with the framework reader, which names the error. So the errors, the limits and the diagnostics of a part do not depend on this class.
/// </remarks>
internal sealed class PlainXmlDocument : IDisposable
{
    /// <summary>Longer parts are read as a stream, so that they need not be in memory at once.</summary>
    public const int MaxLength = 1 << 23;

    private const byte NameStart = 2;
    private const byte NamePart = 1;
    private const byte ValueEnd = 4;
    private const int ShortValue = 24;

    // What ends the usual value of an attribute: its quotation mark, or something that has to be looked at.
    private static readonly SearchValues<byte> s_doubleQuoted = SearchValues.Create([.. "\"<>&"u8, .. Controls()]);
    private static readonly SearchValues<byte> s_singleQuoted = SearchValues.Create([.. "'<>&"u8, .. Controls()]);
    private static readonly SearchValues<byte> s_specialText = SearchValues.Create([.. "&>\r"u8, .. ForbiddenControls()]);
    private static readonly byte[] s_classes = MakeClasses();

    private readonly PlainXmlNames _names;
    private readonly int _length;
    private readonly long _maxDepth;
    private readonly long _maxAttributes;
    private readonly long _maxNameLength;
    private readonly long _maxValueLength;
    private readonly bool _isPooled;
    private byte[] _bytes;
    private PlainXmlNode[] _nodes = [];
    private PlainXmlAttribute[] _attributes = [];
    private int _nodeCount;
    private int _attributeCount;

    // The declarations that are hidden by those of an open element: the element, the prefix and what it had before.
    private (int Node, int Prefix, string? Uri)[] _hidden = [];
    private int _hiddenCount;

    // The last name of a tag or an attribute.
    private int _lastName = -1;

    private PlainXmlDocument(byte[] bytes, int length, bool isPooled, PlainXmlNames names, ResourceLimits limits)
    {
        _bytes = bytes;
        _length = length;
        _isPooled = isPooled;
        _names = names;
        _maxDepth = limits.MaxXmlDepth;
        _maxAttributes = Math.Min(limits.MaxXmlAttributesPerElement, ushort.MaxValue);
        _maxNameLength = limits.MaxXmlNameLength;
        _maxValueLength = limits.MaxXmlAttributeValueLength;
    }

    public ReadOnlySpan<byte> Bytes => _bytes.AsSpan(0, _length);

    /// <summary>Gets where the text begins, behind a byte order mark.</summary>
    public int Origin { get; private set; }

    public ReadOnlySpan<PlainXmlNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    public PlainXmlNames Names => _names;

    /// <summary>Gets whether all bytes are ASCII.</summary>
    public bool IsAscii { get; private set; }

    /// <summary>Gets whether a namespace of the document is one of the Strict class, which other readers give another name.</summary>
    public bool HasStrictNamespaces { get; private set; }

    /// <summary>Scans a text.</summary>
    /// <param name="xml">The text.</param>
    /// <param name="names">The names.</param>
    /// <returns>The document, or <see langword="null"/> when the framework reader has to read it.</returns>
    public static PlainXmlDocument? TryScan(ReadOnlySpan<char> xml, PlainXmlNames names)
    {
        if (xml.Length is 0 or > MaxLength / 3)
        {
            return null;
        }

        byte[] bytes = ArrayPool<byte>.Shared.Rent(xml.Length * 3);
        if (Utf8.FromUtf16(xml, bytes, out _, out int length, replaceInvalidSequences: false) == OperationStatus.Done && TryScan(bytes, length, isPooled: true, names, ResourceLimits.TrustedDesktop) is { } document)
        {
            return document;
        }

        ArrayPool<byte>.Shared.Return(bytes);
        return null;
    }

    /// <summary>Scans a document.</summary>
    /// <param name="bytes">The array with the document, which the result keeps.</param>
    /// <param name="length">The length of the document.</param>
    /// <param name="isPooled">Whether the array goes to the shared pool with the document. It stays with the caller when the document is refused.</param>
    /// <param name="names">The names.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The document, or <see langword="null"/> when the framework reader has to read it.</returns>
    public static PlainXmlDocument? TryScan(byte[] bytes, int length, bool isPooled, PlainXmlNames names, ResourceLimits limits)
    {
        if (length > MaxLength || length > limits.MaxXmlPartBytes)
        {
            return null;
        }

        var document = new PlainXmlDocument(bytes, length, isPooled, names, limits);
        if (document.Scan())
        {
            return document;
        }

        document.ReleaseLists();
        return null;
    }

    public ReadOnlySpan<PlainXmlAttribute> AttributesOf(in PlainXmlNode node)
    {
        return node.AttributeCount == 0 ? default : _attributes.AsSpan(node.FirstAttribute, node.AttributeCount);
    }

    /// <summary>Gets the characters of a value or a text.</summary>
    public string Decode(int start, int length, PlainXmlFlags flags)
    {
        if (length == 0)
        {
            return string.Empty;
        }

        ReadOnlySpan<byte> bytes = _bytes.AsSpan(start, length);
        if ((flags & (PlainXmlFlags.References | PlainXmlFlags.Returns)) == 0)
        {
            return IsAscii ? _names.StringOf(bytes) : Encoding.UTF8.GetString(bytes);
        }

        byte[] decoded = ArrayPool<byte>.Shared.Rent(length);
        int count = 0;
        while (bytes.Length > 0)
        {
            int next = bytes.IndexOfAny((byte)'&', (byte)'\r');
            ReadOnlySpan<byte> run = next < 0 ? bytes : bytes[..next];
            run.CopyTo(decoded.AsSpan(count));
            count += run.Length;
            bytes = bytes[run.Length..];
            if (next < 0)
            {
                break;
            }

            if (bytes[0] == (byte)'&')
            {
                decoded[count++] = ReferenceAt(bytes, out int size);
                bytes = bytes[size..];
            }
            else
            {
                // A line end, whose line feed follows.
                bytes = bytes[1..];
            }
        }

        string text = Encoding.UTF8.GetString(decoded, 0, count);
        ArrayPool<byte>.Shared.Return(decoded);
        return text;
    }

    /// <summary>Gets the character that a reference stands for, or 0 for one that is not predefined.</summary>
    /// <param name="bytes">The bytes from the ampersand.</param>
    /// <param name="size">The length of the reference.</param>
    /// <returns>The character.</returns>
    public static byte ReferenceAt(ReadOnlySpan<byte> bytes, out int size)
    {
        ReadOnlySpan<byte> name = bytes[1..];
        (size, byte character) =
            name.StartsWith("amp;"u8) ? (5, (byte)'&')
            : name.StartsWith("lt;"u8) ? (4, (byte)'<')
            : name.StartsWith("gt;"u8) ? (4, (byte)'>')
            : name.StartsWith("quot;"u8) ? (6, (byte)'"')
            : name.StartsWith("apos;"u8) ? (6, (byte)'\'')
            : (0, (byte)0);
        return character;
    }

    /// <summary>Gets or sets what is called once when the document is disposed, or <see langword="null"/>.</summary>
    public Action? OnDisposed { get; set; }

    /// <summary>Gives the lists and a pooled array back. The document has no nodes after that.</summary>
    public void Dispose()
    {
        (Action? disposed, OnDisposed) = (OnDisposed, null);
        ReleaseLists();
        if (_isPooled && _bytes.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_bytes);
        }

        _bytes = [];
        disposed?.Invoke();
    }

    private static byte[] Controls()
    {
        byte[] controls = new byte[32];
        for (int i = 0; i < controls.Length; i++)
        {
            controls[i] = (byte)i;
        }

        return controls;
    }

    private static byte[] ForbiddenControls()
    {
        return Array.FindAll(Controls(), static value => value is not ((byte)'\t' or (byte)'\n' or (byte)'\r'));
    }

    private static byte[] MakeClasses()
    {
        byte[] classes = new byte[256];
        for (int i = 0; i < 128; i++)
        {
            char c = (char)i;
            classes[i] = char.IsAsciiLetter(c) || c == '_' ? (byte)(NameStart | NamePart) : char.IsAsciiDigit(c) || c is '-' or '.' ? NamePart : c < ' ' || c is '"' or '\'' or '<' or '>' or '&' ? ValueEnd : (byte)0;
        }

        return classes;
    }

    private static bool IsSpace(byte value)
    {
        return value is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r';
    }

    // Skips a prefix-free name or a part of one; the result is the place behind it, or a negative number when there is none.
    private static int SkipNamePart(ReadOnlySpan<byte> xml, int at)
    {
        ReadOnlySpan<byte> classes = s_classes;
        if (at >= xml.Length || (classes[xml[at]] & NameStart) == 0)
        {
            return -1;
        }

        do
        {
            at++;
        }
        while (at < xml.Length && (classes[xml[at]] & NamePart) != 0);
        return at;
    }

    private static T[] Grow<T>(T[] array, int count, int first)
    {
        T[] grown = ArrayPool<T>.Shared.Rent(Math.Max(first, count * 2));
        array.AsSpan(0, count).CopyTo(grown);
        if (array.Length > 0)
        {
            ArrayPool<T>.Shared.Return(array);
        }

        return grown;
    }

    private void ReleaseLists()
    {
        if (_nodes.Length > 0)
        {
            ArrayPool<PlainXmlNode>.Shared.Return(_nodes);
            _nodes = [];
        }

        if (_attributes.Length > 0)
        {
            ArrayPool<PlainXmlAttribute>.Shared.Return(_attributes);
            _attributes = [];
        }

        _nodeCount = 0;
        _attributeCount = 0;
        _hidden = [];
    }

    private bool Scan()
    {
        ReadOnlySpan<byte> xml = Bytes;
        IsAscii = Ascii.IsValid(xml);
        if (!IsAscii)
        {
            // The characters U+FFFE and U+FFFF are valid UTF-8 and forbidden in XML.
            if (!Utf8.IsValid(xml) || xml.IndexOf((ReadOnlySpan<byte>)[0xEF, 0xBF, 0xBE]) >= 0 || xml.IndexOf((ReadOnlySpan<byte>)[0xEF, 0xBF, 0xBF]) >= 0)
            {
                return false;
            }

            Origin = xml.StartsWith("\uFEFF"u8) ? 3 : 0;
        }

        // A carriage return on its own ends a line too, wherever it is, which seldom happens and is not counted here.
        for (int mark = xml.IndexOf((byte)'\r'); mark >= 0;)
        {
            if (mark + 1 == xml.Length || xml[mark + 1] != (byte)'\n')
            {
                return false;
            }

            int next = xml[(mark + 1)..].IndexOf((byte)'\r');
            mark = next < 0 ? -1 : mark + 1 + next;
        }

        _names.Begin();
        int at = Origin;
        if (xml[at..].StartsWith("<?"u8) && !TryReadDeclaration(xml, ref at))
        {
            return false;
        }

        int open = -1;
        int depth = 0;
        bool hasRoot = false;

        // A text of nothing but the shortest tags would take many times its length; no part of a deck is like that.
        int maxNodes = 1024 + (xml.Length / 4);
        while (at < xml.Length)
        {
            if (_nodeCount > maxNodes)
            {
                return false;
            }

            if (xml[at] != (byte)'<')
            {
                if (!TryReadText(xml, ref at, isOutside: open < 0))
                {
                    return false;
                }

                continue;
            }

            at++;
            if (at < xml.Length && xml[at] == (byte)'/')
            {
                at++;
                if (open < 0 || !TryReadEndTag(xml, ref at, ref open))
                {
                    return false;
                }

                depth--;
                continue;
            }

            if ((open < 0 && hasRoot) || depth + 1 > _maxDepth || !TryReadStartTag(xml, ref at, out bool isEmpty))
            {
                return false;
            }

            hasRoot = true;
            int node = _nodeCount - 1;
            if (isEmpty)
            {
                _nodes[node].Partner = node;
                if ((_nodes[node].Flags & PlainXmlFlags.Declares) != 0)
                {
                    Uncover(node);
                }
            }
            else
            {
                // An open element has its parent here until its end tag comes.
                _nodes[node].Partner = open;
                open = node;
                depth++;
            }
        }

        return hasRoot && open < 0;
    }

    // <?xml version="1.0" encoding="UTF-8" standalone="yes"?> with single spaces, with or without the last two parts.
    private bool TryReadDeclaration(ReadOnlySpan<byte> xml, ref int at)
    {
        ReadOnlySpan<byte> rest = xml[at..];
        int close = rest.IndexOf("?>"u8);
        if (close < 0 || !rest.StartsWith("<?xml version=\"1.0\""u8))
        {
            return false;
        }

        int first = _attributeCount;
        int place = at + 6;
        AddPart(place, 7, 3);
        place += 13;
        rest = xml[place..(at + close)];
        if (rest.StartsWith(" encoding=\""u8))
        {
            if (rest.Length < 17 || !Ascii.EqualsIgnoreCase(rest.Slice(11, 5), "utf-8"u8) || rest[16] != (byte)'"')
            {
                return false;
            }

            AddPart(place + 1, 8, 5);
            place += 17;
            rest = rest[17..];
        }

        if (!rest.IsEmpty)
        {
            int length = rest.SequenceEqual(" standalone=\"yes\""u8) ? 3 : rest.SequenceEqual(" standalone=\"no\""u8) ? 2 : 0;
            if (length == 0)
            {
                return false;
            }

            AddPart(place + 1, 10, length);
        }

        ref PlainXmlNode node = ref AddNode();
        node.Kind = PlainXmlKind.Declaration;
        node.Start = at + 2;
        node.End = at + close + 2;
        node.FirstAttribute = first;
        node.AttributeCount = (ushort)(_attributeCount - first);
        node.Partner = _nodeCount - 1;
        at = node.End;
        return true;

        void AddPart(int start, int nameLength, int length)
        {
            ref PlainXmlAttribute part = ref AddAttribute();
            part.NameStart = start;
            part.Name = _names.ResolveAttribute(_names.Find(_bytes.AsSpan(start, nameLength), -1));
            part.Start = start + nameLength + 2;
            part.Length = length;
            part.Flags = PlainXmlFlags.None;
        }
    }

    private bool TryReadText(ReadOnlySpan<byte> xml, ref int at, bool isOutside)
    {
        int length = xml[at..].IndexOf((byte)'<');
        if (length < 0)
        {
            length = xml.Length - at;
        }

        ReadOnlySpan<byte> text = xml.Slice(at, length);
        bool isSpace = text.IndexOfAnyExcept(" \t\r\n"u8) < 0;
        if (isOutside && !isSpace)
        {
            return false;
        }

        PlainXmlFlags flags = PlainXmlFlags.None;
        if (text.IndexOfAny(s_specialText) >= 0 && !TryInspect(text, isAttribute: false, ref flags))
        {
            return false;
        }

        ref PlainXmlNode node = ref AddNode();
        node.Kind = isSpace ? PlainXmlKind.WhiteSpace : PlainXmlKind.Text;
        node.Flags = flags;
        node.Start = at;
        at += length;
        node.End = at;
        node.AttributeCount = 0;
        node.Partner = _nodeCount - 1;
        return true;
    }

    // Looks at a value that has more than plain characters.
    private static bool TryInspect(ReadOnlySpan<byte> value, bool isAttribute, ref PlainXmlFlags flags)
    {
        for (int i = 0; i < value.Length; i++)
        {
            switch (value[i])
            {
                case (byte)'&':
                    byte character = ReferenceAt(value[i..], out int size);
                    if (character == 0)
                    {
                        return false;
                    }

                    // A writer writes an apostrophe as it is, and a quotation mark only in an attribute as a reference.
                    flags |= PlainXmlFlags.References | (character == (byte)'\'' || (character == (byte)'"' && !isAttribute) ? PlainXmlFlags.Unusual : 0);
                    i += size - 1;
                    break;
                case (byte)'>':
                    if (!isAttribute && i >= 2 && value[i - 1] == (byte)']' && value[i - 2] == (byte)']')
                    {
                        return false;
                    }

                    flags |= PlainXmlFlags.Unusual;
                    break;
                case (byte)'\r':
                    if (isAttribute || i + 1 == value.Length || value[i + 1] != (byte)'\n')
                    {
                        return false;
                    }

                    flags |= PlainXmlFlags.Returns | PlainXmlFlags.Unusual;
                    break;
                case (byte)'\t' or (byte)'\n':
                    if (isAttribute)
                    {
                        return false;
                    }

                    break;
                case < (byte)' ':
                    return false;
                default:
                    break;
            }
        }

        return true;
    }

    private bool TryReadEndTag(ReadOnlySpan<byte> xml, ref int at, ref int open)
    {
        ReadOnlySpan<byte> name = xml.Slice(_nodes[open].Start, NameLength(xml, _nodes[open].Start));
        if (!xml[at..].StartsWith(name))
        {
            return false;
        }

        int start = at;
        at += name.Length;
        PlainXmlFlags flags = PlainXmlFlags.None;
        while (at < xml.Length && xml[at] != (byte)'>')
        {
            if (!IsSpace(xml[at++]))
            {
                return false;
            }

            flags = PlainXmlFlags.Unusual;
        }

        if (at == xml.Length)
        {
            return false;
        }

        ref PlainXmlNode node = ref AddNode();
        ref PlainXmlNode partner = ref _nodes[open];
        node.Kind = PlainXmlKind.EndElement;
        node.Start = start;
        node.End = ++at;
        node.Name = partner.Name;
        node.AttributeCount = 0;
        node.Partner = open;
        node.Flags = flags | (partner.Flags & PlainXmlFlags.Declares);
        if ((partner.Flags & PlainXmlFlags.Declares) != 0)
        {
            Uncover(open);
        }

        open = partner.Partner;
        partner.Partner = _nodeCount - 1;
        return true;
    }

    private static int NameLength(ReadOnlySpan<byte> xml, int start)
    {
        // The name was checked: it ends where the tag goes on.
        int at = start;
        while (xml[at] is not ((byte)' ' or (byte)'>' or (byte)'/' or (byte)'\t' or (byte)'\n' or (byte)'\r'))
        {
            at++;
        }

        return at - start;
    }

    private bool TryReadName(ReadOnlySpan<byte> xml, ref int at, out int qualified)
    {
        // The names of a part follow each other in few ways, so that the one that came after the last name before is there most of the time.
        qualified = _names.NextAfter(_lastName);
        if (qualified >= 0 && _names.BytesOf(qualified) is var guess && guess.Length <= _maxNameLength && at + guess.Length < xml.Length
            && xml[at + guess.Length] is (byte)'=' or (byte)' ' or (byte)'>' or (byte)'/' && xml[at..].StartsWith(guess))
        {
            at += guess.Length;
            _lastName = qualified;
            return true;
        }

        qualified = -1;
        int start = at;
        int end = SkipNamePart(xml, at);
        int colon = -1;
        if (end >= 0 && end < xml.Length && xml[end] == (byte)':')
        {
            colon = end - start;
            end = SkipNamePart(xml, end + 1);
        }

        if (end < 0 || end - start > _maxNameLength)
        {
            return false;
        }

        at = end;
        qualified = _names.Find(xml[start..end], colon);
        if (qualified < 0)
        {
            return false;
        }

        _names.SetNext(_lastName, qualified);
        _lastName = qualified;
        return true;
    }

    private bool TryReadStartTag(ReadOnlySpan<byte> xml, ref int at, out bool isEmpty)
    {
        isEmpty = false;
        int start = at;
        if (!TryReadName(xml, ref at, out int name) || _names.IsDeclaration(name, out _))
        {
            return false;
        }

        int first = _attributeCount;
        PlainXmlFlags flags = PlainXmlFlags.None;
        while (true)
        {
            int space = at;
            while (at < xml.Length && IsSpace(xml[at]))
            {
                at++;
            }

            if (at >= xml.Length)
            {
                return false;
            }

            if (xml[at] == (byte)'>')
            {
                flags |= at > space ? PlainXmlFlags.Unusual : 0;
                at++;
                break;
            }

            if (xml[at] == (byte)'/')
            {
                if (at + 1 >= xml.Length || xml[at + 1] != (byte)'>')
                {
                    return false;
                }

                flags |= PlainXmlFlags.Empty | (at > space + 1 || (at > space && xml[space] != (byte)' ') ? PlainXmlFlags.Unusual : 0);
                isEmpty = true;
                at += 2;
                break;
            }

            if (at == space || !TryReadAttribute(xml, ref at, first, ref flags))
            {
                return false;
            }

            if (xml[space] != (byte)' ' || IsSpace(xml[space + 1]))
            {
                flags |= PlainXmlFlags.Unusual;
            }
        }

        if (!TryResolve(first, ref flags))
        {
            return false;
        }

        int resolved = _names.ResolveElement(name);
        if (resolved < 0)
        {
            return false;
        }

        ref PlainXmlNode node = ref AddNode();
        node.Kind = PlainXmlKind.Element;
        node.Flags = flags;
        node.Start = start;
        node.End = at;
        node.Name = resolved;
        node.FirstAttribute = first;
        node.AttributeCount = (ushort)(_attributeCount - first);
        return true;
    }

    private bool TryReadAttribute(ReadOnlySpan<byte> xml, ref int at, int first, ref PlainXmlFlags tag)
    {
        int nameStart = at;
        if (!TryReadName(xml, ref at, out int name) || at + 1 >= xml.Length || xml[at] != (byte)'=')
        {
            return false;
        }

        byte quote = xml[at + 1];
        if (quote is not ((byte)'"' or (byte)'\''))
        {
            return false;
        }

        int start = at + 2;
        ReadOnlySpan<byte> rest = xml[start..];
        int length = LengthOfValue(rest, quote);
        if (length < 0)
        {
            return false;
        }

        PlainXmlFlags flags = quote == (byte)'"' ? PlainXmlFlags.None : PlainXmlFlags.Unusual;
        if (rest[length] != quote)
        {
            length = rest.IndexOf(quote);
            if (length < 0 || rest[..length].Contains((byte)'<') || !TryInspect(rest[..length], isAttribute: true, ref flags))
            {
                return false;
            }
        }

        // The limits count characters, of which there are not more than bytes.
        if (length > _maxValueLength || _attributeCount - first >= _maxAttributes)
        {
            return false;
        }

        at = start + length + 1;
        tag |= flags & PlainXmlFlags.Unusual;
        ref PlainXmlAttribute attribute = ref AddAttribute();
        attribute.NameStart = nameStart;
        attribute.Name = name;
        attribute.Start = start;
        attribute.Length = length;
        attribute.Flags = flags;
        if (!_names.IsDeclaration(name, out int prefix))
        {
            tag |= _names.HasPrefix(name) ? PlainXmlFlags.Prefixed : 0;
            return true;
        }

        tag |= PlainXmlFlags.Declares | PlainXmlFlags.Unusual;
        return TryDeclare(prefix, rest[..length]);
    }

    // How many plain characters there are in front of the quotation mark or of something that has to be looked at. Most values have less than ten, for which a loop is quicker than the search for a set of values.
    private static int LengthOfValue(ReadOnlySpan<byte> rest, byte quote)
    {
        ReadOnlySpan<byte> classes = s_classes;
        int end = Math.Min(rest.Length, ShortValue);
        for (int i = 0; i < end; i++)
        {
            if ((classes[rest[i]] & ValueEnd) != 0 && (rest[i] is not ((byte)'"' or (byte)'\'') || rest[i] == quote))
            {
                return i;
            }
        }

        int length = rest[end..].IndexOfAny(quote == (byte)'"' ? s_doubleQuoted : s_singleQuoted);
        return length < 0 ? length : end + length;
    }

    // Makes a declaration, which holds for the names of the tag in front of it too.
    private bool TryDeclare(int prefix, ReadOnlySpan<byte> value)
    {
        if ((value.IsEmpty && prefix != 0) || _names.PrefixText(prefix) is PlainXmlNames.XmlnsPrefix or "xml" || !_names.TryGetNamespace(value, out string uri, out bool isStrict))
        {
            return false;
        }

        HasStrictNamespaces |= isStrict;
        if (_hiddenCount == _hidden.Length)
        {
            Array.Resize(ref _hidden, Math.Max(16, _hiddenCount * 2));
        }

        _hidden[_hiddenCount++] = (_nodeCount, prefix, _names.UriOf(prefix));
        _names.Declare(prefix, uri);
        return true;
    }

    // Takes the declarations of an element back, the last one first.
    private void Uncover(int node)
    {
        while (_hiddenCount > 0 && _hidden[_hiddenCount - 1].Node == node)
        {
            (_, int prefix, string? uri) = _hidden[--_hiddenCount];
            _names.Declare(prefix, uri);
        }
    }

    // Gives the names of the attributes of a tag their namespaces and looks for one that is there twice.
    private bool TryResolve(int first, ref PlainXmlFlags flags)
    {
        Span<PlainXmlAttribute> attributes = _attributes.AsSpan(first, _attributeCount - first);
        for (int i = 0; i < attributes.Length; i++)
        {
            int qualified = attributes[i].Name;
            int name = _names.ResolveAttribute(qualified);
            if (name < 0)
            {
                return false;
            }

            attributes[i].Name = name;
        }

        // A tag has a handful of attributes, so that comparing each with those before it is quickest; the framework reader has a table for the others.
        if (attributes.Length > 32)
        {
            return false;
        }

        bool isPrefixed = (flags & PlainXmlFlags.Prefixed) != 0;
        for (int i = 1; i < attributes.Length; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (attributes[i].Name == attributes[j].Name || (isPrefixed && IsSame(_names[attributes[i].Name], _names[attributes[j].Name])))
                {
                    return false;
                }
            }
        }

        return true;

        static bool IsSame(PlainXmlName left, PlainXmlName right)
        {
            return ReferenceEquals(left.NamespaceUri, right.NamespaceUri) && left.LocalName == right.LocalName;
        }
    }

    private ref PlainXmlNode AddNode()
    {
        if (_nodeCount == _nodes.Length)
        {
            _nodes = Grow(_nodes, _nodeCount, Math.Max(32, _length / 32));
        }

        return ref _nodes[_nodeCount++];
    }

    private ref PlainXmlAttribute AddAttribute()
    {
        if (_attributeCount == _attributes.Length)
        {
            _attributes = Grow(_attributes, _attributeCount, Math.Max(32, _length / 32));
        }

        return ref _attributes[_attributeCount++];
    }
}
