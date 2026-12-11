// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// One <c>cmap</c> subtable that maps character codes to glyph IDs (OpenType 1.9.1, "cmap"; chapter 12 section 4.1, FR-LYT-010): the
/// formats 0, 4, 6, 10, 12 and 13. Formats 2 and 8 are not read; format 14 maps variation sequences and is <see cref="CmapVariationSubtable"/>.
/// </summary>
/// <remarks>
/// <para>
/// A subtable is validated when it is parsed, so that a lookup does only bounds-safe reads and runs in O(1) (formats 0, 6, 10) or
/// O(log n) (formats 4, 12, 13). Faults are repaired by skipping the part that is malformed (PS1202, FR-LYT-024): a segment of
/// format 4 whose range is reversed, unordered or whose glyph array lies outside the subtable, and a group of format 12 or 13 that
/// is reversed, overlaps an earlier group, reaches past U+10FFFF or whose glyph IDs run past 65,535. A subtable whose header
/// or arrays do not fit is skipped as a whole (<see langword="null"/>). A glyph ID that is 0 or not below the glyph count of
/// <c>maxp</c> counts as not mapped. A subtable is immutable and thread-safe.
/// </para>
/// </remarks>
internal abstract class CmapSubtable
{
    private readonly int _glyphCount;

    private protected CmapSubtable(int glyphCount, ushort language)
    {
        _glyphCount = glyphCount;
        Language = language;
    }

    /// <summary>Gets the format of the subtable: 0, 4, 6, 10, 12 or 13.</summary>
    public abstract int Format { get; }

    /// <summary>Gets the <c>language</c> field (Macintosh platform only; 0 elsewhere).</summary>
    public ushort Language { get; }

    /// <summary>Maps a character code.</summary>
    /// <param name="code">The code: a Unicode scalar value for the Unicode and Windows platforms, a Mac OS Roman byte for platform 1.</param>
    /// <param name="glyphId">The glyph ID, 0 when the code is not mapped.</param>
    /// <returns><see langword="true"/> when the code maps to a glyph other than <c>.notdef</c> that the font has.</returns>
    public bool TryGetGlyph(uint code, out ushort glyphId)
    {
        int glyph = Lookup(code);
        if (glyph <= 0 || glyph >= _glyphCount)
        {
            glyphId = 0;
            return false;
        }

        glyphId = (ushort)glyph;
        return true;
    }

    /// <summary>Gets the glyph count of <c>maxp</c>; a glyph ID at or above it is not mapped.</summary>
    private protected int GlyphCount => _glyphCount;

    /// <summary>
    /// Adds every code that <see cref="TryGetGlyph(uint, out ushort)"/> maps to a set of code points (FR-LYT-044), without looking up the
    /// codes that no group, segment or array covers.
    /// </summary>
    /// <param name="builder">The set.</param>
    public abstract void AddCodes(CodePointSetBuilder builder);

    /// <summary>Parses the subtable that starts at the first byte of the data.</summary>
    /// <param name="data">The bytes from the start of the subtable to the end of the <c>cmap</c> table.</param>
    /// <param name="offsetInTable">The offset of the subtable in the <c>cmap</c> table, for diagnostics.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The subtable, or <see langword="null"/> when the format is not a mapping format this type reads or the subtable is damaged (PS1202).</returns>
    public static CmapSubtable? Parse(ReadOnlyMemory<byte> data, int offsetInTable, int glyphCount, in TableDiagnostics diagnostics)
    {
        if (data.Length < 2)
        {
            diagnostics.Fault(offsetInTable, "A cmap subtable is cut off before its format and is skipped.");
            return null;
        }

        int format = BinaryPrimitives.ReadUInt16BigEndian(data.Span);
        return format switch
        {
            0 => CmapFormat0.Read(data, offsetInTable, glyphCount, diagnostics),
            4 => CmapFormat4.Read(data, offsetInTable, glyphCount, diagnostics),
            6 => CmapFormat6.Read(data, offsetInTable, glyphCount, diagnostics),
            10 => CmapFormat10.Read(data, offsetInTable, glyphCount, diagnostics),
            12 or 13 => CmapFormat12.Read(data, offsetInTable, glyphCount, format == 13, diagnostics),
            _ => FormatNotSupported(offsetInTable, format, diagnostics),
        };
    }

