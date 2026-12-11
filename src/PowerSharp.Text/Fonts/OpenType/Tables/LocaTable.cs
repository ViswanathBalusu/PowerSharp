// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// The index to location table <c>loca</c> (OpenType 1.9.1, "loca"; chapter 12 section 4.1, FR-LYT-012): where each glyph starts in
/// <c>glyf</c>. Entry <c>n</c> and entry <c>n + 1</c> bound glyph <c>n</c>; equal entries give an empty glyph.
/// </summary>
/// <remarks>
/// <para>
/// The table keeps its bytes and reads an entry on request, so that parsing allocates nothing for 65,535 glyphs. Offsets are 16-bit
/// words that count half the byte offset (<c>head.indexToLocFormat</c> 0) or 32-bit byte offsets (1).
/// </para>
/// <para>
/// Faults are repaired (PS1202, FR-LYT-024, FR-LYT-031), each kind once per table:
/// an <c>indexToLocFormat</c> that is not 0 or 1, or that does not fit the table length, is replaced by the format that does;
/// a table without all <c>numGlyphs + 1</c> entries gives empty glyphs for the entries that are missing, and the glyph before the
/// first missing entry extends to the end of <c>glyf</c>;
/// an entry past the end of <c>glyf</c> is cut to the end of <c>glyf</c> (the glyph is then empty);
/// an entry that is smaller than the one before it lets the glyph before it extend to the end of <c>glyf</c>, which is safe because a
/// glyph is self-delimiting and read with bounds checks. The table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class LocaTable
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _entryCount;

    private LocaTable(ReadOnlyMemory<byte> data, bool isLong, int glyphCount, int entryCount, long glyfLength)
    {
        _data = data;
        IsLong = isLong;
        GlyphCount = glyphCount;
        _entryCount = entryCount;
        GlyfLength = glyfLength;
    }

    /// <summary>Gets a value indicating whether the entries are 32-bit byte offsets (<see langword="true"/>) or 16-bit words of half the offset.</summary>
    public bool IsLong { get; }

    /// <summary>Gets the number of glyphs the table answers for: <c>maxp.numGlyphs</c>.</summary>
    public int GlyphCount { get; }

    /// <summary>Gets the number of entries that the table holds, at most <see cref="GlyphCount"/> + 1.</summary>
    public int EntryCount => _entryCount;

    /// <summary>Gets the length of the <c>glyf</c> table that the entries point into.</summary>
    public long GlyfLength { get; }

    /// <summary>Reads the <c>loca</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="head">The font header, which gives the format of the entries.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>.</param>
    /// <param name="glyfLength">The length of the <c>glyf</c> table.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none.</returns>
    public static LocaTable? Load(SfntDirectory directory, DiagnosticsReporter reporter, HeadTable head, int glyphCount, long glyfLength)
    {
        ArgumentNullException.ThrowIfNull(head);
        return TableDiagnostics.TryOpen(directory, SfntTag.Loca, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data, head.IndexToLocFormat, glyphCount, glyfLength, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table; the table keeps them.</param>
    /// <param name="indexToLocFormat"><c>head.indexToLocFormat</c>: 0 for 16-bit entries, 1 for 32-bit entries.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>; at least 1.</param>
    /// <param name="glyfLength">The length of the <c>glyf</c> table.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table; every glyph is empty when the table is unusable.</returns>
    public static LocaTable Parse(ReadOnlyMemory<byte> data, int indexToLocFormat, int glyphCount, long glyfLength, in TableDiagnostics diagnostics)
    {
        glyphCount = Math.Max(glyphCount, 0);
        long wanted = (long)glyphCount + 1;
        bool isLong = indexToLocFormat == 1;
        bool formatKnown = indexToLocFormat is 0 or 1;

        // The format of head is believed unless it is invalid or the length shows that it cannot be right: a table too short for
        // 32-bit entries but long enough for 16-bit ones is a 16-bit table, and the other way around is ambiguous and left alone.
        if (!formatKnown)
        {
            isLong = data.Length >= wanted * 4;
            diagnostics.Fault(0, "The indexToLocFormat of head is neither 0 nor 1; the format that fits the length of the loca table is used.");
        }
        else if (isLong && data.Length < wanted * 4 && data.Length >= wanted * 2)
        {
            isLong = false;
            diagnostics.Fault(0, "The loca table is too short for 32-bit entries but holds 16-bit entries for every glyph; the 16-bit format is used.");
        }

        int entrySize = isLong ? 4 : 2;
        int available = (int)Math.Min(wanted, data.Length / entrySize);
        if (available < wanted)
        {
            diagnostics.Fault(data.Length, "The loca table has fewer entries than the font has glyphs plus one; the glyphs without an entry are empty.");
        }

        var table = new LocaTable(data, isLong, glyphCount, available, glyfLength);
        table.CheckEntries(diagnostics);
        return table;
    }

    /// <summary>Gets the range of the data of a glyph in <c>glyf</c>, after repairs.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="offset">The offset of the glyph data in <c>glyf</c>; 0 for an empty glyph.</param>
    /// <param name="length">The length of the glyph data; 0 for an empty glyph. <c>offset + length</c> never exceeds the length of <c>glyf</c>.</param>
    /// <returns><see langword="true"/> when the glyph ID is a glyph of the font (possibly an empty one).</returns>
    public bool TryGetRange(int glyphId, out int offset, out int length)
    {
        offset = 0;
        length = 0;
        if ((uint)glyphId >= (uint)GlyphCount)
        {
            return false;
        }

        if (glyphId >= _entryCount)
        {
            return true;
        }

        long start = GetEntry(glyphId);
        if (start >= GlyfLength)
        {
            return true;
        }

        long end = glyphId + 1 < _entryCount ? GetEntry(glyphId + 1) : GlyfLength;
        if (end > GlyfLength || end < start)
        {
            end = GlyfLength;
        }

        offset = (int)start;
        length = (int)(end - start);
        return true;
    }

    private long GetEntry(int index)
    {
        ReadOnlySpan<byte> span = _data.Span;
        return IsLong
            ? BinaryPrimitives.ReadUInt32BigEndian(span.Slice(index * 4))
            : BinaryPrimitives.ReadUInt16BigEndian(span.Slice(index * 2)) * 2L;
    }

    // One pass that finds each kind of fault; the repairs themselves are in TryGetRange.
    private void CheckEntries(in TableDiagnostics diagnostics)
    {
        int pastEnd = -1;
        int unordered = -1;
        long previous = 0;
        for (int i = 0; i < _entryCount; i++)
        {
            long entry = GetEntry(i);
            if (entry > GlyfLength && pastEnd < 0)
            {
                pastEnd = i;
            }

            if (i > 0 && entry < previous && unordered < 0)
            {
                unordered = i;
            }

            previous = entry;
        }

        if (pastEnd >= 0)
        {
            diagnostics.Fault(pastEnd * (IsLong ? 4L : 2L), string.Create(CultureInfo.InvariantCulture, $"The loca entry {pastEnd} points past the end of the glyf table; the glyphs that start there are empty."));
        }

        if (unordered >= 0)
        {
            diagnostics.Fault(unordered * (IsLong ? 4L : 2L), string.Create(CultureInfo.InvariantCulture, $"The loca entry {unordered} is smaller than the entry before it; the glyph before it extends to the end of the glyf table."));
        }
    }
}
