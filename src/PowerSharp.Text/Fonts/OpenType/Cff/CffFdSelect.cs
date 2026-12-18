// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// The FDSelect structure of a CID-keyed CFF font (Adobe Technical Note #5176, section 19 "FDSelect") or of a <c>CFF2</c> table
/// (OpenType 1.9.1, "CFF2", "FDSelect"): the Font DICT, and with it the Private DICT and local subroutines, of every glyph (chapter 12
/// FR-LYT-013, FR-LYT-015). Formats 0 and 3 are read for both; format 4, with 32-bit glyph IDs and 16-bit Font DICT numbers, for
/// <c>CFF2</c> only.
/// </summary>
/// <remarks>
/// The selection is expanded into one 16-bit value per glyph, which is bounded by the glyph count of the CharStrings INDEX. The object is
/// immutable and thread-safe.
/// </remarks>
internal sealed class CffFdSelect
{
    private readonly ushort[] _fontDicts;

    private CffFdSelect(ushort[] fontDicts, int format)
    {
        _fontDicts = fontDicts;
        Format = format;
    }

    /// <summary>Gets the format, 0, 3 or 4; -1 for the fallback that selects Font DICT 0 for every glyph.</summary>
    public int Format { get; }

    /// <summary>Makes the selection that gives every glyph Font DICT 0, used when FDSelect is broken.</summary>
    /// <param name="glyphCount">The glyph count.</param>
    /// <returns>The selection.</returns>
    public static CffFdSelect AllZero(int glyphCount)
    {
        return new CffFdSelect(new ushort[glyphCount], -1);
    }

    /// <summary>Reads FDSelect of format 0 or 3.</summary>
    /// <param name="data">The CFF data.</param>
    /// <param name="offset">The offset of FDSelect in the CFF data.</param>
    /// <param name="glyphCount">The glyph count of the CharStrings INDEX.</param>
    /// <param name="fontDictCount">The number of Font DICTs of the FDArray.</param>
    /// <param name="select">The selection, or <see langword="null"/> when it is broken.</param>
    /// <param name="fault">What is wrong, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when FDSelect is sound.</returns>
    public static bool TryParse(ReadOnlySpan<byte> data, long offset, int glyphCount, int fontDictCount, out CffFdSelect? select, out string? fault)
    {
        return TryParseSelect(data, offset, glyphCount, fontDictCount, cff2: false, out select, out fault);
    }

    /// <summary>Reads FDSelect of a <c>CFF2</c> table: format 0, 3 or 4.</summary>
    /// <param name="data">The <c>CFF2</c> table.</param>
    /// <param name="offset">The offset of FDSelect in the table.</param>
    /// <param name="glyphCount">The glyph count of the CharStrings INDEX.</param>
    /// <param name="fontDictCount">The number of Font DICTs of the FDArray.</param>
    /// <param name="select">The selection, or <see langword="null"/> when it is broken.</param>
    /// <param name="fault">What is wrong, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when FDSelect is sound.</returns>
    public static bool TryParseCff2(ReadOnlySpan<byte> data, long offset, int glyphCount, int fontDictCount, out CffFdSelect? select, out string? fault)
    {
        return TryParseSelect(data, offset, glyphCount, fontDictCount, cff2: true, out select, out fault);
    }

    /// <summary>Gets the Font DICT of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The index of the Font DICT in the FDArray; 0 for a glyph ID outside the font.</returns>
    public int GetFontDict(int glyphId)
    {
        return (uint)glyphId < (uint)_fontDicts.Length ? _fontDicts[glyphId] : 0;
    }

    private static bool TryParseSelect(ReadOnlySpan<byte> data, long offset, int glyphCount, int fontDictCount, bool cff2, out CffFdSelect? select, out string? fault)
    {
        select = null;
        if (offset < 0 || offset >= data.Length)
        {
            fault = "FDSelect lies outside the CFF data.";
            return false;
        }

        var reader = new FontDataReader(data);
        reader.Seek(offset);
        int format = reader.ReadByte();
        ushort[] fontDicts = new ushort[glyphCount];
        if (format == 0)
        {
            ReadOnlySpan<byte> values = reader.ReadBytes(glyphCount);
            if (reader.IsFaulted)
            {
                fault = "The format 0 FDSelect is shorter than the glyph count.";
                return false;
            }

            for (int i = 0; i < values.Length; i++)
            {
                fontDicts[i] = values[i];
            }
        }
        else if (format == 3 || (format == 4 && cff2))
        {
            fault = ReadRanges(ref reader, format == 4, fontDicts);
            if (fault is not null)
            {
                return false;
            }
        }
        else
        {
            fault = "FDSelect has an unknown format.";
            return false;
        }

        foreach (ushort fd in fontDicts)
        {
            if (fd >= fontDictCount)
            {
                fault = "FDSelect selects a Font DICT that the FDArray does not have.";
                return false;
            }
        }

        select = new CffFdSelect(fontDicts, format);
        fault = null;
        return true;
    }

    // Format 3: uint16 range count, ranges of (uint16 first, uint8 fd), uint16 sentinel. Format 4: uint32 count, (uint32, uint16), uint32.
    private static string? ReadRanges(ref FontDataReader reader, bool wide, ushort[] fontDicts)
    {
        int glyphCount = fontDicts.Length;
        long rangeCount = wide ? reader.ReadUInt32() : reader.ReadUInt16();
        if (rangeCount == 0 || !reader.CheckCount(rangeCount, wide ? 6 : 3))
        {
            return "The format " + (wide ? "4" : "3") + " FDSelect has no ranges or more ranges than its data holds.";
        }

        long first = wide ? reader.ReadUInt32() : reader.ReadUInt16();
        if (first != 0)
        {
            return "The first range of FDSelect does not start at glyph 0.";
        }

        for (long r = 0; r < rangeCount; r++)
        {
            ushort fd = wide ? reader.ReadUInt16() : reader.ReadByte();
            long next = wide ? reader.ReadUInt32() : reader.ReadUInt16();
            if (reader.IsFaulted || next <= first)
            {
                return "The ranges of FDSelect are not in increasing order or the sentinel is missing.";
            }

            int from = (int)Math.Min(first, glyphCount);
            int end = (int)Math.Min(next, glyphCount);
            fontDicts.AsSpan(from, end - from).Fill(fd);
            first = next;
        }

        return first < glyphCount ? "The ranges of FDSelect end before the last glyph." : null;
    }
}