    /// <summary>Gets the glyph ID of a code, or a value that is not a glyph (0 or less) when the code is not mapped. The caller checks the range.</summary>
    private protected abstract int Lookup(uint code);

    /// <summary>Adds the codes of an inclusive range that map to a glyph.</summary>
    private protected void AddMapped(CodePointSetBuilder builder, uint first, uint last)
    {
        last = Math.Min(last, CodePointSetBuilder.MaxCodePoint);
        for (uint code = first; code <= last; code++)
        {
            if (TryGetGlyph(code, out _))
            {
                builder.Add((int)code);
            }
        }
    }

    private static CmapSubtable? FormatNotSupported(int offsetInTable, int format, in TableDiagnostics diagnostics)
    {
        diagnostics.Fault(offsetInTable, "A cmap subtable has format " + format.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", which is not read; it is skipped.");
        return null;
    }
}

/// <summary>Format 0: byte encoding table, 256 glyph IDs of one byte each.</summary>
internal sealed class CmapFormat0 : CmapSubtable
{
    private const int Length = 262;

    private readonly ReadOnlyMemory<byte> _glyphs;

    private CmapFormat0(ReadOnlyMemory<byte> glyphs, int glyphCount, ushort language)
        : base(glyphCount, language)
    {
        _glyphs = glyphs;
    }

    public override int Format => 0;

    public override void AddCodes(CodePointSetBuilder builder)
    {
        AddMapped(builder, 0, 255);
    }

    public static CmapFormat0? Read(ReadOnlyMemory<byte> data, int offsetInTable, int glyphCount, in TableDiagnostics diagnostics)
    {
        if (data.Length < Length)
        {
            diagnostics.Fault(offsetInTable, "A cmap subtable of format 0 is shorter than 262 bytes and is skipped.");
            return null;
        }

        return new CmapFormat0(data.Slice(6, 256), glyphCount, BinaryPrimitives.ReadUInt16BigEndian(data.Span.Slice(4)));
    }

    private protected override int Lookup(uint code)
    {
        return code < 256 ? _glyphs.Span[(int)code] : 0;
    }
}

/// <summary>Format 4: segment mapping to delta values, for the Basic Multilingual Plane.</summary>
internal sealed class CmapFormat4 : CmapSubtable
{
    private const int HeaderLength = 16;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly ushort[] _starts;
    private readonly ushort[] _ends;
    private readonly short[] _deltas;
    private readonly int[] _glyphPositions;

    private CmapFormat4(ReadOnlyMemory<byte> data, ushort[] starts, ushort[] ends, short[] deltas, int[] glyphPositions, int glyphCount, ushort language)
        : base(glyphCount, language)
    {
        _data = data;
        _starts = starts;
        _ends = ends;
        _deltas = deltas;
        _glyphPositions = glyphPositions;
    }

    public override int Format => 4;

    /// <summary>Gets the number of segments that were kept.</summary>
    public int SegmentCount => _ends.Length;

    public override void AddCodes(CodePointSetBuilder builder)
    {
        for (int i = 0; i < _ends.Length; i++)
        {
            AddMapped(builder, _starts[i], _ends[i]);
        }
    }

    public static CmapFormat4? Read(ReadOnlyMemory<byte> data, int offsetInTable, int glyphCount, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength)
        {
            diagnostics.Fault(offsetInTable, "A cmap subtable of format 4 is shorter than its header and is skipped.");
            return null;
        }

