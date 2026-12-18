// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The fixed part of a local file header (APPNOTE 4.3.7): what the pre-scan needs to find an entry's data and to judge whether the entry is
/// usable. Name and extra field are not read (FR-PKG-005, FR-PKG-038); only their lengths matter.
/// </summary>
/// <param name="VersionNeeded">The "version needed to extract" of the local header.</param>
/// <param name="Flags">The general-purpose bit flag of the local header; bit 3 here decides whether a data descriptor follows the data.</param>
/// <param name="Method">The compression method of the local header, for inspection; the central directory decides (FR-PKG-084).</param>
/// <param name="NameLength">The length of the local file name in bytes.</param>
/// <param name="ExtraLength">The length of the local extra field in bytes.</param>
internal readonly record struct ZipLocalHeader(ushort VersionNeeded, ushort Flags, ushort Method, int NameLength, int ExtraLength)
{
    /// <summary>Gets the length of the whole header: the fixed part, the name and the extra field. The data starts right after it.</summary>
    public int Length => ZipSignatures.LocalFileHeaderLength + NameLength + ExtraLength;

    /// <summary>Gets a value indicating whether the local header says that a data descriptor follows the data (bit 3).</summary>
    public bool HasDataDescriptor => (Flags & ZipEntryInfo.DataDescriptorFlag) != 0;

    /// <summary>Gets a value indicating whether the local header has the encryption flag or the strong-encryption flag (FR-PKG-007).</summary>
    public bool IsEncrypted => (Flags & (ZipEntryInfo.EncryptedFlag | ZipEntryInfo.StrongEncryptionFlag)) != 0;
}

/// <summary>The outcome of reading a local file header.</summary>
internal enum ZipLocalHeaderStatus
{
    /// <summary>The header was read and has the local header signature.</summary>
    Valid,

    /// <summary>The fixed part of the header does not fit between the offset and the end of the source.</summary>
    Truncated,

    /// <summary>The bytes at the offset do not start with the local file header signature.</summary>
    WrongSignature,
}

/// <summary>
/// Reads local file headers and recognizes data descriptors (FR-PKG-005, FR-PKG-013, FR-PKG-038; spec 06 section 6.1 step 4; PKWARE
/// APPNOTE 4.3.7 and 4.3.9).
/// </summary>
/// <remarks>
/// <para>
/// Every read here is bounded by a constant: 30 bytes for a header and at most 24 for a descriptor. The name and the extra field of a local
/// header are never read, so the work of the pre-scan stays proportional to the number of entries and no claimed length decides how much is
/// read or allocated.
/// </para>
/// <para>
/// A data descriptor has four shapes: with or without the optional signature, and with 4-byte or 8-byte sizes (the 8-byte form is used by Zip64
/// entries). The shape is not written anywhere, so it is recognized by comparing the bytes after the data with the CRC and the sizes that the
/// central directory declares, trying the shape that fits the entry's Zip64 state first. When no shape matches (a damaged descriptor) the
/// signature, if present, decides; without a signature the descriptor is treated as absent, which is the safe error: the descriptor bytes
/// are never decompressed, so a descriptor that is too short in the occupied range can only hide an overlap of those few bytes, while one
/// that is too long would reject the entry that follows.
/// </para>
/// </remarks>
internal static class ZipLocalHeaders
{
    /// <summary>The longest data descriptor: the signature, the CRC and two 8-byte sizes.</summary>
    public const int MaxDescriptorLength = 24;

    private const int NarrowSizesLength = 8;
    private const int WideSizesLength = 16;
    private const int SignatureLength = 4;
    private const int CrcLength = 4;

    /// <summary>
    /// Reads the fixed part of the local file header at an offset.
    /// </summary>
    /// <param name="source">The seekable source. Its position is changed.</param>
    /// <param name="offset">The absolute offset of the header.</param>
    /// <param name="header">The header when the result is <see cref="ZipLocalHeaderStatus.Valid"/>; otherwise the default value.</param>
    /// <returns>Whether a header was read.</returns>
    public static ZipLocalHeaderStatus Read(Stream source, long offset, out ZipLocalHeader header)
    {
        header = default;
        Span<byte> bytes = stackalloc byte[ZipSignatures.LocalFileHeaderLength];
        if (offset < 0 || ReadAt(source, offset, bytes) < bytes.Length)
        {
            return ZipLocalHeaderStatus.Truncated;
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes) != ZipSignatures.LocalFileHeader)
        {
            return ZipLocalHeaderStatus.WrongSignature;
        }

