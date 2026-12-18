// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.FileStructure;

/// <summary>What <see cref="XrefTableReader.TryRead"/> made of the bytes at an offset.</summary>
internal enum XrefTableStatus : byte
{
    /// <summary>A classic cross-reference section was read.</summary>
    Read = 0,

    /// <summary>The bytes at the offset are not the <c>xref</c> keyword, so they may be a cross-reference stream (FR-IMP-043), which the caller tries next.</summary>
    NotATable,

    /// <summary>The bytes start a table that cannot be read: the file needs repair (FR-IMP-050), which reports PS3101; the reader reports nothing then.</summary>
    Damaged,
}

/// <summary>
/// One entry of a classic cross-reference table (ISO 32000-2 section 7.5.4): an object number and either the offset and generation of an object in use
/// or, for a free object, the next object of the free list and the generation that a reuse of the number gets.
/// </summary>
/// <param name="ObjectNumber">The object number: the first number of the subsection plus the index of the entry in it.</param>
/// <param name="InUse"><see langword="true"/> for an <c>n</c> entry, <see langword="false"/> for an <c>f</c> entry.</param>
/// <param name="Offset">
/// For an entry in use, the byte offset of the object header (<c>N G obj</c>) in the file as the table states it; for a free entry, the object number of the
/// next free object (0 ends the list), which <see cref="NextFree"/> returns.
/// </param>
/// <param name="Generation">The generation number of the object in use, or of the free entry (65535 for object 0 and for objects that are never reused).</param>
internal readonly record struct XrefTableEntry(int ObjectNumber, bool InUse, long Offset, int Generation)
{
    /// <summary>Gets the number of the next free object of a free entry (the head of the free list is object 0); 0 for an entry in use.</summary>
    public long NextFree => InUse ? 0 : Offset;

    /// <summary>Returns the entry in the form that the <see cref="PdfObjectStore"/> locates objects by: in use at the offset, or free.</summary>
    /// <returns>The store entry; a free entry carries nothing else, which the store does not need.</returns>
    public PdfXrefEntry ToEntry()
    {
        return InUse ? PdfXrefEntry.InUse(Offset, Generation) : PdfXrefEntry.Free;
    }
}

/// <summary>One classic cross-reference section as <see cref="XrefTableReader"/> read it: its entries, and the trailer that follows them.</summary>
internal sealed class XrefTableSection
{
    private readonly XrefTableEntry[] _entries;

    internal XrefTableSection(long offset, XrefTableEntry[] entries, long trailerOffset, PdfDictionary trailer, long endOffset, int toleratedCount)
    {
        Offset = offset;
        _entries = entries;
        TrailerOffset = trailerOffset;
        Trailer = trailer;
        EndOffset = endOffset;
        ToleratedCount = toleratedCount;
    }

    /// <summary>Gets the offset of the first byte read: where the section was said to be.</summary>
    public long Offset { get; }

    /// <summary>Gets the entries of all subsections, one per object number, in object-number order. The free entries are the free list.</summary>
    public IReadOnlyList<XrefTableEntry> Entries => _entries;

    /// <summary>Gets the highest object number that the section lists; 0 when it lists none. The trailer's <c>/Size</c> is separate, and may be wrong.</summary>
    public int HighestObjectNumber => _entries.Length == 0 ? 0 : _entries[^1].ObjectNumber;

    /// <summary>Gets the offset of the <c>trailer</c> keyword.</summary>
    public long TrailerOffset { get; }

    /// <summary>
    /// Gets the trailer dictionary as it was written (ISO 32000-2 section 7.5.5), unvalidated: whether <c>/Root</c> and <c>/Size</c> are there, and
    /// following <c>/Prev</c> and <c>/XRefStm</c>, is the business of the trailer chain (T31.03.03).
    /// </summary>
    public PdfDictionary Trailer { get; }

    /// <summary>Gets the offset after the trailer dictionary.</summary>
    public long EndOffset { get; }

    /// <summary>Gets the number of deviations from the standard that were tolerated and reported as PS3104.</summary>
    public int ToleratedCount { get; }