        ReadOnlySpan<byte> bytes = data.Span;
        int declared = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(2));
        ushort language = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(4));
        int segCountX2 = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(6));
        if (segCountX2 == 0 || (segCountX2 & 1) != 0)
        {
            diagnostics.Fault(offsetInTable + 6, "A cmap subtable of format 4 has no segments or an odd segCountX2 and is skipped.");
            return null;
        }

        int segCount = segCountX2 / 2;
        int arraysEnd = HeaderLength + (8 * segCount);
        if (arraysEnd > data.Length)
        {
            diagnostics.Fault(offsetInTable, "The segment arrays of a cmap subtable of format 4 do not fit in the table and the subtable is skipped.");
            return null;
        }

        int length;
        if (declared >= arraysEnd && declared <= data.Length)
        {
            length = declared;
        }
        else
        {
            // Fonts with a wrong length field (a wrapped one in a subtable above 64 KiB, or one that is too small) are read to the end of the table.
            diagnostics.Fault(offsetInTable + 2, "The length field of a cmap subtable of format 4 is wrong; the rest of the table is used.");
            length = data.Length;
        }

        int endsAt = 14;
        int startsAt = 16 + (2 * segCount);
        int deltasAt = 16 + (4 * segCount);
        int offsetsAt = 16 + (6 * segCount);
        ushort[] starts = new ushort[segCount];
        ushort[] ends = new ushort[segCount];
        short[] deltas = new short[segCount];
        int[] positions = new int[segCount];
        int kept = 0;
        int bad = 0;
        int previousEnd = -1;
        for (int i = 0; i < segCount; i++)
        {
            ushort end = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(endsAt + (2 * i)));
            ushort start = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(startsAt + (2 * i)));
            short delta = BinaryPrimitives.ReadInt16BigEndian(bytes.Slice(deltasAt + (2 * i)));
            int rangeOffset = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offsetsAt + (2 * i)));
            int position = -1;
            bool valid = start <= end && start > previousEnd;
            if (valid && rangeOffset != 0)
            {
                int first = offsetsAt + (2 * i) + rangeOffset;
                valid = (rangeOffset & 1) == 0 && first + 2 <= length;
                position = first;
            }

            // The terminating segment 0xFFFF to 0xFFFF often has a meaningless idRangeOffset; it maps nothing that matters.
            if (!valid)
            {
                if (!(start == 0xFFFF && end == 0xFFFF))
                {
                    bad++;
                }

                continue;
            }

            starts[kept] = start;
            ends[kept] = end;
            deltas[kept] = delta;
            positions[kept] = position;
            previousEnd = end;
            kept++;
        }

        if (bad > 0)
        {
            diagnostics.Fault(offsetInTable + HeaderLength, "Segments of a cmap subtable of format 4 are reversed, unordered or point outside the subtable and are skipped.");
        }

        if (kept < segCount)
        {
            Array.Resize(ref starts, kept);
            Array.Resize(ref ends, kept);
            Array.Resize(ref deltas, kept);
            Array.Resize(ref positions, kept);
        }

        return new CmapFormat4(data.Slice(0, length), starts, ends, deltas, positions, glyphCount, language);
    }

    private protected override int Lookup(uint code)
    {
        if (code > 0xFFFF)
        {
            return 0;
        }

        // The first segment whose end code is not below the code.
        int low = 0;
        int high = _ends.Length;
        while (low < high)
        {
            int middle = (int)((uint)(low + high) >> 1);
            if (_ends[middle] < code)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        if (low >= _ends.Length || _starts[low] > code)
        {
            return 0;
        }

        int position = _glyphPositions[low];
        if (position < 0)
        {
            return (int)((code + (uint)_deltas[low]) & 0xFFFF);
        }

        int at = position + (2 * (int)(code - _starts[low]));
        if (at < 0 || at + 2 > _data.Length)
        {
            return 0;
        }

        int glyph = BinaryPrimitives.ReadUInt16BigEndian(_data.Span.Slice(at));
        return glyph == 0 ? 0 : (glyph + _deltas[low]) & 0xFFFF;
    }
}

/// <summary>Format 6: trimmed table mapping, a dense range of 16-bit codes.</summary>
internal sealed class CmapFormat6 : CmapSubtable
{
    private const int HeaderLength = 10;