        header = new ZipLocalHeader(
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]),
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]),
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]),
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[26..]),
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[28..]));
        return ZipLocalHeaderStatus.Valid;
    }

    /// <summary>
    /// Measures the data descriptor that follows an entry's data.
    /// </summary>
    /// <param name="source">The seekable source. Its position is changed.</param>
    /// <param name="position">The absolute offset right after the entry's compressed data, where the descriptor starts.</param>
    /// <param name="sourceLength">The length of the source; the descriptor is not looked for beyond it.</param>
    /// <param name="entry">The entry; its CRC and sizes identify the descriptor and its Zip64 state tells which size width is the likely one.</param>
    /// <returns>The length of the descriptor in bytes (12, 16, 20 or 24), or 0 when none could be recognized.</returns>
    public static int MeasureDescriptor(Stream source, long position, long sourceLength, ZipEntryInfo entry)
    {
        Span<byte> buffer = stackalloc byte[MaxDescriptorLength];
        int want = (int)Math.Clamp(sourceLength - position, 0, MaxDescriptorLength);
        int available = want > 0 ? ReadAt(source, position, buffer[..want]) : 0;
        ReadOnlySpan<byte> bytes = buffer[..available];

        bool wideFirst = entry.UsesZip64 || entry.CompressedSize > uint.MaxValue || entry.UncompressedSize > uint.MaxValue;

        // Preference order: the likely width with and without the signature, then the other width.
        for (int attempt = 0; attempt < 4; attempt++)
        {
            bool wide = (attempt < 2) == wideFirst;
            bool signed = (attempt & 1) == 0;
            int length = DescriptorLength(signed, wide);
            if (length <= bytes.Length && Matches(bytes, signed, wide, entry))
            {
                return length;
            }
        }

        // Nothing matches the central directory: a signature still marks a descriptor; without one the descriptor cannot be told from data.
        if (bytes.Length >= SignatureLength && BinaryPrimitives.ReadUInt32LittleEndian(bytes) == ZipSignatures.DataDescriptor)
        {
            return Math.Min(DescriptorLength(signed: true, wide: wideFirst), bytes.Length);
        }

        return 0;
    }

    /// <summary>
    /// Reads bytes at an absolute offset, as many as the source has.
    /// </summary>
    /// <param name="source">The seekable source. Its position is changed.</param>
    /// <param name="offset">The absolute offset to read from.</param>
    /// <param name="buffer">The buffer to fill.</param>
    /// <returns>The number of bytes read; less than the buffer length only when the source ends. An offset before the start or at or past the end of the source reads nothing.</returns>
    internal static int ReadAt(Stream source, long offset, Span<byte> buffer)
    {
        // The offset of a damaged entry can lie anywhere in the 64-bit range, and a stream that has a limit on its position (a MemoryStream refuses
        // a position from 2 GiB on) fails in Seek with a framework exception: nothing lies there, so nothing is read and the source is not moved.
        if (offset < 0 || offset >= source.Length)
        {
            return 0;
        }

        source.Seek(offset, SeekOrigin.Begin);
        int total = 0;
        while (total < buffer.Length)
        {
            int read = source.Read(buffer[total..]);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static int DescriptorLength(bool signed, bool wide)
    {
        return (signed ? SignatureLength : 0) + CrcLength + (wide ? WideSizesLength : NarrowSizesLength);
    }

    private static bool Matches(ReadOnlySpan<byte> bytes, bool signed, bool wide, ZipEntryInfo entry)
    {
        int position = 0;
        if (signed)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes) != ZipSignatures.DataDescriptor)
            {
                return false;
            }

            position = SignatureLength;
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[position..]) != entry.Crc32)
        {
            return false;
        }

        position += CrcLength;
        ulong compressed;
        ulong uncompressed;
        if (wide)
        {
            compressed = BinaryPrimitives.ReadUInt64LittleEndian(bytes[position..]);
            uncompressed = BinaryPrimitives.ReadUInt64LittleEndian(bytes[(position + 8)..]);
        }
        else
        {
            compressed = BinaryPrimitives.ReadUInt32LittleEndian(bytes[position..]);
            uncompressed = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(position + 4)..]);
        }

        return compressed == (ulong)entry.CompressedSize && uncompressed == (ulong)entry.UncompressedSize;
    }
}
