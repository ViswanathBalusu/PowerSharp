// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// The FDSelect structure of a CID-keyed CFF font (Adobe Technical Note #5176, section 19 "FDSelect"): the Font DICT, and with it the
/// Private DICT and local subroutines, of every glyph (chapter 12 FR-LYT-013). Formats 0 and 3 are read; format 4 belongs to CFF2.
/// </summary>
/// <remarks>
/// The selection is expanded into one byte per glyph, which is bounded by the glyph count of the CharStrings INDEX. The object is
/// immutable and thread-safe.
/// </remarks>
internal sealed class CffFdSelect
{
    private readonly byte[] _fontDicts;

    private CffFdSelect(byte[] fontDicts, int format)
    {
        _fontDicts = fontDicts;
        Format = format;
    }

    /// <summary>Gets the format, 0 or 3; -1 for the fallback that selects Font DICT 0 for every glyph.</summary>
    public int Format { get; }

    /// <summary>Makes the selection that gives every glyph Font DICT 0, used when FDSelect is broken.</summary>
    /// <param name="glyphCount">The glyph count.</param>
    /// <returns>The selection.</returns>
    public static CffFdSelect AllZero(int glyphCount)
    {
        return new CffFdSelect(new byte[glyphCount], -1);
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
        select = null;
        if (offset < 0 || offset >= data.Length)
        {
            fault = "FDSelect lies outside the CFF data.";
            return false;
        }

        var reader = new FontDataReader(data);
        reader.Seek(offset);
        int format = reader.ReadByte();
        byte[] fontDicts = new byte[glyphCount];
        if (format == 0)
        {
            ReadOnlySpan<byte> values = reader.ReadBytes(glyphCount);
            if (reader.IsFaulted)
            {
                fault = "The format 0 FDSelect is shorter than the glyph count.";
                return false;
            }

            values.CopyTo(fontDicts);
        }
        else if (format == 3)
        {
            int rangeCount = reader.ReadUInt16();
            if (!reader.CheckCount(rangeCount, 3) || rangeCount == 0)
            {
                fault = "The format 3 FDSelect has no ranges or more ranges than its data holds.";
                return false;
            }

            int first = reader.ReadUInt16();
            if (first != 0)
            {
                fault = "The first range of FDSelect does not start at glyph 0.";
                return false;
            }

            for (int r = 0; r < rangeCount; r++)
            {
                byte fd = reader.ReadByte();
                int next = reader.ReadUInt16();
                if (reader.IsFaulted || next <= first)
                {
                    fault = "The ranges of FDSelect are not in increasing order or the sentinel is missing.";
                    return false;
                }

                int end = Math.Min(next, glyphCount);
                fontDicts.AsSpan(Math.Min(first, glyphCount), end - Math.Min(first, glyphCount)).Fill(fd);
                first = next;
            }

            if (first < glyphCount)
            {
                fault = "The ranges of FDSelect end before the last glyph.";
                return false;
            }
        }
        else
        {
            fault = "FDSelect has an unknown format.";
            return false;
        }

        foreach (byte fd in fontDicts)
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

    /// <summary>Gets the Font DICT of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The index of the Font DICT in the FDArray; 0 for a glyph ID outside the font.</returns>
    public int GetFontDict(int glyphId)
    {
        return (uint)glyphId < (uint)_fontDicts.Length ? _fontDicts[glyphId] : 0;
    }
}
