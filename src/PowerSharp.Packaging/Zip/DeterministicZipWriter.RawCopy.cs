// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Packaging.Zip;

/// <summary>The verbatim copy of entries of another archive into the archive of <see cref="DeterministicZipWriter"/> (FR-PKG-061, FR-PKG-067; spec 06 section 6.3).</summary>
/// <remarks>
/// <para>
/// <see cref="CopyRawEntry"/> takes the compressed bytes of an entry that <c>ZipReader.OpenRawEntry</c> opened and writes them as they are, with
/// the method, the CRC-32 and the compressed and uncompressed sizes of the source entry: nothing is decompressed or compressed again, so the
/// bytes of a part that passes through a save unchanged are the bytes that were read, whatever encoder wrote them, and no work is spent on
/// the Deflate encoder. This is the one place where the output of the writer depends on a Deflate stream that it did not produce, which
/// FR-PKG-063 therefore does not cover: the determinism of an archive that copies raw entries is that of the archive they come from.
/// </para>
/// <para>
/// The values of the source entry are trusted only after its CRC-32 was verified (FR-PKG-061): an entry that its reader has read to its end with
/// a matching CRC-32 is not read again, and any other entry is read once through its reader, which decompresses it under the limits of its
/// operation and fails with PS0606 when the CRC-32 differs, before a byte reaches the output. A raw copy always has its CRC-32 and sizes in the
/// local header, in both write modes: the values are known, so it needs no data descriptor and no seek, and streaming mode keeps its promise
/// of never seeking the output.
/// </para>
/// <para>
/// Zip64 follows <see cref="ZipWriteOptions.Zip64"/> as for every entry (FR-PKG-058): fields are added only when the sizes or the offset of
/// the entry in this archive need them (offsets are counted in the new archive, so an entry that had Zip64 fields in the source may have none
/// here, and the other way round), for every entry with <see cref="Zip64Mode.Always"/>, and a need with <see cref="Zip64Mode.Never"/> fails
/// with PS0620.
/// </para>
/// </remarks>
public sealed partial class DeterministicZipWriter
{
    /// <summary>
    /// Copies the compressed bytes of an entry of another archive into this archive without decompressing or compressing them, keeping the
    /// method, the CRC-32 and both sizes of the source entry (FR-PKG-061, FR-PKG-067).
    /// </summary>
    /// <param name="entry">
    /// The raw entry that <c>ZipReader.OpenRawEntry</c> returned. Its <see cref="RawZipEntry.Data"/> is read from its start, to its end; the
    /// entry stays open and belongs to the caller. An entry whose CRC-32 is not verified yet is verified first (see the remarks).
    /// </param>
    /// <param name="itemName">
    /// The ZIP item name to write, or <see langword="null"/> for <see cref="RawZipEntry.Name"/>. The rules of
    /// <see cref="CreateEntry"/> apply to it, including the duplicate check of FR-PKG-062.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The name is empty, not well-formed, too long or a duplicate, or the method of the entry is not 0 (stored), 8 (Deflate) or 9 (Deflate64).
    /// </exception>
    /// <exception cref="InvalidOperationException">An entry is open, or the archive is finished or faulted.</exception>
    /// <exception cref="ObjectDisposedException">The writer or <paramref name="entry"/> was disposed.</exception>
    /// <exception cref="CorruptDocumentException">
    /// The CRC-32 of the source entry differs from its data (PS0606) or its data cannot be decompressed (PS0610), or its compressed bytes end
    /// before its compressed size does (PS0610). A failure of the verification leaves the writer usable; a failure while writing faults it.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">Verifying the entry expands it beyond a limit of the operation of its reader (PS0511).</exception>
    /// <exception cref="PowerSharpException">The entry or the archive would need Zip64 and <see cref="ZipWriteOptions.Zip64"/> is <see cref="Zip64Mode.Never"/> (PS0620).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public void CopyRawEntry(RawZipEntry entry, string? itemName = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ThrowIfNotOpen();
        if (_openEntry is not null)
        {
            throw new InvalidOperationException("An entry is still open; dispose its stream before copying the next one.");
        }

