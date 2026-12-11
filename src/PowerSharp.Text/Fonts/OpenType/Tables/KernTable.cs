// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>The formats of <c>kern</c> subtables that are read.</summary>
internal enum KernSubtableFormat
{
    /// <summary>Format 0: a sorted list of glyph pairs with values.</summary>
    OrderedPairs = 0,

    /// <summary>Format 2 (Microsoft version 0 only): a two-dimensional array of class pairs.</summary>
    ClassArray = 2,
}

/// <summary>One horizontal, in-stream subtable of the <c>kern</c> table; see <see cref="KernTable"/>.</summary>
internal abstract class KernSubtable
{
    private protected KernSubtable(bool isMinimum, bool isOverride)
    {
        IsMinimum = isMinimum;
        IsOverride = isOverride;
    }

    /// <summary>Gets the format of the subtable.</summary>
    public abstract KernSubtableFormat Format { get; }

    /// <summary>Gets a value indicating whether the values are minimums that limit the accumulated adjustment instead of kerning values.</summary>
    public bool IsMinimum { get; }

    /// <summary>Gets a value indicating whether a value of this subtable replaces the value accumulated so far instead of adding to it.</summary>
    public bool IsOverride { get; }

    /// <summary>Looks a pair up.</summary>
    /// <param name="left">The glyph ID of the left glyph.</param>
    /// <param name="right">The glyph ID of the right glyph.</param>
    /// <param name="value">The value in font units; positive moves the glyphs apart.</param>
    /// <returns><see langword="true"/> when the subtable has a value for the pair.</returns>
    public abstract bool TryGetValue(int left, int right, out int value);
}

/// <summary>
/// The kerning table <c>kern</c> (OpenType 1.9.1, "kern"; chapter 12 section 4.1, FR-LYT-017): Microsoft version 0 with subtable
/// formats 0 and 2, and Apple version 1.0 (<c>0x00010000</c>) with format 0 (P2). Only horizontal, in-stream subtables are kept:
/// vertical and cross-stream subtables and the Apple variation subtables are skipped, as are formats that are not read.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="GetKerning"/> accumulates the subtables in the order of the table: a kerning value is added, a value of a subtable with
/// the override bit replaces the sum so far, and a value of a minimum subtable raises the sum to the value when it is smaller (the
/// minimum limits how tight the pair may get; the specification of this library gives no further rule).
/// </para>
/// <para>
/// Faults are repaired and reported with PS1202 (chapter 12 section 6.1.1): a table of an unknown version is ignored, a subtable whose
/// header or data does not fit is dropped, a pair count that does not fit is cut to the pairs that are there, pairs out of order are
/// sorted, and a subtable length that is smaller than its pairs (the length is 16 bits wide, so large lists overflow it) is replaced
/// by the length that the pair count gives. A subtable that is wrong in none of these ways is read as it is. The table is immutable
/// and thread-safe; the subtables keep the bytes of the table.
/// </para>
/// </remarks>
internal sealed class KernTable
{
    /// <summary>The tag <c>kern</c>.</summary>
    public const uint Tag = 0x6B65726E;

    private const int MicrosoftSubtableHeader = 6;
    private const int AppleSubtableHeader = 8;
    private const int Format0Header = 8;
    private const int PairLength = 6;

    private readonly KernSubtable[] _subtables;

    private KernTable(bool isApple, KernSubtable[] subtables, int skipped)
    {
        IsApple = isApple;
        _subtables = subtables;
        SkippedSubtableCount = skipped;
    }

    /// <summary>Gets a value indicating whether the table is the Apple version 1.0; <see langword="false"/> for the Microsoft version 0.</summary>
    public bool IsApple { get; }

    /// <summary>Gets the horizontal in-stream subtables that are read, in the order of the table.</summary>
    public IReadOnlyList<KernSubtable> Subtables => _subtables;

    /// <summary>Gets the number of subtables that were skipped: vertical, cross-stream, variation and unknown formats; dropped faulty subtables are not counted.</summary>
    public int SkippedSubtableCount { get; }