    private readonly ReadOnlyMemory<byte> _glyphs;
    private readonly int _firstCode;
    private readonly int _entryCount;

    private CmapFormat6(ReadOnlyMemory<byte> glyphs, int firstCode, int entryCount, int glyphCount, ushort language)
        : base(glyphCount, language)
    {
        _glyphs = glyphs;
        _firstCode = firstCode;
        _entryCount = entryCount;
    }

    public override int Format => 6;

    public override void AddCodes(CodePointSetBuilder builder)
    {
        if (_entryCount > 0)
        {
            AddMapped(builder, (uint)_firstCode, (uint)(_firstCode + _entryCount - 1));
        }
    }

    public static CmapFormat6? Read(ReadOnlyMemory<byte> data, int offsetInTable, int glyphCount, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength)
        {
            diagnostics.Fault(offsetInTable, "A cmap subtable of format 6 is shorter than its header and is skipped.");
            return null;
        }

        ReadOnlySpan<byte> bytes = data.Span;
        ushort language = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(4));
        int firstCode = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(6));
        int count = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(8));
        int fit = (data.Length - HeaderLength) / 2;
        if (count > fit)
        {
            diagnostics.Fault(offsetInTable + 8, "The glyph array of a cmap subtable of format 6 does not fit in the table; the entries that are missing are not mapped.");
            count = fit;
        }

        return new CmapFormat6(data.Slice(HeaderLength, count * 2), firstCode, count, glyphCount, language);
    }

    private protected override int Lookup(uint code)
    {
        long index = (long)code - _firstCode;
        return index >= 0 && index < _entryCount ? BinaryPrimitives.ReadUInt16BigEndian(_glyphs.Span.Slice((int)index * 2)) : 0;
    }
}

/// <summary>Format 10: trimmed array, a dense range of 32-bit codes.</summary>
internal sealed class CmapFormat10 : CmapSubtable
{
    private const int HeaderLength = 20;

    private readonly ReadOnlyMemory<byte> _glyphs;
    private readonly uint _firstCode;
    private readonly int _entryCount;

    private CmapFormat10(ReadOnlyMemory<byte> glyphs, uint firstCode, int entryCount, int glyphCount, ushort language)
        : base(glyphCount, language)
    {
        _glyphs = glyphs;
        _firstCode = firstCode;
        _entryCount = entryCount;
    }

    public override int Format => 10;

    public override void AddCodes(CodePointSetBuilder builder)
    {
        if (_entryCount > 0 && _firstCode <= CodePointSetBuilder.MaxCodePoint)
        {
            AddMapped(builder, _firstCode, (uint)Math.Min((long)_firstCode + _entryCount - 1, CodePointSetBuilder.MaxCodePoint));
        }
    }

    public static CmapFormat10? Read(ReadOnlyMemory<byte> data, int offsetInTable, int glyphCount, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength)
        {
            diagnostics.Fault(offsetInTable, "A cmap subtable of format 10 is shorter than its header and is skipped.");
            return null;
        }

        ReadOnlySpan<byte> bytes = data.Span;
        ushort language = unchecked((ushort)BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(8)));
        uint firstCode = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(12));
        uint count = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(16));
        long fit = (data.Length - HeaderLength) / 2;
        if (count > fit)
        {
            diagnostics.Fault(offsetInTable + 16, "The glyph array of a cmap subtable of format 10 does not fit in the table; the entries that are missing are not mapped.");
            count = (uint)fit;
        }

        return new CmapFormat10(data.Slice(HeaderLength, (int)count * 2), firstCode, (int)count, glyphCount, language);
    }

    private protected override int Lookup(uint code)
    {
        long index = (long)code - _firstCode;
        return index >= 0 && index < _entryCount ? BinaryPrimitives.ReadUInt16BigEndian(_glyphs.Span.Slice((int)index * 2)) : 0;
    }
}