        string name = itemName ?? entry.Name;
        byte[] nameBytes = EncodeName(name);
        if (_names.Contains(name))
        {
            throw new ArgumentException("An entry with an equivalent name (ignoring the case of ASCII letters) was already written.", nameof(itemName));
        }

        if (entry.Method is not (ZipRecordWriter.MethodStored or ZipRecordWriter.MethodDeflate or ZipRecordWriter.MethodDeflate64))
        {
            throw new ArgumentException("Only stored, Deflate and Deflate64 entries can be copied.", nameof(entry));
        }

        _checkpoint.Check();
        if (_options.Zip64 == Zip64Mode.Never && _entries.Count >= MaxEntriesWithoutZip64)
        {
            try
            {
                ThrowZip64Required(name, _position, "The archive would have more than 65,535 entries, which needs the Zip64 end records.");
            }
            catch
            {
                Fault();
                throw;
            }
        }

        // The verification reads the source and writes nothing, so a failure of it leaves the archive as it was.
        entry.EnsureCrcVerified();
        _ = _names.Add(name);
        try
        {
            WriteRawEntry(entry, name, nameBytes);
        }
        catch
        {
            Fault();
            throw;
        }
    }

    /// <summary>Writes the local header with the values of the source entry and copies its compressed bytes.</summary>
    private void WriteRawEntry(RawZipEntry entry, string name, byte[] nameBytes)
    {
        _checkpoint.Check();
        long compressedSize = entry.CompressedSize;
        long uncompressedSize = entry.UncompressedSize;
        long offset = _position;
        bool sizesNeed = uncompressedSize >= Zip64Threshold || compressedSize >= Zip64Threshold;
        bool offsetNeeds = offset >= Zip64Threshold;
        if (_options.Zip64 == Zip64Mode.Never && (sizesNeed || offsetNeeds))
        {
            ThrowZip64Required(
                name,
                offset,
                sizesNeed ? "The entry is too large for the 32-bit size fields." : "The entry starts too far into the archive for the 32-bit offset field.");
        }

        // As for an entry that the writer compresses itself, the ODF mimetype entry has no extra field (FR-PKG-064).
        bool odfMimetype = _entries.Count == 0
            && entry.Method == ZipRecordWriter.MethodStored
            && string.Equals(name, OdfMimetypeName, StringComparison.Ordinal);
        bool always = _options.Zip64 == Zip64Mode.Always && !odfMimetype;
        ushort flags = Ascii.IsValid(name) ? (ushort)0 : ZipRecordWriter.Utf8NameFlag;
        var written = new ZipWrittenEntry(
            nameBytes,
            flags,
            entry.Method,
            entry.Crc32,
            compressedSize,
            uncompressedSize,
            offset,
            SizesInZip64: always || sizesNeed,
            OffsetInZip64: always || offsetNeeds);

        int headerLength = ZipRecordWriter.WriteLocalHeader(_headerBuffer.Span, written, _dosTime, _dosDate);
        WriteOutput(_headerBuffer.Span[..headerLength], name);
        CopyRawData(entry, name, compressedSize);
        _entries.Add(written);
        _progress.SetCompleted(_position, name);
    }

    private void CopyRawData(RawZipEntry entry, string name, long compressedSize)
    {
        Stream data = entry.Data;
        if (data.CanSeek)
        {
            data.Position = 0;
        }

        using RentedBuffer<byte> buffer = _scope.Buffers.Rent<byte>(StepLength);
        long remaining = compressedSize;
        while (remaining > 0)
        {
            int count = data.Read(buffer.Span[..(int)Math.Min(remaining, StepLength)]);
            if (count <= 0)
            {
                ThrowRawDataEnded(name, compressedSize - remaining);
            }

            WriteOutput(buffer.Span[..count], name);
            remaining -= count;
        }
    }

    [DoesNotReturn]
    private void ThrowRawDataEnded(string itemName, long copied)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.CorruptZipStructure;
        var location = new DiagnosticLocation(PartName: MessageText.Sanitize(itemName), ByteOffset: copied);
        _scope.Diagnostics.ReportAndThrow(
            descriptor,
            new CorruptDocumentException(descriptor.Code, "The compressed bytes of a raw ZIP entry end before its compressed size does.", location),
            location);
    }
}
