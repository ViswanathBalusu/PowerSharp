// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The fields of an entry that a local file header and its central directory header can disagree on (FR-PKG-084).
/// </summary>
[Flags]
internal enum ZipHeaderFields
{
    /// <summary>No field differs.</summary>
    None = 0,

    /// <summary>The decoded item name differs.</summary>
    Name = 1,

    /// <summary>The compression method differs.</summary>
    Method = 2,

    /// <summary>The compressed size differs (Zip64 values applied on both sides).</summary>
    CompressedSize = 4,

    /// <summary>The uncompressed size differs (Zip64 values applied on both sides).</summary>
    UncompressedSize = 8,
}

/// <summary>
/// An entry whose local file header disagrees with its central directory header.
/// </summary>
/// <param name="EntryIndex">The index of the entry in <see cref="ZipDirectory.Entries"/>.</param>
/// <param name="Fields">The fields that differ; never <see cref="ZipHeaderFields.None"/>.</param>
internal readonly record struct ZipHeaderMismatch(int EntryIndex, ZipHeaderFields Fields);

/// <summary>
/// The policies around the recovery scan and the central directory (spec 06 section 6.4 step 5, FR-PKG-083, FR-PKG-084): what is said about a
/// final entry that the source cuts off, and what is done when a local header and the central directory disagree about an entry.
/// </summary>
/// <remarks>
/// <para>
/// A truncated final entry (FR-PKG-083). The scan never adds an entry whose header, data or Deflate stream the source cuts off
/// (<see cref="ZipRecoveryStop.Truncated"/>), so the entry is dropped and the entries before it are exactly what they would be if the archive had
/// ended before the entry; <see cref="ReportTruncatedEntry"/> says so with PS0616, naming the entry when its local header holds the whole name.
/// A stop for any other reason (damage that cannot be delimited, bytes that are no record) is not a truncation and is not reported again: the
/// scan ended there cleanly and PS0615 told that the list was rebuilt. <see cref="Recover"/> is the scan together with this report.
/// </para>
/// <para>
/// Local header against central directory (FR-PKG-084). Outside recovery mode the central directory is the authority: names, methods, sizes and
/// offsets that the reader uses are the ones of the central directory, and nothing here changes them. <see cref="ReportHeaderMismatches"/> reads
/// the local header of every entry that can be read and reports PS0617 for each entry whose local header differs in name, method or sizes, because
/// two structures of one archive that tell different stories about an entry are a sign of damage or of an attempt to make readers disagree. In
/// recovery mode there is no central directory to prefer, and the entries that <see cref="Scan"/> returns carry the values of the local headers
/// by construction, so nothing is compared there.
/// </para>
/// <para>
/// What is compared. The name is compared as text after decoding both names by the rules of FR-PKG-004 (each with its own flags and extra field),
/// the method as the 16-bit value, and the sizes after the Zip64 values are applied on both sides. The sizes of a local header are only compared
/// when its bit 3 is clear: with a data descriptor they are zero by definition (APPNOTE 4.4.4), and that is not a disagreement. The CRC-32, the
/// flags, the times and the extra fields are not compared (the CRC-32 is checked against the data when the entry is read, PS0606).
/// </para>
/// <para>
/// Cost. Only entries that can be read are looked at, and entries that can be read do not overlap (FR-PKG-032), so the local headers that are
/// read are disjoint ranges of the source: the work is at most one pass over the source, in one pooled buffer of about 128 KiB, whatever the
/// header lengths claim.
/// </para>
/// </remarks>
internal static partial class ZipRecovery
{
    /// <summary>
    /// Scans the local headers of an archive, rebuilds its directory and reports a truncated final entry: <see cref="Scan"/> followed by
    /// <see cref="ReportTruncatedEntry"/> (FR-PKG-080, FR-PKG-081, FR-PKG-083).
    /// </summary>
    /// <param name="source">The seekable source. Its position is changed.</param>
    /// <param name="scope">The operation scope: diagnostics, limits, cancellation and the buffer pool.</param>
    /// <returns>The rebuilt directory and the reason why the scan stopped.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is not seekable.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static ZipRecoveryResult Recover(Stream source, OperationScope scope)
    {
        ZipRecoveryResult result = Scan(source, scope);
        _ = ReportTruncatedEntry(source, scope, result);
        return result;
    }