/// <summary>
/// Formats 12 (segmented coverage: consecutive glyph IDs) and 13 (many-to-one range mappings: one glyph per group), for the full
/// Unicode repertoire. The groups are read in place when they are valid and sorted; otherwise a filtered copy of the valid groups is kept.
/// </summary>
internal sealed class CmapFormat12 : CmapSubtable
{
    private const int HeaderLength = 16;
    private const int GroupLength = 12;
    private const uint MaxCodePoint = 0x10FFFF;

    private readonly ReadOnlyMemory<byte> _groups;
    private readonly int _groupCount;
    private readonly bool _isManyToOne;

    private CmapFormat12(ReadOnlyMemory<byte> groups, int groupCount, bool isManyToOne, int glyphCount, ushort language)
        : base(glyphCount, language)
    {
        _groups = groups;
        _groupCount = groupCount;
        _isManyToOne = isManyToOne;
    }

    public override int Format => _isManyToOne ? 13 : 12;

    /// <summary>Gets the number of groups that were kept.</summary>
    public int GroupCount => _groupCount;

    public override void AddCodes(CodePointSetBuilder builder)
    {
        ReadOnlySpan<byte> groups = _groups.Span;
        for (int i = 0; i < _groupCount; i++)
        {
            ReadOnlySpan<byte> group = groups.Slice(i * GroupLength, GroupLength);
            long start = BinaryPrimitives.ReadUInt32BigEndian(group);
            long end = BinaryPrimitives.ReadUInt32BigEndian(group.Slice(4));
            long glyph = BinaryPrimitives.ReadUInt32BigEndian(group.Slice(8));

            // The same rule as TryGetGlyph: a glyph from 1 to the glyph count minus 1. In format 12 the glyph grows with the code.
            long first = start;
            long last = end;
            if (_isManyToOne)
            {
                if (glyph < 1 || glyph >= GlyphCount)
                {
                    continue;
                }
            }
            else
            {
                first = Math.Max(first, start + (1 - glyph));
                last = Math.Min(last, start + (GlyphCount - 1 - glyph));
            }

            if (first <= last)
            {
                builder.Add((int)first, (int)last);
            }
        }
    }

    public static CmapFormat12? Read(ReadOnlyMemory<byte> data, int offsetInTable, int glyphCount, bool manyToOne, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength)
        {
            diagnostics.Fault(offsetInTable, "A cmap subtable of format 12 or 13 is shorter than its header and is skipped.");
            return null;
        }

