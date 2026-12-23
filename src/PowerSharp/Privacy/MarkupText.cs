// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives;

namespace PowerSharp.Privacy;

/// <summary>
/// The texts of an XML document or fragment: attribute values and element contents without their entities, with the way back to the characters of the document, so that a text can be masked and everything else stays as it is, character for character.
/// </summary>
/// <remarks>
/// It is a lexer and no reader: it knows no DTD and resolves nothing, takes a fragment without its namespace declarations, and runs once over the text. The texts of the runs of a paragraph (<c>p</c>, <c>si</c>, <c>is</c>) are joined, because a number
/// or an address can be split over them.
/// </remarks>
internal sealed class MarkupText
{
    private static readonly string[] s_spokenAttributes = ["descr", "title", "name", "tooltip", "display", "displayName", "alt", "label", "userName", "text"];
    private static readonly SearchValues<char> s_numeric = SearchValues.Create("0123456789 .,;-+eE\t\r\n");
    private readonly string _markup;
    private readonly List<(int Start, int Length, string Text)> _edits = [];

    private MarkupText(string markup)
    {
        _markup = markup;
    }

    /// <summary>Gets the texts.</summary>
    public List<MarkupSegment> Segments { get; } = [];

    /// <summary>Gets whether the whole markup was understood.</summary>
    public bool IsComplete { get; private set; } = true;

    /// <summary>Reads markup.</summary>
    /// <param name="markup">The document or fragment.</param>
    /// <param name="isValue">Whether it is one attribute value instead.</param>
    /// <param name="hasLinks">Whether it is a relationships part, whose targets are links.</param>
    public static MarkupText Read(string markup, bool isValue = false, bool hasLinks = false)
    {
        var result = new MarkupText(markup);
        if (isValue)
        {
            result.AddValue("title", 0, markup.Length, isLink: false);
        }
        else
        {
            result.Read(hasLinks);
        }

        return result;
    }

    /// <summary>Reads a link target as it stands in the model: without entities, with percent-encoded characters.</summary>
    /// <param name="address">The target.</param>
    public static MarkupText ReadAddress(string address)
    {
        var result = new MarkupText(address);
        var segment = new MarkupSegment(result) { IsAddress = true };
        result.Append(segment, 0, address.Length, isRaw: true, isLink: true);
        if (!segment.IsEmpty)
        {
            result.Segments.Add(segment);
        }

        return result;
    }

    /// <summary>Gives the markup with the masked texts.</summary>
    public string Write()
    {
        if (_edits.Count == 0)
        {
            return _markup;
        }

        _edits.Sort(static (left, right) => left.Start.CompareTo(right.Start));
        var builder = new StringBuilder(_markup.Length);
        int from = 0;
        foreach ((int start, int length, string text) in _edits)
        {
            builder.Append(_markup, from, start - from).Append(text);
            from = start + length;
        }

        return builder.Append(_markup, from, _markup.Length - from).ToString();
    }

    /// <summary>Gives the place of a character of the old markup in the new one. It must not lie in a masked text.</summary>
    public int Map(int offset)
    {
        int moved = offset;
        foreach ((int start, int length, string text) in _edits)
        {
            if (start < offset)
            {
                moved += text.Length - length;
            }
        }

        return moved;
    }