    /// <summary>
    /// Reports PS0616 when a scan ended inside an entry. The entry was not added to the directory (FR-PKG-083); the entries before it stay as
    /// they are.
    /// </summary>
    /// <param name="source">The source that <paramref name="result"/> was scanned from. Its position is changed.</param>
    /// <param name="scope">The operation scope: diagnostics and the buffer pool.</param>
    /// <param name="result">The outcome of the scan.</param>
    /// <returns><see langword="true"/> when the scan ended inside an entry and PS0616 was reported.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is not seekable.</exception>
    public static bool ReportTruncatedEntry(Stream source, OperationScope scope, ZipRecoveryResult result)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(result);
        if (!source.CanSeek || !source.CanRead)
        {
            throw new ArgumentException("The source of a ZIP archive must be readable and seekable.", nameof(source));
        }

        if (result.Stop != ZipRecoveryStop.Truncated)
        {
            return false;
        }

        string? name = ReadCutOffName(source, scope, result.StopOffset);
        scope.Diagnostics.Report(
            DiagnosticDescriptors.TruncatedZipEntry,
            new DiagnosticLocation(PartName: name, ByteOffset: result.StopOffset));
        return true;
    }

    /// <summary>
    /// Compares the local file header of every readable entry with its central directory entry and reports PS0617 for each entry that differs in
    /// name, method or sizes (FR-PKG-084). The central directory wins: neither the directory nor the verdicts are changed.
    /// </summary>
    /// <param name="source">The seekable source that <paramref name="directory"/> was read from. Its position is changed.</param>
    /// <param name="scope">The operation scope: diagnostics, cancellation and the buffer pool.</param>
    /// <param name="directory">The central directory.</param>
    /// <param name="validity">The verdicts of <see cref="ZipEntryValidity.Evaluate"/> for <paramref name="directory"/>; entries that cannot be read are not compared (they were reported already).</param>
    /// <returns>The entries that disagree and the fields that differ, in directory order.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is not seekable, or <paramref name="validity"/> does not belong to <paramref name="directory"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static ImmutableArray<ZipHeaderMismatch> ReportHeaderMismatches(
        Stream source,
        OperationScope scope,
        ZipDirectory directory,
        ZipEntryValidity validity)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(validity);
        if (!source.CanSeek || !source.CanRead)
        {
            throw new ArgumentException("The source of a ZIP archive must be readable and seekable.", nameof(source));
        }

        ImmutableArray<ZipEntryInfo> entries = directory.Entries;
        if (validity.Entries.Length != entries.Length)
        {
            throw new ArgumentException("The verdicts do not belong to the directory.", nameof(validity));
        }

        ImmutableArray<ZipHeaderMismatch>.Builder found = ImmutableArray.CreateBuilder<ZipHeaderMismatch>();
        long length = source.Length;
        using RentedBuffer<byte> buffer = scope.Budget.Buffers.Rent<byte>(HeaderBufferLength);
        CancellationCheckpoint checkpoint = scope.Budget.CreateCheckpoint();
        for (int i = 0; i < entries.Length; i++)
        {
            checkpoint.Tick();
            if (!validity.Entries[i].IsReadable)
            {
                continue;
            }

            ZipEntryInfo entry = entries[i];
            ZipHeaderFields fields = CompareLocalHeader(source, length, buffer.Span, entry);
            if (fields == ZipHeaderFields.None)
            {
                continue;
            }

            found.Add(new ZipHeaderMismatch(i, fields));
            scope.Diagnostics.Report(
                DiagnosticDescriptors.LocalHeaderMismatch,
                new DiagnosticLocation(PartName: MessageText.Sanitize(entry.Name), ByteOffset: entry.LocalHeaderOffset));
        }

        return found.ToImmutable();
    }

    // The sizes of a local header are the ones its Zip64 field holds when its 32-bit field is the marker, uncompressed first (APPNOTE 4.5.3). A
    // marker without a usable field is a genuine value, as in the central directory.
    private static bool ReadZip64Sizes(ReadOnlySpan<byte> extra, uint compressed32, uint uncompressed32, ref long compressed, ref long uncompressed)
    {
        bool needUncompressed = uncompressed32 == ZipSignatures.Marker32;
        bool needCompressed = compressed32 == ZipSignatures.Marker32;
        if (!(needUncompressed || needCompressed)
            || !ZipExtraFields.TryFind(extra, ZipSignatures.Zip64ExtraFieldId, out ReadOnlySpan<byte> zip64)
            || zip64.Length < ((needUncompressed ? 1 : 0) + (needCompressed ? 1 : 0)) * NeedsEightBytes)
        {
            return false;
        }

        int position = 0;
        if (needUncompressed)
        {
            uncompressed = ClampToLong(BinaryPrimitives.ReadUInt64LittleEndian(zip64[position..]));
            position += NeedsEightBytes;
        }

        if (needCompressed)
        {
            compressed = ClampToLong(BinaryPrimitives.ReadUInt64LittleEndian(zip64[position..]));
        }

        return true;
    }

    // A size that no source can hold is kept as the largest size, which does not fit any source and is judged like one that is too large.
    private static long ClampToLong(ulong value)
    {
        return value > long.MaxValue ? long.MaxValue : (long)value;
    }

    // Reads the whole local header of an entry (the verdict said that it lies inside the source) and tells what differs from the central entry.
    private static ZipHeaderFields CompareLocalHeader(Stream source, long sourceLength, Span<byte> buffer, ZipEntryInfo entry)
    {
        if (ZipLocalHeaders.Read(source, entry.LocalHeaderOffset, out ZipLocalHeader header) != ZipLocalHeaderStatus.Valid
            || header.Length > sourceLength - entry.LocalHeaderOffset)
        {
            return ZipHeaderFields.None;
        }

        Span<byte> bytes = buffer[..header.Length];
        if (ZipLocalHeaders.ReadAt(source, entry.LocalHeaderOffset, bytes) < bytes.Length)
        {
            return ZipHeaderFields.None;
        }

        ZipHeaderFields fields = ZipHeaderFields.None;
        ReadOnlySpan<byte> nameBytes = bytes.Slice(ZipSignatures.LocalFileHeaderLength, header.NameLength);
        ReadOnlySpan<byte> extra = bytes[(ZipSignatures.LocalFileHeaderLength + header.NameLength)..];
        string name = ZipNameDecoder.Decode(nameBytes, header.Flags, extra, out _);
        if (!string.Equals(name, entry.Name, StringComparison.Ordinal))
        {
            fields |= ZipHeaderFields.Name;
        }

        if (header.Method != entry.Method)
        {
            fields |= ZipHeaderFields.Method;
        }

        // With a data descriptor the sizes of the local header are zero by definition: nothing to compare.
        if (!header.HasDataDescriptor)
        {
            uint compressed32 = BinaryPrimitives.ReadUInt32LittleEndian(bytes[18..]);
            uint uncompressed32 = BinaryPrimitives.ReadUInt32LittleEndian(bytes[22..]);
            long compressed = compressed32;
            long uncompressed = uncompressed32;
            _ = ReadZip64Sizes(extra, compressed32, uncompressed32, ref compressed, ref uncompressed);
            if (compressed != entry.CompressedSize)
            {
                fields |= ZipHeaderFields.CompressedSize;
            }

            if (uncompressed != entry.UncompressedSize)
            {
                fields |= ZipHeaderFields.UncompressedSize;
            }
        }

        return fields;
    }

    // The name of the entry whose local header the source cuts off, when the header holds all of it; null otherwise.
    private static string? ReadCutOffName(Stream source, OperationScope scope, long offset)
    {
        long available = source.Length - offset;
        if (offset < 0 || available < ZipSignatures.LocalFileHeaderLength)
        {
            return null;
        }

        using RentedBuffer<byte> rented = scope.Budget.Buffers.Rent<byte>(HeaderBufferLength);
        Span<byte> fixedPart = rented.Span[..ZipSignatures.LocalFileHeaderLength];
        if (ZipLocalHeaders.ReadAt(source, offset, fixedPart) < fixedPart.Length
            || BinaryPrimitives.ReadUInt32LittleEndian(fixedPart) != ZipSignatures.LocalFileHeader)
        {
            return null;
        }

        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[6..]);
        int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[26..]);
        int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[28..]);
        int nameEnd = ZipSignatures.LocalFileHeaderLength + nameLength;
        if (nameLength == 0 || nameEnd > available)
        {
            return null;
        }

        // The extra field is used for the name only when it is whole (an Info-ZIP Unicode Path field); a cut-off one is left out.
        int want = (int)Math.Min(available, (long)nameEnd + extraLength);
        Span<byte> bytes = rented.Span[..want];
        if (ZipLocalHeaders.ReadAt(source, offset, bytes) < want)
        {
            return null;
        }

        ReadOnlySpan<byte> extra = want == nameEnd + extraLength ? bytes[nameEnd..] : default;
        string name = ZipNameDecoder.Decode(bytes.Slice(ZipSignatures.LocalFileHeaderLength, nameLength), flags, extra, out _);
        return MessageText.Sanitize(name);
    }
}
