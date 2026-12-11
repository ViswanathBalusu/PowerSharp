// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The bytes of the source that one entry occupies: from the start of its local header to the end of its data and its data descriptor
/// (spec 06 section 6.2).
/// </summary>
/// <param name="EntryIndex">The index of the entry in the central directory; it names the slot of the entry in the result of <see cref="ZipOverlapDetector.Mark"/>.</param>
/// <param name="Start">The offset of the first occupied byte: the start of the local header.</param>
/// <param name="End">The offset after the last occupied byte; greater than <paramref name="Start"/>.</param>
internal readonly record struct ZipOccupiedRange(int EntryIndex, long Start, long End);

/// <summary>
/// The overlap algorithm of spec 06 section 6.2 (FR-PKG-032): finds the entries whose occupied range overlaps the range of another entry or
/// reaches into the central directory. Such archives are how overlapping-entry bombs are built: many central directory entries share one compressed
/// stream, so a small file expands to a multiple of its size for every entry that is read.
/// </summary>
/// <remarks>
/// <para>
/// The ranges are sorted by start, with the entry index as the tie-break so that the result never depends on the sort, and swept once while the
/// range that reaches furthest is remembered. A range that starts before that furthest end overlaps the range that owns it, and both are marked, so
/// both entries of a pair become unreadable. Every entry that overlaps any other entry is marked: when an entry <c>j</c> overlaps a later entry
/// <c>k</c>, the sweep marks <c>k</c> and the owner <c>h</c> of the furthest end at that point; if <c>h</c> is not <c>j</c> it started at or
/// after <c>j</c>, hence <c>j</c> was marked when it was swept itself or when <c>h</c> was, by induction on the distance. The work is
/// <c>O(n log n)</c> for the sort and <c>O(n)</c> for the sweep, and nothing is allocated: the caller's span is sorted in place and the result is
/// written into the caller's span.
/// </para>
/// <para>
/// Ranges that only touch (the end of one is the start of the next) do not overlap: entries are laid out back to back by every writer.
/// </para>
/// </remarks>
internal static class ZipOverlapDetector
{
    /// <summary>
    /// Marks the entries that overlap another entry or the central directory.
    /// </summary>
    /// <param name="ranges">The occupied ranges of the entries that are candidates; they are sorted in place by start offset and entry index.</param>
    /// <param name="centralDirectoryStart">The offset where the central directory starts; a range that ends after it overlaps the directory.</param>
    /// <param name="overlapping">One slot per entry, indexed by <see cref="ZipOccupiedRange.EntryIndex"/>; the slots of overlapping entries are set to <see langword="true"/>, the others are left as they are.</param>
    /// <returns>The number of slots that this call changed from <see langword="false"/> to <see langword="true"/>.</returns>
    /// <exception cref="IndexOutOfRangeException">An <see cref="ZipOccupiedRange.EntryIndex"/> does not index <paramref name="overlapping"/>.</exception>
    public static int Mark(Span<ZipOccupiedRange> ranges, long centralDirectoryStart, Span<bool> overlapping)
    {
        ranges.Sort(static (left, right) =>
        {
            int byStart = left.Start.CompareTo(right.Start);
            return byStart != 0 ? byStart : left.EntryIndex.CompareTo(right.EntryIndex);
        });

        int marked = 0;
        long furthestEnd = long.MinValue;
        int furthestOwner = -1;
        foreach (ZipOccupiedRange range in ranges)
        {
            bool overlaps = false;
            if (range.Start < furthestEnd)
            {
                marked += Set(overlapping, furthestOwner);
                overlaps = true;
            }

            if (range.End > centralDirectoryStart)
            {
                overlaps = true;
            }

            if (overlaps)
            {
                marked += Set(overlapping, range.EntryIndex);
            }

            if (range.End > furthestEnd)
            {
                furthestEnd = range.End;
                furthestOwner = range.EntryIndex;
            }
        }

        return marked;
    }

    private static int Set(Span<bool> overlapping, int index)
    {
        ref bool slot = ref overlapping[index];
        if (slot)
        {
            return 0;
        }

        slot = true;
        return 1;
    }
}