        ReadOnlySpan<byte> bytes = data.Span;
        uint declared = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(4));
        ushort language = unchecked((ushort)BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(8)));
        uint groupCount = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(12));
        int length = declared >= HeaderLength && declared <= data.Length ? (int)declared : data.Length;
        if (length != declared)
        {
            diagnostics.Fault(offsetInTable + 4, "The length field of a cmap subtable of format 12 or 13 is wrong; the rest of the table is used.");
        }

        long fit = (length - HeaderLength) / GroupLength;
        if (groupCount > fit)
        {
            diagnostics.Fault(offsetInTable + 12, "The groups of a cmap subtable of format 12 or 13 do not fit in the table; the groups that are missing are dropped.");
            groupCount = (uint)fit;
        }

        ReadOnlyMemory<byte> groups = data.Slice(HeaderLength, (int)groupCount * GroupLength);
        int bad = CountInvalid(groups.Span, (int)groupCount, manyToOne);
        int kept = (int)groupCount;
        if (bad > 0)
        {
            diagnostics.Fault(offsetInTable + HeaderLength, "Groups of a cmap subtable of format 12 or 13 are reversed, unordered, overlapping or out of range and are skipped.");
            groups = Filter(groups.Span, (int)groupCount, manyToOne, out kept);
        }

        return new CmapFormat12(groups, kept, manyToOne, glyphCount, language);
    }

    private protected override int Lookup(uint code)
    {
        if (code > MaxCodePoint)
        {
            return 0;
        }

        ReadOnlySpan<byte> groups = _groups.Span;

        // The last group whose start code is not above the code.
        int low = 0;
        int high = _groupCount;
        while (low < high)
        {
            int middle = (int)((uint)(low + high) >> 1);
            if (BinaryPrimitives.ReadUInt32BigEndian(groups.Slice(middle * GroupLength)) <= code)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        if (low == 0)
        {
            return 0;
        }

        ReadOnlySpan<byte> group = groups.Slice((low - 1) * GroupLength, GroupLength);
        uint start = BinaryPrimitives.ReadUInt32BigEndian(group);
        uint end = BinaryPrimitives.ReadUInt32BigEndian(group.Slice(4));
        if (code > end)
        {
            return 0;
        }

        uint glyph = BinaryPrimitives.ReadUInt32BigEndian(group.Slice(8));
        return _isManyToOne ? (int)glyph : (int)(glyph + (code - start));
    }

    private static bool IsValid(uint start, uint end, uint glyph, bool manyToOne, long previousEnd)
    {
        return start <= end && end <= MaxCodePoint && start > previousEnd && (manyToOne ? glyph <= ushort.MaxValue : (long)glyph + (end - start) <= ushort.MaxValue);
    }

    private static int CountInvalid(ReadOnlySpan<byte> groups, int count, bool manyToOne)
    {
        int bad = 0;
        long previousEnd = -1;
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> group = groups.Slice(i * GroupLength, GroupLength);
            uint start = BinaryPrimitives.ReadUInt32BigEndian(group);
            uint end = BinaryPrimitives.ReadUInt32BigEndian(group.Slice(4));
            uint glyph = BinaryPrimitives.ReadUInt32BigEndian(group.Slice(8));
            if (IsValid(start, end, glyph, manyToOne, previousEnd))
            {
                previousEnd = end;
            }
            else
            {
                bad++;
            }
        }

        return bad;
    }

    private static byte[] Filter(ReadOnlySpan<byte> groups, int count, bool manyToOne, out int kept)
    {
        byte[] copy = new byte[count * GroupLength];
        kept = 0;
        long previousEnd = -1;
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> group = groups.Slice(i * GroupLength, GroupLength);
            uint start = BinaryPrimitives.ReadUInt32BigEndian(group);
            uint end = BinaryPrimitives.ReadUInt32BigEndian(group.Slice(4));
            uint glyph = BinaryPrimitives.ReadUInt32BigEndian(group.Slice(8));
            if (IsValid(start, end, glyph, manyToOne, previousEnd))
            {
                group.CopyTo(copy.AsSpan(kept * GroupLength));
                previousEnd = end;
                kept++;
            }
        }

        return copy;
    }
}

/// <summary>The result of looking up a variation sequence in a format 14 subtable.</summary>
internal enum CmapVariationResult
{
    /// <summary>The subtable does not list the base character with the variation selector.</summary>
    NotFound = 0,

    /// <summary>The sequence is a default variation: use the glyph that the normal mapping gives the base character.</summary>
    UseDefaultGlyph = 1,

    /// <summary>The sequence is a non-default variation with its own glyph.</summary>
    Glyph = 2,
}

/// <summary>
/// Format 14: Unicode variation sequences (OpenType 1.9.1, "cmap" format 14; chapter 12 section 6.1.2, FR-LYT-010): for each
/// variation selector, the base characters that use the default glyph and the base characters with a glyph of their own.
/// </summary>
/// <remarks>
/// Selector records must be sorted by selector and every range list sorted by code point (the specification requires it, and the
/// lookups depend on it). An unsorted selector record, a list that does not fit and an unsorted list are skipped (PS1202); the rest of
/// the subtable stays usable. Lookups run in O(log n). The subtable is immutable and thread-safe.
/// </remarks>
internal sealed class CmapVariationSubtable
{
    private const int HeaderLength = 10;
    private const int RecordLength = 11;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly SelectorRecord[] _records;
    private readonly int _glyphCount;