    /// <summary>Reads the <c>kern</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static KernTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, Tag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table; the subtables keep them.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when its header is unusable (PS1202).</returns>
    public static KernTable? Parse(ReadOnlyMemory<byte> data, in TableDiagnostics diagnostics)
    {
        ReadOnlySpan<byte> span = data.Span;
        if (span.Length < 4)
        {
            diagnostics.Fault(0, "The kern table is shorter than its header and is ignored.");
            return null;
        }

        int version = BinaryPrimitives.ReadUInt16BigEndian(span);
        bool apple;
        int count;
        int position;
        if (version == 0)
        {
            apple = false;
            count = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(2));
            position = 4;
        }
        else if (version == 1 && span.Length >= 8 && BinaryPrimitives.ReadUInt16BigEndian(span.Slice(2)) == 0)
        {
            apple = true;
            uint declared = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(4));
            count = (int)Math.Min(declared, (uint)span.Length);
            position = 8;
        }
        else
        {
            diagnostics.Fault(0, "The kern table version " + version.ToString(CultureInfo.InvariantCulture) + " is not known; the table is ignored.");
            return null;
        }

        int headerLength = apple ? AppleSubtableHeader : MicrosoftSubtableHeader;
        var subtables = new List<KernSubtable>();
        int skipped = 0;
        for (int index = 0; index < count; index++)
        {
            if (span.Length - position < headerLength)
            {
                diagnostics.Fault(position, "The kern table ends before the last subtable header; the subtables that are missing are dropped.");
                break;
            }

            ReadOnlySpan<byte> header = span.Slice(position);
            long declaredLength;
            int format;
            bool horizontal;
            bool crossStream;
            bool minimum;
            bool overrides;
            bool variation = false;
            if (apple)
            {
                declaredLength = BinaryPrimitives.ReadUInt32BigEndian(header);
                int coverage = BinaryPrimitives.ReadUInt16BigEndian(header.Slice(4));
                format = coverage & 0xFF;
                horizontal = (coverage & 0x8000) == 0;
                crossStream = (coverage & 0x4000) != 0;
                variation = (coverage & 0x2000) != 0;
                minimum = false;
                overrides = false;
            }
            else
            {
                declaredLength = BinaryPrimitives.ReadUInt16BigEndian(header.Slice(2));
                int coverage = BinaryPrimitives.ReadUInt16BigEndian(header.Slice(4));
                format = coverage >> 8;
                horizontal = (coverage & 0x0001) != 0;
                minimum = (coverage & 0x0002) != 0;
                crossStream = (coverage & 0x0004) != 0;
                overrides = (coverage & 0x0008) != 0;
            }

            int available = span.Length - position;
            bool readable = horizontal && !crossStream && !variation && (format == 0 || (format == 2 && !apple));
            long length = declaredLength;
            if (format == 0 && readable && available >= headerLength + Format0Header)
            {
                // The length field has 16 bits in the Microsoft table: a long pair list overflows it, so the pair count decides.
                long needed = headerLength + Format0Header + ((long)Math.Min(ReadUInt16(header, headerLength), (available - headerLength - Format0Header) / PairLength) * PairLength);
                if (length < needed)
                {
                    diagnostics.Fault(position, "The kern subtable length is smaller than its pairs; the length of the pairs is used.");
                    length = needed;
                }
            }

            if (length < headerLength || length > available)
            {
                if (!readable)
                {
                    // A subtable that is skipped anyway: its length decides where the next one starts, so a bad one ends the table.
                    diagnostics.Fault(position, "A kern subtable has a length that does not fit the table; the subtables from here on are dropped.");
                    break;
                }

                diagnostics.Fault(position, "A kern subtable has a length that does not fit the table; the rest of the table is used.");
                length = available;
            }

            if (!readable)
            {
                skipped++;
                position += (int)length;
                continue;
            }

            ReadOnlyMemory<byte> body = data.Slice(position + headerLength, (int)length - headerLength);
            KernSubtable? subtable = format == 0
                ? KernFormat0.Parse(body, minimum, overrides, diagnostics, position + headerLength)
                : KernFormat2.Parse(data.Slice(position, (int)length), headerLength, minimum, overrides, diagnostics, position);
            if (subtable is not null)
            {
                subtables.Add(subtable);
            }

            position += (int)length;
        }

        return new KernTable(apple, [.. subtables], skipped);
    }

    /// <summary>Gets the kerning of a glyph pair.</summary>
    /// <param name="left">The glyph ID of the left glyph.</param>
    /// <param name="right">The glyph ID of the right glyph.</param>
    /// <returns>The adjustment in font units, accumulated over the subtables; positive moves the glyphs apart, negative together; 0 for a pair without a value.</returns>
    public int GetKerning(int left, int right)
    {
        int total = 0;
        foreach (KernSubtable subtable in _subtables)
        {
            if (!subtable.TryGetValue(left, right, out int value))
            {
                continue;
            }

            if (subtable.IsOverride)
            {
                total = value;
            }
            else if (subtable.IsMinimum)
            {
                total = Math.Max(total, value);
            }
            else
            {
                total += value;
            }
        }

        return total;
    }

    private static int ReadUInt16(ReadOnlySpan<byte> data, int position)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(data.Slice(position));
    }

    /// <summary>Format 0: the list of pairs, sorted by the 32-bit key of left and right glyph.</summary>
    private sealed class KernFormat0 : KernSubtable
    {
        private readonly ReadOnlyMemory<byte> _pairs;

        private KernFormat0(ReadOnlyMemory<byte> pairs, bool isMinimum, bool isOverride)
            : base(isMinimum, isOverride)
        {
            _pairs = pairs;
        }

        public override KernSubtableFormat Format => KernSubtableFormat.OrderedPairs;

        public static KernFormat0? Parse(ReadOnlyMemory<byte> body, bool minimum, bool overrides, in TableDiagnostics diagnostics, int offset)
        {
            ReadOnlySpan<byte> span = body.Span;
            if (span.Length < Format0Header)
            {
                diagnostics.Fault(offset, "A kern format 0 subtable is shorter than its header and is dropped.");
                return null;
            }

            int count = ReadUInt16(span, 0);
            int fit = (span.Length - Format0Header) / PairLength;
            if (count > fit)
            {
                diagnostics.Fault(offset + span.Length, "A kern format 0 subtable is shorter than its pair count; the pairs that are missing are dropped.");
                count = fit;
            }

            ReadOnlyMemory<byte> pairs = body.Slice(Format0Header, count * PairLength);
            if (IsSorted(pairs.Span))
            {
                return new KernFormat0(pairs, minimum, overrides);
            }

            diagnostics.Fault(offset + Format0Header, "The pairs of a kern format 0 subtable are not sorted; they are sorted.");
            return new KernFormat0(Sort(pairs.Span), minimum, overrides);
        }

        public override bool TryGetValue(int left, int right, out int value)
        {
            value = 0;
            if ((uint)left > ushort.MaxValue || (uint)right > ushort.MaxValue)
            {
                return false;
            }

            uint key = ((uint)left << 16) | (uint)right;
            ReadOnlySpan<byte> pairs = _pairs.Span;
            int low = 0;
            int high = (pairs.Length / PairLength) - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) / 2);
                ReadOnlySpan<byte> pair = pairs.Slice(middle * PairLength, PairLength);
                uint candidate = BinaryPrimitives.ReadUInt32BigEndian(pair);
                if (candidate == key)
                {
                    value = BinaryPrimitives.ReadInt16BigEndian(pair.Slice(4));
                    return true;
                }

                if (candidate < key)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return false;
        }

        private static bool IsSorted(ReadOnlySpan<byte> pairs)
        {
            uint previous = 0;
            for (int i = 0; i < pairs.Length / PairLength; i++)
            {
                uint key = BinaryPrimitives.ReadUInt32BigEndian(pairs.Slice(i * PairLength));
                if (i > 0 && key <= previous)
                {
                    return false;
                }

                previous = key;
            }

            return true;
        }

        private static ReadOnlyMemory<byte> Sort(ReadOnlySpan<byte> pairs)
        {
            int count = pairs.Length / PairLength;
            int[] order = new int[count];
            for (int i = 0; i < count; i++)
            {
                order[i] = i;
            }

            byte[] source = pairs.ToArray();
            Array.Sort(order, (a, b) =>
            {
                uint keyA = BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(a * PairLength));
                uint keyB = BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(b * PairLength));
                int compare = keyA.CompareTo(keyB);
                return compare != 0 ? compare : a.CompareTo(b);
            });

            // The first pair of a duplicated key wins, as a search that stops at the first hit would give it.
            byte[] sorted = new byte[pairs.Length];
            int written = 0;
            uint last = 0;
            for (int i = 0; i < count; i++)
            {
                uint key = BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(order[i] * PairLength));
                if (written > 0 && key == last)
                {
                    continue;
                }

                source.AsSpan(order[i] * PairLength, PairLength).CopyTo(sorted.AsSpan(written * PairLength));
                last = key;
                written++;
            }

            return sorted.AsMemory(0, written * PairLength);
        }
    }

    /// <summary>Format 2: left and right class tables that index a two-dimensional array of values.</summary>
    private sealed class KernFormat2 : KernSubtable
    {
        private const int ClassTableHeader = 4;

        private readonly ReadOnlyMemory<byte> _data;
        private readonly int _leftTable;
        private readonly int _rightTable;
        private readonly int _array;

        private KernFormat2(ReadOnlyMemory<byte> data, int leftTable, int rightTable, int array, bool isMinimum, bool isOverride)
            : base(isMinimum, isOverride)
        {
            _data = data;
            _leftTable = leftTable;
            _rightTable = rightTable;
            _array = array;
        }

        public override KernSubtableFormat Format => KernSubtableFormat.ClassArray;

        public static KernFormat2? Parse(ReadOnlyMemory<byte> subtable, int headerLength, bool minimum, bool overrides, in TableDiagnostics diagnostics, int offset)
        {
            ReadOnlySpan<byte> span = subtable.Span;
            if (span.Length < headerLength + 8)
            {
                diagnostics.Fault(offset, "A kern format 2 subtable is shorter than its header and is dropped.");
                return null;
            }

            int left = ReadUInt16(span, headerLength + 2);
            int right = ReadUInt16(span, headerLength + 4);
            int array = ReadUInt16(span, headerLength + 6);
            if (!ClassTableFits(span, left) || !ClassTableFits(span, right) || array >= span.Length)
            {
                diagnostics.Fault(offset, "A kern format 2 subtable has a class table or an array outside the subtable and is dropped.");
                return null;
            }

            return new KernFormat2(subtable, left, right, array, minimum, overrides);
        }

        public override bool TryGetValue(int left, int right, out int value)
        {
            value = 0;
            ReadOnlySpan<byte> span = _data.Span;
            int leftClass = ClassValue(span, _leftTable, left);
            int rightClass = ClassValue(span, _rightTable, right);
            if (leftClass == 0 || rightClass == 0)
            {
                return false;
            }

            // The class values are the byte offsets of the row and the column from the start of the array.
            long position = (long)_array + leftClass + rightClass;
            if (position + 2 > span.Length)
            {
                return false;
            }

            value = BinaryPrimitives.ReadInt16BigEndian(span.Slice((int)position));
            return true;
        }

        private static bool ClassTableFits(ReadOnlySpan<byte> span, int table)
        {
            return table != 0 && table + ClassTableHeader <= span.Length && table + ClassTableHeader + (ReadUInt16(span, table + 2) * 2L) <= span.Length;
        }

        private static int ClassValue(ReadOnlySpan<byte> span, int table, int glyph)
        {
            int first = ReadUInt16(span, table);
            int index = glyph - first;
            return index >= 0 && index < ReadUInt16(span, table + 2) ? ReadUInt16(span, table + ClassTableHeader + (index * 2)) : 0;
        }
    }
}