    internal void Replace(int start, int length, string text)
    {
        _edits.Add((start, length, new StringBuilder(text).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&apos;").ToString()));
    }

    private void Read(bool hasLinks)
    {
        var open = new Stack<(string Name, bool IsText)>();
        MarkupSegment? block = null;
        int blockDepth = -1;
        string? cellType = null;
        int i = 0;
        while (i < _markup.Length)
        {
            if (_markup[i] != '<')
            {
                int end = _markup.IndexOf('<', i);
                end = end < 0 ? _markup.Length : end;
                AddText(open, block, cellType, i, end, isRaw: false);
                i = end;
                continue;
            }

            if (Starts(i, "<!--"))
            {
                int end = Find("-->", i + 4);
                if (end < 0)
                {
                    return;
                }

                AddRaw(i + 4, end - 3);
                i = end;
            }
            else if (Starts(i, "<![CDATA["))
            {
                int end = Find("]]>", i + 9);
                if (end < 0)
                {
                    return;
                }

                AddText(open, block, cellType, i + 9, end - 3, isRaw: true);
                i = end;
            }
            else if (Starts(i, "<?"))
            {
                int end = Find("?>", i + 2);
                if (end < 0)
                {
                    return;
                }

                AddRaw(i + 2, end - 2);
                i = end;
            }
            else if (Starts(i, "<!"))
            {
                // A document type can hold entities, whose texts would be missed.
                IsComplete = false;
                return;
            }
            else if (Starts(i, "</"))
            {
                int end = Find(">", i + 2);
                if (end < 0)
                {
                    return;
                }

                if (open.Count > 0)
                {
                    _ = open.Pop();
                }

                if (open.Count <= blockDepth)
                {
                    block = null;
                    blockDepth = -1;
                }

                i = end;
            }
            else
            {
                int nameEnd = i + 1;
                while (nameEnd < _markup.Length && !char.IsWhiteSpace(_markup[nameEnd]) && _markup[nameEnd] is not ('>' or '/'))
                {
                    nameEnd++;
                }

                string name = LocalName(_markup.AsSpan(i + 1, nameEnd - i - 1));
                i = ReadAttributes(name, nameEnd, hasLinks, ref cellType, out bool isEmpty);
                if (i < 0)
                {
                    IsComplete = false;
                    return;
                }

                if (block is not null && name is "br" or "tab" or "cr")
                {
                    block?.Break();
                }

                if (isEmpty)
                {
                    continue;
                }

                if (name is "p" or "si" or "is")
                {
                    block = new MarkupSegment(this);
                    blockDepth = open.Count;
                    Segments.Add(block);
                }

                open.Push((name, name is "t" or "delText" or "instrText" or "text" or "rPr"));
            }
        }

        Segments.RemoveAll(static segment => segment.IsEmpty);
    }

    private int ReadAttributes(string element, int i, bool hasLinks, ref string? cellType, out bool isEmpty)
    {
        isEmpty = false;
        if (element == "c")
        {
            cellType = null;
        }

        while (i < _markup.Length)
        {
            char c = _markup[i];
            if (c == '>')
            {
                return i + 1;
            }

            if (c == '/' || char.IsWhiteSpace(c))
            {
                isEmpty = c == '/';
                i++;
                continue;
            }

            isEmpty = false;
            int equals = _markup.IndexOf('=', i);
            if (equals < 0)
            {
                return -1;
            }

            int quote = equals + 1;
            while (quote < _markup.Length && char.IsWhiteSpace(_markup[quote]))
            {
                quote++;
            }

            int close = quote < _markup.Length && _markup[quote] is '"' or '\'' ? _markup.IndexOf(_markup[quote], quote + 1) : -1;
            if (close < 0)
            {
                return -1;
            }

            ReadOnlySpan<char> full = _markup.AsSpan(i, equals - i).Trim();
            if (!full.StartsWith("xmlns", StringComparison.Ordinal))
            {
                string name = LocalName(full);
                if (element == "c" && name == "t")
                {
                    cellType = _markup[(quote + 1)..close];
                }

                AddValue(name, quote + 1, close, hasLinks && name == "Target");
            }

            i = close + 1;
        }

        return -1;
    }

    private void AddValue(string name, int start, int end, bool isLink)
    {
        ReadOnlySpan<char> value = _markup.AsSpan(start, end - start);
        isLink = isLink || value.Contains("://", StringComparison.Ordinal) || value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || value.StartsWith("tel:", StringComparison.OrdinalIgnoreCase);

        // Coordinates, identifiers and sizes are numbers that some check digits fit by chance.
        if (value.IsEmpty || (!isLink && IsNumeric(value) && !s_spokenAttributes.Contains(name, StringComparer.Ordinal)))
        {
            return;
        }

        var segment = new MarkupSegment(this) { IsAddress = isLink };
        Append(segment, start, end, isRaw: false, isLink);
        Segments.Add(segment);
    }

    private void AddRaw(int start, int end)
    {
        if (end > start)
        {
            var segment = new MarkupSegment(this);
            Append(segment, start, end, isRaw: true, isLink: false);
            Segments.Add(segment);
        }
    }

    private void AddText(Stack<(string Name, bool IsText)> open, MarkupSegment? block, string? cellType, int start, int end, bool isRaw)
    {
        bool isText = open.TryPeek(out (string Name, bool IsText) parent) && parent.IsText;
        ReadOnlySpan<char> text = _markup.AsSpan(start, end - start);
        if (!isText && text.IsWhiteSpace())
        {
            return;
        }

        if (block is not null)
        {
            Append(block, start, end, isRaw, isLink: false);
            return;
        }

        // The value of a cell and of a point is a number unless the cell says otherwise.
        var segment = new MarkupSegment(this) { IsNumber = parent.Name == "v" && cellType is not ("str" or "inlineStr") && IsNumeric(text) };
        Append(segment, start, end, isRaw, isLink: false);
        Segments.Add(segment);
    }

    private void Append(MarkupSegment segment, int start, int end, bool isRaw, bool isLink)
    {
        int plain = start;
        int i = start;
        while (i < end)
        {
            char c = _markup[i];
            if (c == '&' && !isRaw)
            {
                int semicolon = _markup.AsSpan(i, Math.Min(end - i, 12)).IndexOf(';');
                if (semicolon > 1 && Decode(_markup.AsSpan(i + 1, semicolon - 1)) is { } decoded)
                {
                    segment.Append(_markup.AsSpan(plain, i - plain), plain);
                    segment.Append(decoded, i, semicolon + 1);
                    i += semicolon + 1;
                    plain = i;
                    continue;
                }
            }
            else if (c == '%' && isLink && i + 2 < end && int.TryParse(_markup.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int octet) && octet is > 0x1F and < 0x7F)
            {
                segment.Append(_markup.AsSpan(plain, i - plain), plain);
                segment.Append(((char)octet).ToString(), i, 3);
                i += 3;
                plain = i;
                continue;
            }

            i++;
        }

        segment.Append(_markup.AsSpan(plain, end - plain), plain);
    }

    private static string? Decode(ReadOnlySpan<char> entity)
    {
        switch (entity)
        {
            case "amp":
                return "&";
            case "lt":
                return "<";
            case "gt":
                return ">";
            case "quot":
                return "\"";
            case "apos":
                return "'";
            default:
                break;
        }

        if (entity[0] != '#')
        {
            return null;
        }

        bool isHex = entity.Length > 1 && entity[1] is 'x' or 'X';
        return int.TryParse(entity[(isHex ? 2 : 1)..], isHex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out int code) && Rune.IsValid(code) ? new Rune(code).ToString() : null;
    }

    private static bool IsNumeric(ReadOnlySpan<char> value)
    {
        return !value.ContainsAnyExcept(s_numeric);
    }

    private bool Starts(int at, string text)
    {
        return _markup.AsSpan(at).StartsWith(text, StringComparison.Ordinal);
    }

    private int Find(string text, int from)
    {
        int found = from <= _markup.Length ? _markup.IndexOf(text, from, StringComparison.Ordinal) : -1;
        IsComplete &= found >= 0;
        return found < 0 ? -1 : found + text.Length;
    }

    private static string LocalName(ReadOnlySpan<char> name)
    {
        return name[(name.LastIndexOf(':') + 1)..].ToString();
    }
}

/// <summary>A text of a <see cref="MarkupText"/>.</summary>
internal sealed class MarkupSegment(MarkupText owner)
{
    private readonly StringBuilder _text = new();

    // Where the pieces come from. The characters of a piece of equal length stand one for one.
    private readonly List<(int Start, int Length, int Source, int SourceLength)> _pieces = [];

    public string Text => _text.ToString();

    public bool IsEmpty => _pieces.Count == 0;

    /// <summary>Gets whether the text is a link target.</summary>
    public bool IsAddress { get; init; }

    /// <summary>Gets whether the text is a number, which cannot hold a mask.</summary>
    public bool IsNumber { get; init; }

    public void Append(ReadOnlySpan<char> text, int source)
    {
        if (!text.IsEmpty)
        {
            _pieces.Add((_text.Length, text.Length, source, text.Length));
            _text.Append(text);
        }
    }

    public void Append(string text, int source, int sourceLength)
    {
        _pieces.Add((_text.Length, text.Length, source, sourceLength));
        _text.Append(text);
    }

    public void Break()
    {
        _text.Append('\n');
    }

    public void Mask(int start, int end, MaskWriter mask)
    {
        bool isFirst = true;
        int source = -1;
        int sourceEnd = -1;
        int length = 0;
        foreach ((int pieceStart, int pieceLength, int pieceSource, int pieceSourceLength) in _pieces)
        {
            int from = Math.Max(start, pieceStart);
            int to = Math.Min(end, pieceStart + pieceLength);
            if (from >= to)
            {
                continue;
            }

            // An entity that a match covers in part goes as a whole.
            bool isPlain = pieceLength == pieceSourceLength;
            int at = isPlain ? pieceSource + from - pieceStart : pieceSource;
            int stop = isPlain ? pieceSource + to - pieceStart : pieceSource + pieceSourceLength;
            if (at != sourceEnd)
            {
                Flush();
                source = at;
                length = 0;
            }

            sourceEnd = stop;
            length += to - from;
        }

        Flush();

        void Flush()
        {
            if (source >= 0)
            {
                owner.Replace(source, sourceEnd - source, mask.Write(length, isFirst, IsAddress));
                isFirst = false;
            }
        }
    }
}

/// <summary>A text of markup.</summary>
internal sealed class MarkupTextSource : TextSource
{
    private readonly MarkupSegment _segment;

    public MarkupTextSource(PiiPlace place, ElementRef? reference, string? partName, MarkupSegment segment, RedactionUnit unit)
        : base(place, reference, partName, segment.Text)
    {
        _segment = segment;
        Unit = unit;
        Blocked = segment.IsNumber ? PiiNotCoveredReason.Number : null;
    }

    public override bool Apply(IReadOnlyList<(int Start, int End)> ranges, MaskWriter mask)
    {
        foreach ((int start, int end) in ranges)
        {
            _segment.Mask(start, end, mask);
        }

        Unit!.IsChanged = true;
        return true;
    }
}

/// <summary>Markup that is written back as a whole.</summary>
internal sealed class MarkupUnit(MarkupText markup, Func<MarkupText, bool> commit) : RedactionUnit
{
    public override bool Commit()
    {
        return commit(markup);
    }
}

/// <summary>The bytes of an XML part as text, and back.</summary>
internal static class MarkupBytes
{
    private static readonly UTF8Encoding s_utf8 = new(false, true);
    private static readonly UTF8Encoding s_utf8WithMark = new(true, true);

    public static bool TryRead(ReadOnlySpan<byte> bytes, out string text, out Encoding encoding)
    {
        encoding = bytes switch
        {
            [0xEF, 0xBB, 0xBF, ..] => s_utf8WithMark,
            [0xFF, 0xFE, ..] or [(byte)'<', 0, ..] => new UnicodeEncoding(false, bytes[0] == 0xFF, true),
            [0xFE, 0xFF, ..] or [0, (byte)'<', ..] => new UnicodeEncoding(true, bytes[0] == 0xFE, true),
            _ => s_utf8,
        };
        text = string.Empty;
        try
        {
            text = encoding.GetString(bytes[encoding.Preamble.Length..]);
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        if (encoding is not UTF8Encoding || !text.StartsWith("<?xml", StringComparison.Ordinal))
        {
            return true;
        }

        // Another declared encoding whose bytes happen to be UTF-8.
        ReadOnlySpan<char> declaration = text.AsSpan(0, Math.Min(text.Length, 200));
        int end = declaration.IndexOf("?>", StringComparison.Ordinal);
        int at = declaration.IndexOf("encoding", StringComparison.Ordinal);
        return at < 0 || end < at || declaration[at..end].Contains("utf-8", StringComparison.OrdinalIgnoreCase);
    }

    public static byte[] Write(string text, Encoding encoding)
    {
        return [.. encoding.Preamble, .. encoding.GetBytes(text)];
    }
}
