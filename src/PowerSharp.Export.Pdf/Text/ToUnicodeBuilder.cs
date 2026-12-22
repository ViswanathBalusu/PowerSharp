// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Export.Pdf.Fonts;

namespace PowerSharp.Export.Pdf.Text;

/// <summary>
/// Collects the text of the glyphs of every embedded font and writes the ToUnicode CMaps (spec 27 section 6.9, FR-PDF-189, FR-PDF-190).
/// </summary>
/// <remarks>
/// The first text of a glyph wins. The text that a glyph has as the first of several glyphs of a cluster gives way to the text that it has alone:
/// such a cluster always has an ActualText span, and "e" with a combining accent must not make every other "e" of the document an exception.
/// </remarks>
internal sealed class ToUnicodeBuilder
{
    /// <summary>The most entries of one <c>bfchar</c> or <c>bfrange</c> block.</summary>
    public const int MaxBlockEntries = 100;

    // A bfchar value holds at most 512 bytes; longer text has an ActualText span.
    private const int MaxTextLength = 256;

    private readonly Dictionary<PdfFont, FontMap> _maps = [];

    /// <summary>Maps a glyph that stands alone for a text.</summary>
    /// <param name="font">The font.</param>
    /// <param name="glyph">The glyph.</param>
    /// <param name="text">The text, not empty.</param>
    /// <returns>Whether the CMap gives this text for the glyph; otherwise the use needs an ActualText span.</returns>
    public bool Map(PdfFont font, ushort glyph, string text)
    {
        if (text.Length > MaxTextLength)
        {
            MapWeakly(font, glyph, text[..1]);
            return false;
        }

        Dictionary<ushort, string> map = GetMap(font).Strong;
        if (map.TryGetValue(glyph, out string? known))
        {
            return string.Equals(known, text, StringComparison.Ordinal);
        }

        map.Add(glyph, text);
        return true;
    }

    /// <summary>Maps a glyph whose use has an ActualText span, unless the glyph has a text already.</summary>
    /// <param name="font">The font.</param>
    /// <param name="glyph">The glyph.</param>
    /// <param name="text">The text, not empty.</param>
    public void MapWeakly(PdfFont font, ushort glyph, string text)
    {
        if (text.Length <= MaxTextLength)
        {
            _ = GetMap(font).Weak.TryAdd(glyph, text);
        }
    }

    /// <summary>Gets the text of a glyph.</summary>
    /// <param name="font">The font.</param>
    /// <param name="glyph">The glyph.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public string? GetText(PdfFont font, ushort glyph)
    {
        return _maps.TryGetValue(font, out FontMap? map) ? map.Strong.GetValueOrDefault(glyph) ?? map.Weak.GetValueOrDefault(glyph) : null;
    }

    /// <summary>Writes the CMap of a font.</summary>
    /// <param name="font">The font.</param>
    /// <returns>The CMap, or empty when no glyph of the font has a text.</returns>
    public ReadOnlyMemory<byte> Build(PdfFont font)
    {
        if (!_maps.TryGetValue(font, out FontMap? map))
        {
            return default;
        }

        var entries = new SortedDictionary<ushort, string>(map.Weak);
        foreach ((ushort glyph, string text) in map.Strong)
        {
            entries[glyph] = text;
        }

        return Write(entries);
    }

    /// <summary>Writes a CMap.</summary>
    /// <param name="entries">The text of each code.</param>
    /// <returns>The CMap.</returns>
    public static ReadOnlyMemory<byte> Write(SortedDictionary<ushort, string> entries)
    {
        var ranges = new List<(ushort First, ushort Last, string Text)>();
        foreach ((ushort code, string text) in entries)
        {
            if (ranges.Count > 0 && ranges[^1] is var last && Continues(last.First, last.Last, last.Text, code, text))
            {
                ranges[^1] = last with { Last = code };
            }
            else
            {
                ranges.Add((code, code, text));
            }
        }

        var output = new StringBuilder(512);
        _ = output.Append("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n")
            .Append("/CIDSystemInfo <</Registry(Adobe)/Ordering(UCS)/Supplement 0>> def\n")
            .Append("/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n")
            .Append("1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
        WriteBlocks(output, ranges.FindAll(static range => range.First != range.Last), "bfrange");
        WriteBlocks(output, ranges.FindAll(static range => range.First == range.Last), "bfchar");
        _ = output.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        return Encoding.ASCII.GetBytes(output.ToString());
    }

    // ISO 32000-2 section 9.10.3: only the last byte of the code and of the value may change within a range.
    private static bool Continues(ushort first, ushort last, string start, ushort code, string text)
    {
        if (code != last + 1 || first >> 8 != code >> 8 || text.Length != start.Length || CodePoints(start) != 1)
        {
            return false;
        }

        int value = start[^1] + (code - first);
        return value == text[^1] && value >> 8 == start[^1] >> 8 && text.AsSpan(0, text.Length - 1).SequenceEqual(start.AsSpan(0, start.Length - 1));
    }

    private static int CodePoints(string text)
    {
        return text.Length == 2 && char.IsSurrogatePair(text, 0) ? 1 : text.Length;
    }

    private static void WriteBlocks(StringBuilder output, List<(ushort First, ushort Last, string Text)> entries, string kind)
    {
        for (int start = 0; start < entries.Count; start += MaxBlockEntries)
        {
            int count = Math.Min(MaxBlockEntries, entries.Count - start);
            _ = output.Append(count.ToString(CultureInfo.InvariantCulture)).Append(" begin").Append(kind).Append('\n');
            for (int i = start; i < start + count; i++)
            {
                (ushort first, ushort last, string text) = entries[i];
                _ = output.Append('<').Append(first.ToString("X4", CultureInfo.InvariantCulture)).Append("> ");
                if (last != first)
                {
                    _ = output.Append('<').Append(last.ToString("X4", CultureInfo.InvariantCulture)).Append("> ");
                }

                _ = output.Append('<');
                foreach (char unit in text)
                {
                    _ = output.Append(((int)unit).ToString("X4", CultureInfo.InvariantCulture));
                }

                _ = output.Append(">\n");
            }

            _ = output.Append("end").Append(kind).Append('\n');
        }
    }

    private FontMap GetMap(PdfFont font)
    {
        if (!_maps.TryGetValue(font, out FontMap? map))
        {
            map = new FontMap();
            _maps.Add(font, map);
        }

        return map;
    }

    private sealed class FontMap
    {
        public Dictionary<ushort, string> Strong { get; } = [];

        public Dictionary<ushort, string> Weak { get; } = [];
    }
}
