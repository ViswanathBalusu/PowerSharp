// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Finds which relationship identifiers the XML of a part refers to. A save needs it for content that the model keeps but does not interpret: such content names relationships by
/// identifier, so a relationship may go only when nothing names it any more.
/// </summary>
internal static class RelationshipUse
{
    private const string TransitionalNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string StrictNamespace = "http://purl.oclc.org/ooxml/officeDocument/relationships";

    private const int MaxQuotedLength = 128;

    // More identifiers than these are looked up at each quote, in one pass over the text.
    private const int MaxSearched = 16;

    /// <summary>Finds the identifiers that the attributes of a part name.</summary>
    /// <param name="context">The context that the XML is read in.</param>
    /// <param name="content">The XML.</param>
    /// <param name="partName">The name of the part.</param>
    /// <param name="ids">The identifiers to look for.</param>
    /// <param name="anyAttribute">
    /// <see langword="true"/> to count every attribute whose value is an identifier, which finds too much rather than too little; <see langword="false"/> to count the attributes of the
    /// relationships namespace only, which are certain to be references.
    /// </param>
    /// <param name="length">How many bytes the XML has, or <see langword="null"/> when a stream that cannot seek is all that is known.</param>
    /// <returns>The identifiers that are named; all of them when the XML is damaged, because then nobody can tell.</returns>
    public static HashSet<string> Find(PptxReadContext context, Stream content, string partName, HashSet<string> ids, bool anyAttribute, long? length = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(ids);
        var found = new HashSet<string>(StringComparer.Ordinal);
        if (ids.Count == 0)
        {
            return found;
        }

        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> lookup = ids.GetAlternateLookup<ReadOnlySpan<char>>();
        char[] buffer = new char[ids.Max(static id => id.Length) + 1];
        try
        {
            using XmlReader reader = context.OpenUninterpreted(content, partName, length: length);
            while (found.Count < ids.Count && reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || !reader.MoveToFirstAttribute())
                {
                    continue;
                }

                do
                {
                    if ((anyAttribute || IsRelationshipsNamespace(reader.NamespaceURI)) && lookup.TryGetValue(ReadValue(reader, buffer), out string? id))
                    {
                        _ = found.Add(id);
                    }
                }
                while (reader.MoveToNextAttribute());
            }

            return found;
        }
        catch (XmlException)
        {
            return [.. ids];
        }
    }

    /// <summary>Finds the relationship that the data part of a SmartArt names as its drawing (<c>dsp:dataModelExt/@relId</c>, [MS-ODRAWXML]).</summary>
    /// <param name="context">The context that the XML is read in.</param>
    /// <param name="data">The data part.</param>
    /// <returns>The identifier in the part that shows the SmartArt, or <see langword="null"/>.</returns>
    public static string? FindDiagramDrawing(PptxReadContext context, OpcPart data)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(data);
        try
        {
            using Stream content = data.OpenRead();
            using XmlReader reader = context.OpenUninterpreted(content, data.Name.Value);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && string.Equals(reader.LocalName, "dataModelExt", StringComparison.Ordinal))
                {
                    return reader.GetAttribute("relId");
                }
            }
        }
        catch (XmlException)
        {
            // A damaged data part names no drawing.
        }

        return null;
    }

    /// <summary>
    /// Finds the identifiers that stand between quotes somewhere in the XML of a part, without reading the XML. Any that the part names is among them, so that a part that names none, such as a slide
    /// with nothing but the relationship to its layout, need not be parsed.
    /// </summary>
    /// <param name="xml">The content of the part.</param>
    /// <param name="ids">The identifiers to look for.</param>
    /// <returns>A subset of the identifiers; all of them when the encoding or an identifier is one that a look at the bytes cannot serve.</returns>
    public static HashSet<string> FindQuoted(ReadOnlySpan<byte> xml, HashSet<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        // Not in an encoding with more than a byte for a letter, and not when a reference to a character may stand for a letter of an identifier.
        if (xml.Length < 4 || xml[0] is not ((byte)'<' or 0xEF) || xml[..4].Contains((byte)0) || xml.IndexOf("&#"u8) >= 0)
        {
            return ids;
        }

        int longest = 0;
        Span<bool> firsts = stackalloc bool[128];
        firsts.Clear();
        foreach (string id in ids)
        {
            if (id.Length is 0 or > MaxQuotedLength || id.AsSpan().ContainsAnyExceptInRange('!', '~') || id.AsSpan().ContainsAny("&<\"'"))
            {
                return ids;
            }

            longest = Math.Max(longest, id.Length);
            firsts[id[0]] = true;
        }

        var found = new HashSet<string>(StringComparer.Ordinal);
        if (ids.Count <= MaxSearched)
        {
            foreach (string id in ids)
            {
                if (IsQuoted(xml, id))
                {
                    _ = found.Add(id);
                }
            }

            return found;
        }

        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> lookup = ids.GetAlternateLookup<ReadOnlySpan<char>>();
        Span<char> text = stackalloc char[MaxQuotedLength];
        for (int quote = xml.IndexOfAny((byte)'"', (byte)'\''); quote >= 0 && found.Count < ids.Count; quote = xml.IndexOfAny((byte)'"', (byte)'\''))
        {
            byte mark = xml[quote];
            xml = xml[(quote + 1)..];
            if (xml.IsEmpty || xml[0] >= firsts.Length || !firsts[xml[0]])
            {
                continue;
            }

            int length = xml[..Math.Min(xml.Length, longest + 1)].IndexOf(mark);
            if (length > 0 && Encoding.Latin1.GetChars(xml[..length], text) == length && lookup.TryGetValue(text[..length], out string? id))
            {
                _ = found.Add(id);
            }
        }

        return found;
    }

    /// <summary>Tells whether attributes of well-formed XML have all the identifiers as their values, as far as the bytes alone show it. It takes a small part of the time that <see cref="Find"/> takes.</summary>
    /// <param name="xml">The XML.</param>
    /// <param name="ids">The identifiers.</param>
    /// <returns><see langword="true"/> when <see cref="Find"/> would find them all; <see langword="false"/> when one is missing or when only a parser can tell.</returns>
    public static bool AreAllNamed(ReadOnlySpan<byte> xml, HashSet<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return true;
        }

        // A comment, a CDATA section and a processing instruction can have what looks like a tag. The XML declaration is at the start.
        if (ids.Count > MaxSearched || xml.Length < 8 || xml[0] != (byte)'<' || xml[..4].Contains((byte)0) || xml.IndexOf("<!"u8) >= 0 || xml[2..].IndexOf("<?"u8) >= 0)
        {
            return false;
        }

        foreach (string id in ids)
        {
            if (id.Length is 0 or > MaxQuotedLength || !id.All(char.IsAsciiLetterOrDigit) || !IsValue(xml, id))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValue(ReadOnlySpan<byte> xml, string id)
    {
        Span<byte> value = stackalloc byte[MaxQuotedLength + 3];
        value[0] = (byte)'=';
        value[1] = (byte)'"';
        int length = Encoding.ASCII.GetBytes(id, value[2..]) + 2;
        value[length++] = (byte)'"';
        value = value[..length];
        int start = 0;
        for (int at = xml.IndexOf(value); at >= 0; at = xml[start..].IndexOf(value))
        {
            // The first quote opens a value when it is in a tag, behind values that are all closed.
            at += start;
            int bracket = xml[..at].LastIndexOfAny((byte)'<', (byte)'>');
            if (bracket >= 0 && xml[bracket] == (byte)'<')
            {
                ReadOnlySpan<byte> tag = xml[bracket..at];
                if (!tag.Contains((byte)'\'') && tag.Count((byte)'"') % 2 == 0)
                {
                    return true;
                }
            }

            start = at + 1;
        }

        return false;
    }

    // The search for a whole identifier passes over many bytes at a time, unlike that for the quotes.
    private static bool IsQuoted(ReadOnlySpan<byte> xml, string id)
    {
        Span<byte> name = stackalloc byte[MaxQuotedLength];
        name = name[..Encoding.ASCII.GetBytes(id, name)];
        for (int at = xml.IndexOf(name); at >= 0; at = xml.IndexOf(name))
        {
            int end = at + name.Length;
            if (at > 0 && end < xml.Length && xml[at - 1] is (byte)'"' or (byte)'\'' && xml[end] == xml[at - 1])
            {
                return true;
            }

            xml = xml[(at + 1)..];
        }

        return false;
    }

    // The value of the attribute as far as it goes into the buffer, which has room for one character more than the longest identifier. A part has thousands of attributes, so none becomes a string.
    private static ReadOnlySpan<char> ReadValue(XmlReader reader, char[] buffer)
    {
        if (!reader.CanReadValueChunk)
        {
            return reader.Value;
        }

        int length = 0;
        while (length < buffer.Length && reader.ReadValueChunk(buffer, length, buffer.Length - length) is > 0 and int read)
        {
            length += read;
        }

        return buffer.AsSpan(0, length);
    }

    private static bool IsRelationshipsNamespace(string namespaceUri)
    {
        return string.Equals(namespaceUri, TransitionalNamespace, StringComparison.Ordinal) || string.Equals(namespaceUri, StrictNamespace, StringComparison.Ordinal);
    }
}
