// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// Why an entry can or cannot be used as a part: the verdict of <see cref="ZipEntryValidity"/> for one central directory entry.
/// </summary>
internal enum ZipEntryDisposition
{
    /// <summary>The entry is a usable item: its local header and data are inside the archive, it overlaps nothing, it is neither encrypted nor compressed with an unknown method, and its name maps to a part.</summary>
    Readable,

    /// <summary>The name ends with a slash: a folder item, which is not a part. Nothing is read for it and nothing is reported.</summary>
    Folder,

    /// <summary>The name cannot map to a part (FR-PKG-035): the entry is ignored and PS0613 is reported.</summary>
    InvalidName,

    /// <summary>An earlier entry has the same name up to ASCII case (FR-PKG-034): the entry is ignored and PS0612 is reported.</summary>
    DuplicateName,

    /// <summary>The entry is encrypted (FR-PKG-007): it is unreadable and PS0604 is reported.</summary>
    Encrypted,

    /// <summary>The entry uses a method other than stored, Deflate or Deflate64 (FR-PKG-006): it is unreadable and PS0603 is reported.</summary>
    UnsupportedMethod,

    /// <summary>The local header or the data lies outside the archive or outside the area before the central directory (FR-PKG-033): the entry is unreadable and PS0610 is reported.</summary>
    OutOfRange,

    /// <summary>The entry overlaps another entry or the central directory (FR-PKG-032): the entry is unreadable and PS0611 is reported.</summary>
    Overlapping,
}

/// <summary>
/// The verdict for one entry and what the verdict found out about its data.
/// </summary>
/// <param name="Disposition">The verdict.</param>
/// <param name="DataOffset">The absolute offset of the compressed data, computed from the lengths of the local header (FR-PKG-005); -1 when the local header was not read or was not usable.</param>
/// <param name="DescriptorLength">The length of the data descriptor after the data, or 0 when the entry has none.</param>
internal readonly record struct ZipEntryState(ZipEntryDisposition Disposition, long DataOffset, int DescriptorLength)
{
    /// <summary>Gets a value indicating whether the entry can be read as a part.</summary>
    public bool IsReadable => Disposition == ZipEntryDisposition.Readable;
}

/// <summary>
/// Decides which entries of an archive may be read: reads the local headers once each, in offset order, finds the data, runs the overlap algorithm,
/// recognizes data descriptors, and applies the rules for encryption, methods and names (FR-PKG-005 to FR-PKG-007, FR-PKG-013, FR-PKG-032 to
/// FR-PKG-035, FR-PKG-038; spec 06 sections 6.1 steps 4 and 5 and 6.2).
/// </summary>
/// <remarks>
/// <para>
/// An entry that fails a rule does not fail the package: it is marked and reported, the other entries stay usable. The checks run in this order,
/// and an entry keeps the verdict of the first one that fails:
/// </para>
/// <list type="number">
/// <item><description>folder items (a name that ends with a slash) are set aside; they have no data and are not parts;</description></item>
/// <item><description>names that cannot map to a part (FR-PKG-035, PS0613), then names that repeat an earlier one up to ASCII case (FR-PKG-034, PS0612; the first in central directory order is used, whether or not it is itself readable);</description></item>
/// <item><description>encryption (PS0604) and the method (PS0603), both from the central directory, so nothing is read for such entries;</description></item>
/// <item><description>the local header, in the order of the offsets (one read of 30 bytes per entry, FR-PKG-038): a missing or wrong header, or data that does not fit between the header and the end of the source, is out of range (PS0610; a local header that carries the encryption flag is encrypted);</description></item>
/// <item><description>the overlap algorithm over the ranges from the local header to the end of the data and its descriptor (PS0611).</description></item>
/// </list>
/// <para>
/// Out of range and overlapping are told apart by where the entry starts. An entry whose local header starts at or after the central directory, or
/// whose data ends after the end of the source, is out of range (PS0610, FR-PKG-033). An entry that starts before the central directory but whose
/// range ends after it overlaps the directory (PS0611, FR-PKG-032 and spec 06 section 6.2). The two requirements describe the second case
/// differently; this is the reading that gives every entry exactly one code.
/// </para>
/// <para>
/// Nothing here depends on a size that an archive claims: the arrays have one slot per central directory entry (already limited by
/// <c>MaxPackageEntries</c> and by the directory size), each read is at most 30 bytes (24 for a descriptor), and sizes are only compared with
/// the source length, never used as lengths. The work is <c>O(n log n)</c> in the number of entries.
/// </para>
/// </remarks>
internal sealed class ZipEntryValidity
{
    private static readonly AsciiCaseInsensitiveComparer s_nameComparer = new();

    private ZipEntryValidity(ImmutableArray<ZipEntryState> entries)
    {
        Entries = entries;
    }

