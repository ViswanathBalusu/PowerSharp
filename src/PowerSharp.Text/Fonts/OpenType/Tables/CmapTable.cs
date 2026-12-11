// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>One encoding record of the <c>cmap</c> table: which subtable serves which platform and encoding.</summary>
/// <param name="PlatformId">The platform ID.</param>
/// <param name="EncodingId">The platform-specific encoding ID.</param>
/// <param name="Offset">The offset of the subtable from the start of the <c>cmap</c> table.</param>
/// <param name="Format">The format of the subtable, read from its first two bytes.</param>
internal readonly record struct CmapEncodingRecord(ushort PlatformId, ushort EncodingId, uint Offset, int Format);

/// <summary>
/// The character-to-glyph mapping table <c>cmap</c> (OpenType 1.9.1, "cmap"; chapter 12 section 4.1 and 6.1.2, FR-LYT-010 and
/// FR-LYT-011). It lists the subtables of a font and answers code point lookups and variation-sequence lookups through the subtable
/// that the font's preference order chooses.
/// </summary>
/// <remarks>
/// <para>
/// Subtable choice (chapter 12 section 6.1.2): the first subtable that parses, in the order platform 3 encoding 10, platform 0
/// encodings 6 and 4, platform 3 encoding 1, platform 0 encodings 3, 1 and 0, platform 3 encoding 0 (symbol) and platform 1 encoding
/// 0 (Mac OS Roman, looked up through <see cref="MacRomanEncoding"/>). A subtable of format 13 is never the first choice: those
/// subtables, in the same order, are consulted only for code points that nothing else maps. Variation sequences come from the
/// platform 0 encoding 5 subtable, or else the first subtable of format 14. The other subtables are not parsed.
/// </para>
/// <para>
/// Through a symbol subtable (platform 3 encoding 0) a code point from U+0020 to U+00FF is first moved to U+F020 to U+F0FF as Windows does
/// (FR-LYT-011); when that finds nothing the original code point is tried. A subtable that cannot be read is skipped with PS1202 and the
/// next in the order is used. A table that is shorter than its header, or whose every candidate subtable is unusable, makes the face
/// unusable (PS1201, chapter 12 section 6.1.1); a table without any subtable that this type can select maps nothing.
/// The table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class CmapTable
{
    private const int HeaderLength = 4;
    private const int RecordLength = 8;
    private const int MaxCodePoint = 0x10FFFF;

    private readonly CmapEncodingRecord[] _records;
    private readonly CmapSubtable? _primary;
    private readonly CmapEncodingRecord? _primaryRecord;
    private readonly CmapSubtable[] _manyToOne;
    private readonly CmapSubtable? _symbol;
    private readonly CmapVariationSubtable? _variations;

    private CmapTable(CmapEncodingRecord[] records, CmapSubtable? primary, CmapEncodingRecord? primaryRecord, CmapSubtable[] manyToOne, CmapSubtable? symbol, bool hasSymbolRecord, CmapVariationSubtable? variations)
    {
        _records = records;
        _primary = primary;
        _primaryRecord = primaryRecord;
        _manyToOne = manyToOne;
        _symbol = symbol;
        HasSymbolSubtable = hasSymbolRecord;
        _variations = variations;
    }

    /// <summary>Gets the encoding records that are valid, in the order of the table.</summary>
    public IReadOnlyList<CmapEncodingRecord> Records => _records;

    /// <summary>Gets the record of the subtable that serves normal lookups, or <see langword="null"/> when none could be chosen.</summary>
    public CmapEncodingRecord? SelectedRecord => _primaryRecord;

    /// <summary>Gets the format of the subtable that serves normal lookups, or -1 when none could be chosen.</summary>
    public int SelectedFormat => _primary?.Format ?? -1;

    /// <summary>Gets a value indicating whether the font has a symbol subtable (platform 3, encoding 0): a symbol font (FR-LYT-011).</summary>
    public bool HasSymbolSubtable { get; }

    /// <summary>Gets a value indicating whether normal lookups use the symbol subtable, because the font has no other subtable to choose.</summary>
    public bool UsesSymbolMapping => _primaryRecord is { PlatformId: 3, EncodingId: 0 };

    /// <summary>Gets a value indicating whether the font has a readable format 14 subtable.</summary>
    public bool HasVariationSequences => _variations is not null;

    /// <summary>Gets the number of format 13 subtables that serve as the last resort.</summary>
    public int ManyToOneSubtableCount => _manyToOne.Length;

    /// <summary>Reads the <c>cmap</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none.</returns>
    /// <exception cref="CorruptDocumentException">The table is unusable (PS1201, reported first).</exception>
    public static CmapTable? Load(SfntDirectory directory, DiagnosticsReporter reporter, int glyphCount)
    {
        return TableDiagnostics.TryOpen(directory, SfntTag.Cmap, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data, glyphCount, diagnostics)
            : null;
    }

    /// <summary>Parses the table and the subtables it selects.</summary>
    /// <param name="data">The bytes of the table; the subtables keep them.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>; a glyph ID at or above it is never returned.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table.</returns>
    /// <exception cref="CorruptDocumentException">The table is shorter than its header, or no candidate subtable is usable (PS1201, reported first).</exception>
    public static CmapTable Parse(ReadOnlyMemory<byte> data, int glyphCount, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength)
        {
            diagnostics.ThrowUnusable(0, "The cmap table is shorter than its header.");
        }

        ReadOnlySpan<byte> bytes = data.Span;
        int version = BinaryPrimitives.ReadUInt16BigEndian(bytes);
        int count = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(2));
        if (version != 0)
        {
            diagnostics.Fault(0, "The cmap version is not 0; the table is read as version 0.");
        }

        int fit = (data.Length - HeaderLength) / RecordLength;
        if (count > fit)
        {
            diagnostics.Fault(data.Length, "The encoding records of the cmap table do not fit in the table; the records that are missing are dropped.");
            count = fit;
        }

        var records = new List<CmapEncodingRecord>(count);
        int outside = 0;
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> record = bytes.Slice(HeaderLength + (i * RecordLength), RecordLength);
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(record.Slice(4));
            if (offset < HeaderLength || offset > data.Length - 2)
            {
                outside++;
                continue;
            }

            records.Add(new CmapEncodingRecord(
                BinaryPrimitives.ReadUInt16BigEndian(record),
                BinaryPrimitives.ReadUInt16BigEndian(record.Slice(2)),
                offset,
                BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice((int)offset))));
        }

        if (outside > 0)
        {
            diagnostics.Fault(HeaderLength, "Encoding records of the cmap table point outside the table and are skipped.");
        }

        CmapEncodingRecord[] all = [.. records];
        List<int> candidates = OrderCandidates(all);

        CmapSubtable? primary = null;
        CmapEncodingRecord? primaryRecord = null;
        foreach (int index in candidates)
        {
            CmapEncodingRecord record = all[index];
            if (record.Format == 13)
            {
                continue;
            }

            primary = CmapSubtable.Parse(data.Slice((int)record.Offset), (int)record.Offset, glyphCount, diagnostics);
            if (primary is not null)
            {
                primaryRecord = record;
                break;
            }
        }

        var manyToOne = new List<CmapSubtable>();
        foreach (int index in candidates)
        {
            CmapEncodingRecord record = all[index];
            if (record.Format == 13 && CmapSubtable.Parse(data.Slice((int)record.Offset), (int)record.Offset, glyphCount, diagnostics) is { } subtable)
            {
                manyToOne.Add(subtable);
            }
        }

        CmapSubtable? symbol = null;
        int symbolIndex = Array.FindIndex(all, static record => record.PlatformId == 3 && record.EncodingId == 0);
        if (symbolIndex >= 0)
        {
            symbol = primaryRecord is { PlatformId: 3, EncodingId: 0 }
                ? primary
                : CmapSubtable.Parse(data.Slice((int)all[symbolIndex].Offset), (int)all[symbolIndex].Offset, glyphCount, diagnostics);
        }

        CmapVariationSubtable? variations = ParseVariations(data, all, glyphCount, diagnostics);

        if (candidates.Count > 0 && primary is null && manyToOne.Count == 0 && symbol is null)
        {
            diagnostics.ThrowUnusable(HeaderLength, "No subtable of the cmap table can be read.");
        }

        return new CmapTable(all, primary, primaryRecord, [.. manyToOne], symbol, symbolIndex >= 0, variations);
    }

    /// <summary>Maps a code point to a glyph through the chosen subtable, then the format 13 subtables.</summary>
    /// <param name="codePoint">The Unicode code point.</param>
    /// <param name="glyphId">The glyph ID, 0 when the code point is not mapped.</param>
    /// <returns><see langword="true"/> when a glyph other than <c>.notdef</c> is mapped.</returns>
    public bool TryGetGlyph(int codePoint, out ushort glyphId)
    {
        glyphId = 0;
        if ((uint)codePoint > MaxCodePoint)
        {
            return false;
        }

        if (_primary is not null && _primaryRecord is { } selected)
        {
            bool found = selected switch
            {
                { PlatformId: 3, EncodingId: 0 } => TryGetSymbolGlyph(_primary, codePoint, out glyphId),
                { PlatformId: 1 } => TryGetMacGlyph(_primary, codePoint, out glyphId),
                _ => _primary.TryGetGlyph((uint)codePoint, out glyphId),
            };
            if (found)
            {
                return true;
            }
        }

        foreach (CmapSubtable subtable in _manyToOne)
        {
            if (subtable.TryGetGlyph((uint)codePoint, out glyphId))
            {
                return true;
            }
        }

        glyphId = 0;
        return false;
    }

    /// <summary>
    /// Adds every code point that <see cref="TryGetGlyph(int, out ushort)"/> maps to a glyph to a set (FR-LYT-044): the codes of the
    /// chosen subtable (for a symbol subtable also the codes U+0020 to U+00FF that its U+F020 to U+F0FF codes answer, for a Mac OS Roman
    /// subtable the characters of the codes it maps), then those of the format 13 subtables.
    /// </summary>
    /// <param name="builder">The set.</param>
    public void AddCoverage(CodePointSetBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (_primary is not null && _primaryRecord is { } selected)
        {
            if (selected.PlatformId != 1)
            {
                _primary.AddCodes(builder);
            }

            if (selected is { PlatformId: 3, EncodingId: 0 })
            {
                for (int code = 0x20; code <= 0xFF; code++)
                {
                    if (_primary.TryGetGlyph((uint)(code + 0xF000), out _))
                    {
                        builder.Add(code);
                    }
                }
            }
            else if (selected.PlatformId == 1)
            {
                // The codes of the subtable are bytes, not characters: add the characters that map to them.
                for (int code = 0; code <= 0xFF; code++)
                {
                    char character = MacRomanEncoding.ToChar((byte)code);
                    if (MacRomanEncoding.TryGetByte(character, out byte mapped) && _primary.TryGetGlyph(mapped, out _))
                    {
                        builder.Add(character);
                    }
                }
            }
        }

        foreach (CmapSubtable subtable in _manyToOne)
        {
            subtable.AddCodes(builder);
        }
    }

    /// <summary>Maps a code point through the symbol subtable (platform 3, encoding 0) with the symbol rule of FR-LYT-011, whatever subtable normal lookups use.</summary>
    /// <param name="codePoint">The code point: U+0020 to U+00FF is moved to U+F020 to U+F0FF first.</param>
    /// <param name="glyphId">The glyph ID, 0 when not mapped.</param>
    /// <returns><see langword="true"/> when the font has a symbol subtable that maps the code point.</returns>
    public bool TryGetSymbolGlyph(int codePoint, out ushort glyphId)
    {
        glyphId = 0;
        return _symbol is not null && (uint)codePoint <= MaxCodePoint && TryGetSymbolGlyph(_symbol, codePoint, out glyphId);
    }

    /// <summary>Looks up a variation sequence in the format 14 subtable.</summary>
    /// <param name="codePoint">The base character.</param>
    /// <param name="variationSelector">The variation selector.</param>
    /// <param name="glyphId">The glyph ID when the result is <see cref="CmapVariationResult.Glyph"/>; otherwise 0.</param>
    /// <returns>Whether the sequence is a default variation, a non-default one with a glyph, or not listed.</returns>
    public CmapVariationResult TryGetVariation(int codePoint, int variationSelector, out ushort glyphId)
    {
        glyphId = 0;
        return _variations is null ? CmapVariationResult.NotFound : _variations.Lookup(codePoint, variationSelector, out glyphId);
    }

    /// <summary>
    /// Maps a variation sequence to its glyph: the glyph of a non-default sequence, or for a default sequence the glyph of the base
    /// character. A caller that wants to fall back to the base character for sequences the font does not list tests the result and
    /// calls <see cref="TryGetGlyph(int, out ushort)"/>.
    /// </summary>
    /// <param name="codePoint">The base character.</param>
    /// <param name="variationSelector">The variation selector.</param>
    /// <param name="glyphId">The glyph ID, 0 when not mapped.</param>
    /// <returns><see langword="true"/> when the font lists the sequence and a glyph results.</returns>
    public bool TryGetGlyph(int codePoint, int variationSelector, out ushort glyphId)
    {
        switch (TryGetVariation(codePoint, variationSelector, out glyphId))
        {
            case CmapVariationResult.Glyph:
                return true;
            case CmapVariationResult.UseDefaultGlyph:
                return TryGetGlyph(codePoint, out glyphId);
            default:
                glyphId = 0;
                return false;
        }
    }

    private static bool TryGetSymbolGlyph(CmapSubtable subtable, int codePoint, out ushort glyphId)
    {
        if (codePoint is >= 0x20 and <= 0xFF && subtable.TryGetGlyph((uint)(codePoint + 0xF000), out glyphId))
        {
            return true;
        }

        return subtable.TryGetGlyph((uint)codePoint, out glyphId);
    }

    private static bool TryGetMacGlyph(CmapSubtable subtable, int codePoint, out ushort glyphId)
    {
        if (MacRomanEncoding.TryGetByte(codePoint, out byte code))
        {
            return subtable.TryGetGlyph(code, out glyphId);
        }

        glyphId = 0;
        return false;
    }

    private static CmapVariationSubtable? ParseVariations(ReadOnlyMemory<byte> data, CmapEncodingRecord[] records, int glyphCount, in TableDiagnostics diagnostics)
    {
        int index = Array.FindIndex(records, static record => record.PlatformId == 0 && record.EncodingId == 5);
        if (index < 0)
        {
            index = Array.FindIndex(records, static record => record.Format == 14);
        }

        return index < 0
            ? null
            : CmapVariationSubtable.Parse(data.Slice((int)records[index].Offset), (int)records[index].Offset, glyphCount, diagnostics);
    }

    private static List<int> OrderCandidates(CmapEncodingRecord[] records)
    {
        // Stable insertion by priority: a font has few records.
        var order = new List<int>();
        for (int i = 0; i < records.Length; i++)
        {
            int priority = Priority(records[i]);
            if (priority < 0)
            {
                continue;
            }

            int at = order.Count;
            while (at > 0 && Priority(records[order[at - 1]]) > priority)
            {
                at--;
            }

            order.Insert(at, i);
        }

        return order;
    }

    private static int Priority(CmapEncodingRecord record)
    {
        return (record.PlatformId, record.EncodingId) switch
        {
            (3, 10) => 0,
            (0, 6) => 1,
            (0, 4) => 2,
            (3, 1) => 3,
            (0, 3) => 4,
            (0, 1) => 5,
            (0, 0) => 6,
            (3, 0) => 7,
            (1, 0) => 8,
            _ => -1,
        };
    }
}