    /// <summary>Finds the entry of an object number.</summary>
    /// <param name="objectNumber">The object number.</param>
    /// <param name="entry">The entry, when the section lists the number.</param>
    /// <returns><see langword="true"/> when the section lists the object number.</returns>
    public bool TryGetEntry(int objectNumber, out XrefTableEntry entry)
    {
        int low = 0;
        int high = _entries.Length - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            int found = _entries[middle].ObjectNumber;
            if (found == objectNumber)
            {
                entry = _entries[middle];
                return true;
            }

            if (found < objectNumber)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        entry = default;
        return false;
    }
}

/// <summary>
/// Reads a classic cross-reference section (ISO 32000-2 section 7.5.4, spec 31 FR-IMP-041): the <c>xref</c> keyword, subsections <c>first count</c> with their
/// entries, and the <c>trailer</c> dictionary.
/// </summary>
/// <remarks>
/// <para>
/// An entry is 20 bytes: ten digits of offset, a space, five digits of generation, a space, <c>n</c> or <c>f</c>, and a two-byte end of line (space and line
/// feed, space and carriage return, or carriage return and line feed). Producers get this wrong, so the reader takes the entry as three fields separated by
/// white space and tolerates what follows from that: entries of 19 bytes (a lone end-of-line byte), of 21 bytes (space, carriage return, line feed),
/// fields that are not zero-padded and other runs of white space. Each such entry is counted in <see cref="XrefTableSection.ToleratedCount"/> and reported
/// as PS3104 (<c>PdfSyntaxRecovered</c>), with the other tolerated deviations: an entry for object 0 that is not free is ignored, an entry in use at offset 0
/// is read as free, an object number listed twice takes its later entry, and a generation above 65535 is kept. The PS3104 is reported once for the
/// section, with the number of deviations as its count, and only when the section was read.
/// </para>
/// <para>
/// What cannot be read is <see cref="XrefTableStatus.Damaged"/>, with no diagnostic: a subsection header that is not two numbers, a count above what the
/// bytes after it could hold, object numbers beyond <see cref="int.MaxValue"/>, an entry that is not three fields, fewer entries than the count says,
/// a missing <c>trailer</c> keyword, and a trailer that is not a dictionary that its <c>&gt;&gt;</c> closes. The caller repairs the file by scanning it, which
/// reports PS3101 (FR-IMP-050). Entries are not taken from a damaged table, because an off-by-one subsection header would shift every object number
/// (the object found at an offset is checked against the number looked for, FR-IMP-046, but a wrong table is better not read than read in part).
/// </para>
/// <para>
/// Every size is checked before anything is allocated: a count that the remaining bytes cannot hold (at least 6 bytes per entry) is damage, and the number
/// of entries a section claims is checked against <see cref="PdfImportLimits.MaxObjects"/> through the guard, which throws
/// <see cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"/> for a table that lists more.
/// </para>
/// </remarks>
internal static class XrefTableReader
{
    // The shortest entry that the tolerant reader accepts is "0 0 n" and a separator: 6 bytes. A count above remaining / 6 cannot be true.
    private const int MinEntryBytes = 6;

    // A generation of 5 digits and an offset of 10 are written; more digits are tolerated up to what a long and an int hold.
    private const int MaxOffsetDigits = 19;
    private const int MaxGenerationDigits = 10;
    private const int MaxCountDigits = 10;

    private const int StandardOffsetDigits = 10;
    private const int StandardGenerationDigits = 5;
    private const int MaxStandardGeneration = 65535;

    private static ReadOnlySpan<byte> XrefKeyword => "xref"u8;

    private static ReadOnlySpan<byte> TrailerKeyword => "trailer"u8;