    private CmapVariationSubtable(ReadOnlyMemory<byte> data, SelectorRecord[] records, int glyphCount)
    {
        _data = data;
        _records = records;
        _glyphCount = glyphCount;
    }

    /// <summary>Gets the number of variation selectors that the subtable lists.</summary>
    public int SelectorCount => _records.Length;

    /// <summary>Parses the subtable that starts at the first byte of the data.</summary>
    /// <param name="data">The bytes from the start of the subtable to the end of the <c>cmap</c> table.</param>
    /// <param name="offsetInTable">The offset of the subtable in the <c>cmap</c> table, for diagnostics.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The subtable, or <see langword="null"/> when it is not format 14 or its header is damaged (PS1202).</returns>
    public static CmapVariationSubtable? Parse(ReadOnlyMemory<byte> data, int offsetInTable, int glyphCount, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength || BinaryPrimitives.ReadUInt16BigEndian(data.Span) != 14)
        {
            diagnostics.Fault(offsetInTable, "A cmap subtable for variation sequences is not format 14 or is cut off and is skipped.");
            return null;
        }

        ReadOnlySpan<byte> bytes = data.Span;
        uint declared = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(2));
        int length = declared >= HeaderLength && declared <= data.Length ? (int)declared : data.Length;
        data = data.Slice(0, length);
        bytes = data.Span;
        uint count = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(6));
        long fit = (length - HeaderLength) / RecordLength;
        bool bad = false;
        if (count > fit)
        {
            count = (uint)fit;
            bad = true;
        }

        var records = new List<SelectorRecord>((int)count);
        long previousSelector = -1;
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> record = bytes.Slice(HeaderLength + (i * RecordLength), RecordLength);
            uint selector = ((uint)record[0] << 16) | ((uint)record[1] << 8) | record[2];
            uint defaultOffset = BinaryPrimitives.ReadUInt32BigEndian(record.Slice(3));
            uint nonDefaultOffset = BinaryPrimitives.ReadUInt32BigEndian(record.Slice(7));
            if (selector <= previousSelector)
            {
                bad = true;
                continue;
            }

            previousSelector = selector;
            int defaultCount = ReadDefaultList(bytes, defaultOffset, ref bad, out int defaultStart);
            int nonDefaultCount = ReadNonDefaultList(bytes, nonDefaultOffset, ref bad, out int nonDefaultStart);
            records.Add(new SelectorRecord(selector, defaultStart, defaultCount, nonDefaultStart, nonDefaultCount));
        }

        if (bad)
        {
            diagnostics.Fault(offsetInTable, "Records or lists of a cmap subtable of format 14 are cut off, unsorted or point outside the subtable and are skipped.");
        }

        return new CmapVariationSubtable(data, [.. records], glyphCount);
    }

    /// <summary>Looks up a variation sequence.</summary>
    /// <param name="codePoint">The base character.</param>
    /// <param name="variationSelector">The variation selector.</param>
    /// <param name="glyphId">The glyph ID when the result is <see cref="CmapVariationResult.Glyph"/>; otherwise 0.</param>
    /// <returns>Whether the sequence is a default variation, a non-default one with a glyph, or not listed.</returns>
    public CmapVariationResult Lookup(int codePoint, int variationSelector, out ushort glyphId)
    {
        glyphId = 0;
        if (codePoint < 0 || variationSelector < 0 || codePoint > 0xFFFFFF || variationSelector > 0xFFFFFF)
        {
            return CmapVariationResult.NotFound;
        }

        int low = 0;
        int high = _records.Length;
        while (low < high)
        {
            int middle = (int)((uint)(low + high) >> 1);
            if (_records[middle].Selector < (uint)variationSelector)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        if (low >= _records.Length || _records[low].Selector != (uint)variationSelector)
        {
            return CmapVariationResult.NotFound;
        }

        SelectorRecord selector = _records[low];
        ReadOnlySpan<byte> bytes = _data.Span;
        if (selector.NonDefaultCount > 0)
        {
            int index = FindMapping(bytes, selector, (uint)codePoint);
            if (index >= 0)
            {
                int glyph = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(selector.NonDefaultStart + 4 + (index * 5) + 3));
                if (glyph > 0 && glyph < _glyphCount)
                {
                    glyphId = (ushort)glyph;
                    return CmapVariationResult.Glyph;
                }

                return CmapVariationResult.NotFound;
            }
        }

        return selector.DefaultCount > 0 && InDefaultRanges(bytes, selector, (uint)codePoint)
            ? CmapVariationResult.UseDefaultGlyph
            : CmapVariationResult.NotFound;
    }

    private static int ReadDefaultList(ReadOnlySpan<byte> bytes, uint offset, ref bool bad, out int start)
    {
        start = 0;
        if (offset == 0)
        {
            return 0;
        }

        if (offset > bytes.Length - 4)
        {
            bad = true;
            return 0;
        }

        uint count = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice((int)offset));
        if (count > (bytes.Length - (long)offset - 4) / 4)
        {
            bad = true;
            return 0;
        }

        long previousEnd = -1;
        for (int i = 0; i < count; i++)
        {
            int at = (int)offset + 4 + (i * 4);
            uint first = ((uint)bytes[at] << 16) | ((uint)bytes[at + 1] << 8) | bytes[at + 2];
            if (first <= previousEnd)
            {
                bad = true;
                return 0;
            }

            previousEnd = (long)first + bytes[at + 3];
        }

        start = (int)offset;
        return (int)count;
    }

    private static int ReadNonDefaultList(ReadOnlySpan<byte> bytes, uint offset, ref bool bad, out int start)
    {
        start = 0;
        if (offset == 0)
        {
            return 0;
        }

        if (offset > bytes.Length - 4)
        {
            bad = true;
            return 0;
        }

        uint count = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice((int)offset));
        if (count > (bytes.Length - (long)offset - 4) / 5)
        {
            bad = true;
            return 0;
        }

        long previous = -1;
        for (int i = 0; i < count; i++)
        {
            int at = (int)offset + 4 + (i * 5);
            uint value = ((uint)bytes[at] << 16) | ((uint)bytes[at + 1] << 8) | bytes[at + 2];
            if (value <= previous)
            {
                bad = true;
                return 0;
            }

            previous = value;
        }

        start = (int)offset;
        return (int)count;
    }

    private static int FindMapping(ReadOnlySpan<byte> bytes, SelectorRecord selector, uint codePoint)
    {
        int low = 0;
        int high = selector.NonDefaultCount;
        while (low < high)
        {
            int middle = (int)((uint)(low + high) >> 1);
            int at = selector.NonDefaultStart + 4 + (middle * 5);
            uint value = ((uint)bytes[at] << 16) | ((uint)bytes[at + 1] << 8) | bytes[at + 2];
            if (value == codePoint)
            {
                return middle;
            }

            if (value < codePoint)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return -1;
    }

    private static bool InDefaultRanges(ReadOnlySpan<byte> bytes, SelectorRecord selector, uint codePoint)
    {
        // The last range whose start is not above the code point.
        int low = 0;
        int high = selector.DefaultCount;
        while (low < high)
        {
            int middle = (int)((uint)(low + high) >> 1);
            int at = selector.DefaultStart + 4 + (middle * 4);
            uint first = ((uint)bytes[at] << 16) | ((uint)bytes[at + 1] << 8) | bytes[at + 2];
            if (first <= codePoint)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        if (low == 0)
        {
            return false;
        }

        int rangeAt = selector.DefaultStart + 4 + ((low - 1) * 4);
        uint start = ((uint)bytes[rangeAt] << 16) | ((uint)bytes[rangeAt + 1] << 8) | bytes[rangeAt + 2];
        return codePoint <= start + bytes[rangeAt + 3];
    }

    private readonly record struct SelectorRecord(uint Selector, int DefaultStart, int DefaultCount, int NonDefaultStart, int NonDefaultCount);
}