    /// <summary>Gets the verdicts, one per central directory entry, in directory order: index <c>i</c> belongs to <c>ZipDirectory.Entries[i]</c>.</summary>
    public ImmutableArray<ZipEntryState> Entries { get; }

    /// <summary>Gets the number of entries that can be read.</summary>
    public int ReadableCount
    {
        get
        {
            int count = 0;
            foreach (ZipEntryState state in Entries)
            {
                if (state.IsReadable)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>
    /// Evaluates every entry of a parsed central directory and reports the entries that are not usable.
    /// </summary>
    /// <param name="source">The seekable source that <paramref name="directory"/> was read from. Its position is changed.</param>
    /// <param name="scope">The operation scope: diagnostics and cancellation.</param>
    /// <param name="directory">The central directory.</param>
    /// <returns>The verdicts.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static ZipEntryValidity Evaluate(Stream source, OperationScope scope, ZipDirectory directory)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(directory);

        ImmutableArray<ZipEntryInfo> entries = directory.Entries;
        int count = entries.Length;
        var dispositions = new ZipEntryDisposition[count];
        long[] dataOffsets = new long[count];
        int[] descriptorLengths = new int[count];
        Array.Fill(dataOffsets, -1);
        CancellationCheckpoint checkpoint = scope.Budget.CreateCheckpoint();

        int candidates = ClassifyByDirectory(entries, dispositions, ref checkpoint);

        long directoryStart = directory.EndRecords.CentralDirectoryOffset;
        var ranges = new ZipOccupiedRange[candidates];
        int rangeCount = LocateData(source, entries, dispositions, dataOffsets, descriptorLengths, directoryStart, ranges, ref checkpoint);

        bool[] overlapping = new bool[count];
        ZipOverlapDetector.Mark(ranges.AsSpan(0, rangeCount), directoryStart, overlapping);

        var states = new ZipEntryState[count];
        for (int i = 0; i < count; i++)
        {
            checkpoint.Tick();
            if (overlapping[i])
            {
                dispositions[i] = ZipEntryDisposition.Overlapping;
            }

            states[i] = new ZipEntryState(dispositions[i], dataOffsets[i], descriptorLengths[i]);
            Report(scope, entries[i], dispositions[i]);
        }

        return new ZipEntryValidity(ImmutableCollectionsMarshal.AsImmutableArray(states));
    }

    /// <summary>
    /// Tells whether an item name can map to a part (FR-PKG-035): it is not empty, has no NUL or other control character, no backslash, no
    /// drive letter, and none of its slash-separated segments is empty, <c>.</c> or <c>..</c>.
    /// </summary>
    /// <param name="name">The decoded item name of an entry that is not a folder (a name with a trailing slash has an empty last segment and is not valid here).</param>
    /// <returns><see langword="true"/> when the name may be mapped to a part.</returns>
    public static bool IsValidItemName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty)
        {
            return false;
        }

        if (name.Length >= 2 && char.IsAsciiLetter(name[0]) && name[1] == ':')
        {
            return false;
        }

        int segmentStart = 0;
        for (int i = 0; i <= name.Length; i++)
        {
            if (i == name.Length || name[i] == '/')
            {
                ReadOnlySpan<char> segment = name[segmentStart..i];
                if (segment.IsEmpty || segment.SequenceEqual(".") || segment.SequenceEqual(".."))
                {
                    return false;
                }

                segmentStart = i + 1;
                continue;
            }

            char c = name[i];
            if (c == '\\' || c < ' ' || c is >= '\u007F' and <= '\u009F')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether the method is one that the reader can decompress: stored (0), Deflate (8) or Deflate64 (9), FR-PKG-006.</summary>
    /// <param name="method">The compression method of the entry.</param>
    /// <returns><see langword="true"/> for the three supported methods.</returns>
    public static bool IsReadableMethod(ushort method)
    {
        return method is 0 or 8 or 9;
    }

    // Folders, names, duplicates, encryption and method: everything the central directory alone decides. Returns the number of entries left.
    private static int ClassifyByDirectory(ImmutableArray<ZipEntryInfo> entries, ZipEntryDisposition[] dispositions, ref CancellationCheckpoint checkpoint)
    {
        var seen = new HashSet<string>(s_nameComparer);
        int remaining = 0;
        for (int i = 0; i < entries.Length; i++)
        {
            checkpoint.Tick();
            ZipEntryInfo entry = entries[i];
            if (entry.IsDirectory)
            {
                dispositions[i] = ZipEntryDisposition.Folder;
            }
            else if (!IsValidItemName(entry.Name))
            {
                dispositions[i] = ZipEntryDisposition.InvalidName;
            }
            else if (!seen.Add(entry.Name))
            {
                dispositions[i] = ZipEntryDisposition.DuplicateName;
            }
            else if (entry.IsEncrypted)
            {
                dispositions[i] = ZipEntryDisposition.Encrypted;
            }
            else if (!IsReadableMethod(entry.Method))
            {
                dispositions[i] = ZipEntryDisposition.UnsupportedMethod;
            }
            else
            {
                remaining++;
            }
        }

        return remaining;
    }

    // Reads the local header of every remaining entry once, in the order of the offsets, and records the occupied range of the entries that fit.
    private static int LocateData(
        Stream source,
        ImmutableArray<ZipEntryInfo> entries,
        ZipEntryDisposition[] dispositions,
        long[] dataOffsets,
        int[] descriptorLengths,
        long directoryStart,
        ZipOccupiedRange[] ranges,
        ref CancellationCheckpoint checkpoint)
    {
        var order = new (long Offset, int Index)[ranges.Length];
        int next = 0;
        for (int i = 0; i < dispositions.Length; i++)
        {
            if (dispositions[i] == ZipEntryDisposition.Readable)
            {
                order[next++] = (entries[i].LocalHeaderOffset, i);
            }
        }

        // The tuple compares by offset and then by index, so entries that share a header are read in directory order.
        Array.Sort(order);

        long sourceLength = source.Length;
        int rangeCount = 0;
        foreach ((long offset, int index) in order)
        {
            checkpoint.Tick();
            ZipEntryInfo entry = entries[index];
            if (offset >= directoryStart
                || ZipLocalHeaders.Read(source, offset, out ZipLocalHeader header) != ZipLocalHeaderStatus.Valid)
            {
                dispositions[index] = ZipEntryDisposition.OutOfRange;
                continue;
            }

            if (header.IsEncrypted)
            {
                dispositions[index] = ZipEntryDisposition.Encrypted;
                continue;
            }

            // The offset is below the directory start, which is within the source, so the sum cannot overflow.
            long dataOffset = offset + header.Length;
            if (dataOffset > sourceLength || entry.CompressedSize > sourceLength - dataOffset)
            {
                dispositions[index] = ZipEntryDisposition.OutOfRange;
                continue;
            }

            long dataEnd = dataOffset + entry.CompressedSize;
            int descriptorLength = header.HasDataDescriptor ? ZipLocalHeaders.MeasureDescriptor(source, dataEnd, sourceLength, entry) : 0;
            dataOffsets[index] = dataOffset;
            descriptorLengths[index] = descriptorLength;
            ranges[rangeCount++] = new ZipOccupiedRange(index, offset, dataEnd + descriptorLength);
        }

        return rangeCount;
    }

    private static void Report(OperationScope scope, ZipEntryInfo entry, ZipEntryDisposition disposition)
    {
        DiagnosticDescriptor descriptor;
        long offset = entry.CentralHeaderOffset;
        switch (disposition)
        {
            case ZipEntryDisposition.InvalidName:
                descriptor = DiagnosticDescriptors.InvalidPartName;
                break;
            case ZipEntryDisposition.DuplicateName:
                descriptor = DiagnosticDescriptors.DuplicatePartName;
                break;
            case ZipEntryDisposition.Encrypted:
                descriptor = DiagnosticDescriptors.EncryptedZipEntry;
                break;
            case ZipEntryDisposition.UnsupportedMethod:
                descriptor = DiagnosticDescriptors.UnsupportedCompressionMethod;
                break;
            case ZipEntryDisposition.OutOfRange:
                descriptor = DiagnosticDescriptors.CorruptZipStructure;
                offset = entry.LocalHeaderOffset;
                break;
            case ZipEntryDisposition.Overlapping:
                descriptor = DiagnosticDescriptors.OverlappingZipEntries;
                offset = entry.LocalHeaderOffset;
                break;
            default:
                return;
        }

        // The name is document text: it is sanitized and bounded for the diagnostic.
        scope.Diagnostics.Report(descriptor, new DiagnosticLocation(PartName: MessageText.Sanitize(entry.Name), ByteOffset: offset));
    }

    /// <summary>Compares item names equal when they differ at most in the case of the letters A to Z (FR-PKG-034); other characters compare ordinally.</summary>
    private sealed class AsciiCaseInsensitiveComparer : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y)
        {
            if (ReferenceEquals(x, y))
            {
                return true;
            }

            if (x is null || y is null || x.Length != y.Length)
            {
                return false;
            }

            for (int i = 0; i < x.Length; i++)
            {
                if (Fold(x[i]) != Fold(y[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public int GetHashCode([DisallowNull] string obj)
        {
            // FNV-1a over the folded characters: the same hash in every process.
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in obj)
                {
                    hash = (hash ^ Fold(c)) * 16777619;
                }

                return (int)hash;
            }
        }

        private static char Fold(char c)
        {
            return c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c;
        }
    }
}