    /// <summary>Reads the classic cross-reference section at an offset.</summary>
    /// <param name="file">The whole file.</param>
    /// <param name="offset">The offset of the section, from <c>startxref</c> or <c>/Prev</c>; white space before the keyword is skipped.</param>
    /// <param name="names">The name table of the document for the names of the trailer, or <see langword="null"/> for a new one.</param>
    /// <param name="guard">The guard of the import: it checks <see cref="PdfImportLimits.MaxObjects"/> and cancellation, and its aggregator receives PS3104.</param>
    /// <param name="limits">The limits of the import, or <see langword="null"/> for the defaults.</param>
    /// <param name="section">The section, when the method returns <see cref="XrefTableStatus.Read"/>.</param>
    /// <returns>What the bytes at the offset were.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="guard"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The table lists more entries than <see cref="PdfImportLimits.MaxObjects"/>, or the time budget of the operation is spent.</exception>
    /// <exception cref="OperationCanceledException">The token of the guard is cancelled.</exception>
    public static XrefTableStatus TryRead(ReadOnlySpan<byte> file, long offset, PdfNameTable? names, LimitGuard guard, PdfImportLimits? limits, out XrefTableSection? section)
    {
        ArgumentNullException.ThrowIfNull(guard);
        section = null;
        if (offset < 0 || offset >= file.Length)
        {
            return XrefTableStatus.Damaged;
        }

        limits ??= PdfImportLimits.Default;
        int position = (int)offset;
        _ = SkipWhiteSpace(file, ref position);
        if (!IsKeyword(file, position, XrefKeyword))
        {
            return XrefTableStatus.NotATable;
        }

        position += XrefKeyword.Length;
        ImportLimit maxObjects = limits[PdfLimitKind.MaxObjects];
        var entries = new Dictionary<int, XrefTableEntry>();
        long claimed = 0;
        int tolerated = 0;
        while (true)
        {
            guard.Tick();
            _ = SkipWhiteSpace(file, ref position);
            if (IsKeyword(file, position, TrailerKeyword))
            {
                break;
            }

            // The subsection header: two numbers and an end of line.
            if (!TryReadNumber(file, ref position, MaxCountDigits, out long first)
                || SkipWhiteSpace(file, ref position) == 0
                || !TryReadNumber(file, ref position, MaxCountDigits, out long count)
                || SkipWhiteSpace(file, ref position) == 0
                || first >= int.MaxValue
                || count > int.MaxValue
                || (count > 0 && first + count - 1 >= int.MaxValue)
                || count * MinEntryBytes > file.Length - position)
            {
                return XrefTableStatus.Damaged;
            }

            claimed += count;
            _ = guard.Check(maxObjects, claimed);
            for (long index = 0; index < count; index++)
            {
                guard.Tick();
                if (!TryReadEntry(file, ref position, (int)(first + index), out XrefTableEntry entry, out bool standard))
                {
                    return XrefTableStatus.Damaged;
                }

                if (!standard)
                {
                    tolerated++;
                }

                if (entry.ObjectNumber == 0 && entry.InUse)
                {
                    // An entry in use for object 0 is meaningless: object 0 heads the free list.
                    continue;
                }

                if (!entries.TryAdd(entry.ObjectNumber, entry))
                {
                    tolerated++;
                    entries[entry.ObjectNumber] = entry;
                }
            }
        }

        int trailerOffset = position;
        position += TrailerKeyword.Length;
        var parser = new PdfObjectParser(file, names ?? new PdfNameTable(limits, guard), guard, limits);
        parser.Seek(position);
        if (parser.ReadObject() is not PdfDictionary trailer || !EndsWithDictionaryEnd(file, parser.Position))
        {
            return XrefTableStatus.Damaged;
        }

        var sorted = new XrefTableEntry[entries.Count];
        entries.Values.CopyTo(sorted, 0);
        Array.Sort(sorted, static (a, b) => a.ObjectNumber.CompareTo(b.ObjectNumber));
        if (tolerated > 0)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered, count: tolerated);
        }

        section = new XrefTableSection(offset, sorted, trailerOffset, trailer, parser.Position, tolerated);
        return XrefTableStatus.Read;
    }

    // One entry: offset, generation, n or f, and the white space that follows. standard is true for the 20-byte form of the standard.
    private static bool TryReadEntry(ReadOnlySpan<byte> file, ref int position, int objectNumber, out XrefTableEntry entry, out bool standard)
    {
        entry = default;
        standard = false;
        _ = SkipWhiteSpace(file, ref position);
        int offsetStart = position;
        if (!TryReadNumber(file, ref position, MaxOffsetDigits, out long offsetValue))
        {
            return false;
        }

        bool conforming = position - offsetStart == StandardOffsetDigits;
        int first = SkipWhiteSpace(file, ref position);
        conforming &= first == 1 && file[position - 1] == (byte)' ';
        int generationStart = position;
        if (first == 0 || !TryReadNumber(file, ref position, MaxGenerationDigits, out long generationValue) || generationValue > int.MaxValue)
        {
            return false;
        }

        conforming &= position - generationStart == StandardGenerationDigits && generationValue <= MaxStandardGeneration;
        int second = SkipWhiteSpace(file, ref position);
        conforming &= second == 1 && position > 0 && file[position - 1] == (byte)' ';
        if (second == 0 || position >= file.Length || file[position] is not ((byte)'n' or (byte)'f'))
        {
            return false;
        }

        bool inUse = file[position] == (byte)'n';
        position++;

        // The end of the entry: white space that the standard makes two bytes, in one of three forms.
        int endStart = position;
        int run = SkipWhiteSpace(file, ref position);
        if (run == 0 && position < file.Length)
        {
            return false;
        }

        ReadOnlySpan<byte> end = file.Slice(endStart, run);
        conforming &= end.SequenceEqual(" \n"u8) || end.SequenceEqual(" \r"u8) || end.SequenceEqual("\r\n"u8);
        if (inUse && objectNumber == 0)
        {
            // Object 0 heads the free list; the caller ignores an entry in use for it.
            conforming = false;
        }
        else if (inUse && offsetValue == 0)
        {
            // Nothing can be at offset 0, where the header is; such an entry is a free one that a producer marked wrongly.
            inUse = false;
            conforming = false;
        }

        entry = new XrefTableEntry(objectNumber, inUse, offsetValue, (int)generationValue);
        standard = conforming;
        return true;
    }

    // Decimal digits, at least one and at most maxDigits; the number must not run into a regular character. The position moves past the digits.
    private static bool TryReadNumber(ReadOnlySpan<byte> file, ref int position, int maxDigits, out long value)
    {
        value = 0;
        int start = position;
        int cursor = position;
        while (cursor < file.Length && file[cursor] is >= (byte)'0' and <= (byte)'9')
        {
            int digit = file[cursor] - (byte)'0';
            if (cursor - start >= maxDigits || value > (long.MaxValue - digit) / 10)
            {
                return false;
            }

            value = (value * 10) + digit;
            cursor++;
        }

        if (cursor == start || (cursor < file.Length && PdfLexer.IsRegular(file[cursor])))
        {
            return false;
        }

        position = cursor;
        return true;
    }

    private static int SkipWhiteSpace(ReadOnlySpan<byte> file, ref int position)
    {
        int start = position;
        while (position < file.Length && PdfLexer.IsWhiteSpace(file[position]))
        {
            position++;
        }

        return position - start;
    }

    // A keyword starts at the position and is not the start of a longer one (trailer<< is the keyword, trailers is not).
    private static bool IsKeyword(ReadOnlySpan<byte> file, int position, ReadOnlySpan<byte> keyword)
    {
        return file.Slice(position).StartsWith(keyword)
            && (position + keyword.Length >= file.Length || !PdfLexer.IsRegular(file[position + keyword.Length]));
    }

    // The parser stops at the end of the input or at a keyword when a dictionary is not closed; a closed one ends with its two angle brackets.
    private static bool EndsWithDictionaryEnd(ReadOnlySpan<byte> file, int position)
    {
        int end = Math.Min(position, file.Length);
        while (end > 0 && PdfLexer.IsWhiteSpace(file[end - 1]))
        {
            end--;
        }

        return end >= 2 && file[end - 1] == (byte)'>' && file[end - 2] == (byte)'>';
    }
}
