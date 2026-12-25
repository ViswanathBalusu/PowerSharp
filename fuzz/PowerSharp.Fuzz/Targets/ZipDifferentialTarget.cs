// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Hashing;
using System.Text;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The differential target of the ZIP pre-scan (T06.12.02, TR-PKG-002): an archive is read by <see cref="ZipPackageReader"/> with recovery off and by a
/// plain <see cref="ZipArchive"/>, and the entry lists and contents are compared. Every difference must match a rule of spec 06, which this target
/// checks on the bytes of the archive; a difference without a rule is an <see cref="InvalidOperationException"/>, which the engine records as a
/// finding. The outcome of a run names the rules that applied.
/// </summary>
/// <remarks>The content of an entry is compared up to <see cref="CompareLimit"/> bytes.</remarks>
internal sealed class ZipDifferentialTarget : IFuzzTarget
{
    /// <summary>The most bytes of one entry that are read and compared.</summary>
    public const int CompareLimit = 8 * 1024 * 1024;

    /// <inheritdoc />
    public string Name => "zip-differential";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Zip;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => ZipFuzz.Seeds;

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary => ZipFuzz.Dictionary;

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] data = input.ToArray();
        var rules = new SortedSet<string>(StringComparer.Ordinal);
        int count = Compare(data, scope, rules);
        string outcome = rules.Count == 0 ? TextInput.Ok : string.Join(',', rules);
        return new FuzzRunResult(count, outcome, ZipFuzz.HashOf(count.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + outcome));
    }

    private static int Compare(byte[] data, OperationScope scope, SortedSet<string> rules)
    {
        ZipPackageReader? reader = null;
        ZipArchive? archive = null;
        try
        {
            string? rejected = null;
            try
            {
                reader = ZipPackageReader.Open(new MemoryStream(data, writable: false), scope, ZipRecoveryMode.Off);
            }
            catch (PowerSharpException exception) when (exception is ResourceLimitExceededException || exception.Code.Value.StartsWith("PS06", StringComparison.Ordinal))
            {
                rejected = exception.Code.Value;
            }

            System.Collections.ObjectModel.ReadOnlyCollection<ZipArchiveEntry>? plain = null;
            try
            {
                archive = new ZipArchive(new MemoryStream(data, writable: false), ZipArchiveMode.Read);
                plain = archive.Entries;
            }
            catch (InvalidDataException)
            {
            }

            if (reader is null)
            {
                // The pre-scan is stricter than ZipArchive: a structure that it rejects (FR-PKG-030, FR-PKG-031) has a PS06 code or a limit code.
                _ = rules.Add(plain is null ? "both-reject" : "prescan-rejects:" + rejected);
                return 0;
            }

            if (plain is null)
            {
                // FR-PKG-012: the reader decodes the ranges itself when ZipArchive rejects an archive that the pre-scan accepted.
                _ = rules.Add("zip-archive-rejects");
                ReadAll(reader, rules);
                return reader.Entries.Count;
            }

            if (plain.Count != reader.Entries.Count)
            {
                throw Unexplained(ZipFuzz.Invariant($"the pre-scan lists {reader.Entries.Count} entries, ZipArchive {plain.Count}"));
            }

            for (int i = 0; i < plain.Count; i++)
            {
                CompareEntry(data, reader, reader.Entries[i], plain[i], rules);
            }

            return plain.Count;
        }
        finally
        {
            archive?.Dispose();
            reader?.Dispose();
        }
    }

    private static void ReadAll(ZipPackageReader reader, SortedSet<string> rules)
    {
        foreach (ZipPackageEntry entry in reader.Entries.Where(static e => e.IsReadable))
        {
            _ = Read(() => reader.OpenEntry(entry), rules);
        }
    }

    private static void CompareEntry(byte[] data, ZipPackageReader reader, ZipPackageEntry ours, ZipArchiveEntry theirs, SortedSet<string> rules)
    {
        string where = ZipFuzz.Invariant($"entry {ours.Index}: ");
        if (!string.Equals(ours.Name, theirs.FullName, StringComparison.Ordinal))
        {
            // A name without the UTF-8 flag that is not ASCII is decoded by the rules of the reader (CP437 or the Unicode path extra field), not by ZipArchive.
            if (Ascii.IsValid(ours.Name) && Ascii.IsValid(theirs.FullName))
            {
                throw Unexplained(where + "the names differ");
            }

            _ = rules.Add("name-encoding");
        }

        if (ours.CompressedSize != theirs.CompressedLength || ours.UncompressedSize != theirs.Length || ours.Crc32 != theirs.Crc32)
        {
            if (ours.Crc32 == theirs.Crc32 && HasFullZip64Field(data, ours))
            {
                // The reader takes the values that the markers announce, in the order of the standard (FR-PKG-003); ZipArchive passes over the others in a field that has them all.
                _ = rules.Add("zip64-field-layout");
                return;
            }

            throw Unexplained(where + "the sizes or the CRC of the directory differ");
        }

        if (!ours.IsReadable)
        {
            _ = rules.Add(WhyUnreadable(data, reader, ours) ?? throw Unexplained(where + "the pre-scan refuses a usable entry"));
            return;
        }

        var limits = new SortedSet<string>(StringComparer.Ordinal);
        byte[]? mine = Read(() => reader.OpenEntry(ours), limits);
        rules.UnionWith(limits);
        if (limits.Contains(LimitRule))
        {
            // ZipArchive has no limits, so there is nothing to compare (FR-PKG-522).
            return;
        }

        byte[]? other = Read(theirs.Open, rules);
        if (mine is null && other is null)
        {
            _ = rules.Add("both-fail-to-read");
        }
        else if (mine is null)
        {
            // The reader checks what ZipArchive does not: the CRC and the declared length (FR-PKG-014) and the limits (FR-PKG-010).
            // ZipArchive also stops at the declared length, so data behind it is seen by the reader only.
            if (Crc32.HashToUInt32(other!) == ours.Crc32 && other!.Length == ours.UncompressedSize && !GoesOn(data, ours))
            {
                throw Unexplained(where + "only the reader fails, although the CRC and the length are right");
            }

            _ = rules.Add("crc-or-length");
        }
        else if (other is null)
        {
            _ = rules.Add("zip-archive-rejects-entry");
        }
        else if (!mine.AsSpan().SequenceEqual(other))
        {
            // ZipArchive stops at the declared length; the reader reads the compressed range to its end and reports the difference.
            if (mine.Length == ours.UncompressedSize || !mine.AsSpan(0, Math.Min(mine.Length, other.Length)).SequenceEqual(other.AsSpan(0, Math.Min(mine.Length, other.Length))))
            {
                throw Unexplained(where + "the contents differ");
            }

            _ = rules.Add("crc-or-length");
        }
    }

    // Tells whether the data of an entry goes on behind its declared length.
    private static bool GoesOn(byte[] data, ZipPackageEntry entry)
    {
        if (entry.Method == 0)
        {
            return entry.CompressedSize > entry.UncompressedSize;
        }

        if (entry.Method != 8)
        {
            return false;
        }

        int start = (int)(End(data, entry.LocalHeaderOffset, entry.CompressedSize) - entry.CompressedSize);
        try
        {
            using var inflater = new DeflateStream(new MemoryStream(data, start, (int)entry.CompressedSize, writable: false), CompressionMode.Decompress);
            byte[] buffer = new byte[16 * 1024];
            long length = 0;
            int read;
            while (length <= entry.UncompressedSize && (read = inflater.Read(buffer)) > 0)
            {
                length += read;
            }

            return length > entry.UncompressedSize;
        }
        catch (InvalidDataException)
        {
            // Damaged behind the declared length, which ZipArchive does not read.
            return true;
        }
    }

    // A limit of the options stopped the reader, for example MaxCompressionRatio for a blank bitmap that PowerPoint stored.
    private const string LimitRule = "limit";

    // The bytes of an entry, or null when reading it fails the way the reader documents.
    private static byte[]? Read(Func<Stream> open, SortedSet<string> rules)
    {
        try
        {
            using Stream stream = open();
            using var bytes = new MemoryStream();
            byte[] buffer = new byte[16 * 1024];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                bytes.Write(buffer, 0, read);
                if (bytes.Length > CompareLimit)
                {
                    _ = rules.Add("cut-at-compare-limit");
                    break;
                }
            }

            return bytes.ToArray();
        }
        catch (ResourceLimitExceededException)
        {
            _ = rules.Add(LimitRule);
            return null;
        }
        catch (Exception exception) when (exception is PowerSharpException or InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }

    // The rule that makes an entry unusable, checked on the bytes, or null when there is none (spec 06 section 6.2).
    private static string? WhyUnreadable(byte[] data, ZipPackageReader reader, ZipPackageEntry entry)
    {
        if (entry.IsFolder)
        {
            return "folder";
        }

        if (!ZipFuzz.IsItemName(entry.Name))
        {
            return "invalid-name";
        }

        string folded = ZipFuzz.AsciiLower(entry.Name);
        if (reader.Entries.Take(entry.Index).Any(e => !e.IsFolder && ZipFuzz.AsciiLower(e.Name) == folded))
        {
            return "duplicate";
        }

        if (entry.Method is not (0 or 8 or 9))
        {
            return "method";
        }

        long header = entry.LocalHeaderOffset;
        long directory = DirectoryStart(data);
        if (header < 0 || header + 30 > data.Length || header >= directory || BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)header)) != 0x04034B50)
        {
            return "out-of-range";
        }

        // Bit 0 and bit 6 (strong encryption), in the local header or in the directory.
        if (((data[header + 6] | DirectoryFlags(data, directory, entry.Index)) & 0x41) != 0)
        {
            return "encrypted";
        }

        long end = End(data, header, entry.CompressedSize);
        if (end > data.Length)
        {
            return "out-of-range";
        }

        // A data descriptor of up to 24 bytes belongs to the range of an entry.
        if (end + 24 > directory && (end > directory || (data[header + 6] & 8) != 0))
        {
            return "overlap";
        }

        foreach (ZipPackageEntry other in reader.Entries)
        {
            long start = other.LocalHeaderOffset;
            if (other.Index != entry.Index && !other.IsFolder && start >= 0 && start + 30 <= data.Length)
            {
                long otherEnd = End(data, start, other.CompressedSize) + ((data[start + 6] & 8) != 0 ? 24 : 0);
                if (start < end + ((data[header + 6] & 8) != 0 ? 24 : 0) && header < otherEnd)
                {
                    return "overlap";
                }
            }
        }

        return null;
    }

    private static long End(byte[] data, long header, long compressedSize)
    {
        ReadOnlySpan<byte> local = data.AsSpan((int)header);
        long end = header + 30 + BinaryPrimitives.ReadUInt16LittleEndian(local[26..]) + BinaryPrimitives.ReadUInt16LittleEndian(local[28..]);
        return compressedSize > data.Length ? long.MaxValue / 2 : end + compressedSize;
    }

    // The offset of the central directory that the end record holds, or the Zip64 end record when a locator stands before the end record. It is not the size of the directory before the
    // end record: other bytes may stand between the two.
    private static long DirectoryStart(byte[] data)
    {
        int end = data.AsSpan().LastIndexOf("PK\u0005\u0006"u8);
        if (end < 0 || end + 20 > data.Length)
        {
            return data.Length;
        }

        if (end >= 20 && data.AsSpan(end - 20).StartsWith("PK\u0006\u0007"u8))
        {
            long zip64 = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(end - 12));
            return zip64 >= 0 && zip64 <= end - 56 ? BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan((int)zip64 + 48)) : data.Length;
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(end + 16));
    }

    private static int DirectoryFlags(byte[] data, long directory, int index)
    {
        long record = DirectoryRecord(data, directory, index);
        return record < 0 ? 0 : data[record + 8];
    }

    // Tells whether an entry has a Zip64 field with room for all four values although its markers announce only some of them.
    private static bool HasFullZip64Field(byte[] data, ZipPackageEntry entry)
    {
        long start = DirectoryRecord(data, DirectoryStart(data), entry.Index);
        if (start < 0)
        {
            return false;
        }

        ReadOnlySpan<byte> record = data.AsSpan((int)start);
        int markers = (BinaryPrimitives.ReadUInt32LittleEndian(record[20..]) == uint.MaxValue ? 1 : 0)
            + (BinaryPrimitives.ReadUInt32LittleEndian(record[24..]) == uint.MaxValue ? 1 : 0)
            + (BinaryPrimitives.ReadUInt32LittleEndian(record[42..]) == uint.MaxValue ? 1 : 0)
            + (BinaryPrimitives.ReadUInt16LittleEndian(record[34..]) == ushort.MaxValue ? 1 : 0);
        ReadOnlySpan<byte> extra = record.Slice(46 + BinaryPrimitives.ReadUInt16LittleEndian(record[28..]), BinaryPrimitives.ReadUInt16LittleEndian(record[30..]));
        while (extra.Length >= 4)
        {
            int length = BinaryPrimitives.ReadUInt16LittleEndian(extra[2..]);
            if (BinaryPrimitives.ReadUInt16LittleEndian(extra) == 1)
            {
                return markers is > 0 and < 4 && length >= 28;
            }

            extra = extra[Math.Min(extra.Length, 4 + length)..];
        }

        return false;
    }

    // The offset of the record of an entry in the central directory, or -1.
    private static long DirectoryRecord(byte[] data, long directory, int index)
    {
        long position = directory;
        for (int i = 0; position >= 0 && position + 46 <= data.Length; i++)
        {
            if (i == index)
            {
                return position;
            }

            ReadOnlySpan<byte> record = data.AsSpan((int)position);
            position += 46 + BinaryPrimitives.ReadUInt16LittleEndian(record[28..]) + BinaryPrimitives.ReadUInt16LittleEndian(record[30..]) + BinaryPrimitives.ReadUInt16LittleEndian(record[32..]);
        }

        return -1;
    }

    private static InvalidOperationException Unexplained(string difference)
    {
        return new InvalidOperationException("A difference between the pre-scan and ZipArchive that no rule of spec 06 explains: " + difference + ".");
    }
}
