// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Jumbf;

namespace PowerSharp.Provenance.Verification;

/// <summary>Takes the C2PA manifest store out of a PNG file, a JPEG file, a PDF file, a package of the PPTX family or a sidecar (spec 40 FR-ENH-164, T40.24.01). It copies bytes and does not judge them.</summary>
public static class ManifestReader
{
    private const uint SuperboxType = 0x6A756D62;
    private const int SegmentHeader = 8;

    private static ReadOnlySpan<byte> PngSignature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Finds the manifest store of a file.</summary>
    /// <param name="asset">The PNG, JPEG or PDF file, the package, or the bytes of a <c>.c2pa</c> file. Any other file has none.</param>
    /// <param name="options">The limits, or <see langword="null"/> for the default ones. A larger store is not copied.</param>
    /// <param name="manifestStore">The JUMBF bytes when the method returns <see langword="true"/>.</param>
    /// <param name="location">Where the store is, also when it cannot be read.</param>
    /// <param name="error">What is wrong when there is a store that cannot be read, or <see langword="null"/> when there is none.</param>
    /// <returns><see langword="true"/> when a store was taken out.</returns>
    public static bool TryRead(ReadOnlyMemory<byte> asset, JumbfReaderOptions? options, [NotNullWhen(true)] out byte[]? manifestStore, out ManifestLocation location, out string? error)
    {
        Extraction result = Extract(asset, (options ?? JumbfReaderOptions.Default).MaxSize);
        (manifestStore, location, error) = (result.Store, result.Location, result.Error);
        return manifestStore is not null;
    }

    /// <summary>Finds the store of a file in memory.</summary>
    /// <param name="file">The file.</param>
    /// <param name="maxSize">The most bytes of a store.</param>
    /// <returns>What was found.</returns>
    internal static Extraction Extract(ReadOnlyMemory<byte> file, int maxSize)
    {
        if (!file.Span.StartsWith("PK"u8))
        {
            return Extract(file.Span, maxSize);
        }

        using MemoryStream stream = Open(file);
        return Extract(stream, maxSize);
    }

    /// <summary>Finds the store of an image, a PDF file or a sidecar, and the bytes of the file that hold it.</summary>
    /// <param name="file">The file.</param>
    /// <param name="maxSize">The most bytes of a store.</param>
    /// <returns>What was found.</returns>
    internal static Extraction Extract(ReadOnlySpan<byte> file, int maxSize)
    {
        if (file.StartsWith(PngSignature))
        {
            return ExtractPng(file, maxSize);
        }

        if (file.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return ExtractJpeg(file, maxSize);
        }

        if (file.StartsWith("%PDF-"u8))
        {
            return PdfManifest.Find(file, maxSize);
        }

        // A sidecar is the superbox itself.
        if (file.Length >= SegmentHeader && BinaryPrimitives.ReadUInt32BigEndian(file[4..]) == SuperboxType)
        {
            return file.Length > maxSize ? TooLarge(ManifestLocation.Sidecar, file.Length, maxSize) : new Extraction(file.ToArray(), ManifestLocation.Sidecar, 0, 0, null);
        }

        return default;
    }

    private static Extraction ExtractPng(ReadOnlySpan<byte> file, int maxSize)
    {
        Extraction found = default;
        int at = PngSignature.Length;
        while (file.Length - at >= 8)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(file[at..]);
            bool isManifest = file.Slice(at + 4, 4).SequenceEqual("caBX"u8);
            if ((long)length + 12 > file.Length - at)
            {
                return isManifest ? Failed(ManifestLocation.Png, "The chunk of the manifest is cut off.") : found;
            }

            int end = at + 12 + (int)length;
            if (isManifest)
            {
                if (found.Location != ManifestLocation.None)
                {
                    return Failed(ManifestLocation.Png, "The file has more than one manifest store.");
                }

                if (length > maxSize)
                {
                    return TooLarge(ManifestLocation.Png, length, maxSize);
                }

                if (BinaryPrimitives.ReadUInt32BigEndian(file[(end - 4)..]) != Crc32.Compute(file.Slice(at + 4, (int)length + 4)))
                {
                    return Failed(ManifestLocation.Png, "The checksum of the chunk of the manifest is wrong.");
                }

                found = new Extraction(file.Slice(at + 8, (int)length).ToArray(), ManifestLocation.Png, at, end - at, null);
            }

            at = end;
        }

        return found;
    }

    // ISO/IEC 19566-5 annex D: each segment has "JP", the number of the box, its place in the box, and the header of the box again.
    private static Extraction ExtractJpeg(ReadOnlySpan<byte> file, int maxSize)
    {
        byte[]? store = null;
        int filled = 0, first = 0, last = 0, headerLength = 0;
        ushort instance = 0;
        uint next = 1;
        int at = 2;
        while (at + 4 <= file.Length && file[at] == 0xFF)
        {
            byte marker = file[at + 1];
            if (marker == 0xFF)
            {
                at++;
                continue;
            }

            if (marker is 0xDA or 0xD9)
            {
                break;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(file[(at + 2)..]);
            int end = at + 2 + length;
            ReadOnlySpan<byte> data = file[Math.Min(at + 4, file.Length)..Math.Clamp(end, Math.Min(at + 4, file.Length), file.Length)];
            bool isJumbf = marker == 0xEB && data.StartsWith("JP"u8);
            if (length < 2 || end > file.Length)
            {
                return isJumbf || store is not null ? Failed(ManifestLocation.Jpeg, "A segment of the manifest is cut off.") : default;
            }

            if (isJumbf && data.Length >= SegmentHeader + 8)
            {
                ushort box = BinaryPrimitives.ReadUInt16BigEndian(data[2..]);
                uint sequence = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
                if (store is null && sequence == 1 && IsManifestStore(data[SegmentHeader..]))
                {
                    ulong size = BinaryPrimitives.ReadUInt32BigEndian(data[SegmentHeader..]);
                    headerLength = 8;
                    if (size == 1)
                    {
                        headerLength = 16;
                        size = BinaryPrimitives.ReadUInt64BigEndian(data[(SegmentHeader + 8)..]);
                    }

                    if (size > (ulong)maxSize)
                    {
                        return TooLarge(ManifestLocation.Jpeg, (long)Math.Min(size, long.MaxValue), maxSize);
                    }

                    // The file has to have the bytes that it announces before room is made for them.
                    if (size < (ulong)headerLength || size > (ulong)file.Length)
                    {
                        return Failed(ManifestLocation.Jpeg, "The length of the manifest store is wrong.");
                    }

                    store = new byte[(int)size];
                    instance = box;
                    first = at;
                    data[SegmentHeader..(SegmentHeader + headerLength)].CopyTo(store);
                    filled = headerLength;
                }
                else if (store is null || box != instance)
                {
                    at = end;
                    continue;
                }

                if (sequence != next++ || (last != 0 && at != last) || data.Length < SegmentHeader + headerLength || !data[SegmentHeader..(SegmentHeader + headerLength)].SequenceEqual(store.AsSpan(0, headerLength)))
                {
                    return Failed(ManifestLocation.Jpeg, "The segments of the manifest do not follow each other.");
                }

                ReadOnlySpan<byte> part = data[(SegmentHeader + headerLength)..];
                if (part.Length > store.Length - filled)
                {
                    return Failed(ManifestLocation.Jpeg, "The segments have more bytes than the manifest store.");
                }

                part.CopyTo(store.AsSpan(filled));
                filled += part.Length;
                last = end;
            }

            at = end;
        }

        return store is null ? default
            : filled != store.Length ? Failed(ManifestLocation.Jpeg, "The manifest store is not complete.")
            : new Extraction(store, ManifestLocation.Jpeg, first, last - first, null);
    }

    /// <summary>Finds the store of a file that need not fit into memory.</summary>
    /// <param name="file">The file: readable and seekable.</param>
    /// <param name="maxSize">The most bytes of a store.</param>
    /// <returns>What was found.</returns>
    internal static Extraction Extract(Stream file, int maxSize)
    {
        if (ZipManifest.IsZip(file))
        {
            return ZipManifest.Find(file, maxSize);
        }

        return Extract(ReadAll(file), maxSize);
    }

    /// <summary>Opens a file in memory for reading.</summary>
    internal static MemoryStream Open(ReadOnlyMemory<byte> file)
    {
        return MemoryMarshal.TryGetArray(file, out ArraySegment<byte> array)
            ? new MemoryStream(array.Array!, array.Offset, array.Count, writable: false)
            : new MemoryStream(file.ToArray(), writable: false);
    }

    /// <summary>Reads a file from its start.</summary>
    internal static byte[] ReadAll(Stream file)
    {
        if (file.Length > Array.MaxLength)
        {
            throw new FormatException("The file is too large to look for a manifest in it.");
        }

        file.Position = 0;
        byte[] content = new byte[(int)file.Length];
        file.ReadExactly(content);
        return content;
    }

    // The superbox of C2PA: its description box comes first and starts with the type of the content. Other JUMBF boxes of the file are somebody else's.
    internal static bool IsManifestStore(ReadOnlySpan<byte> box)
    {
        int header = box.Length >= 16 && BinaryPrimitives.ReadUInt32BigEndian(box) == 1 ? 16 : 8;
        return BinaryPrimitives.ReadUInt32BigEndian(box[4..]) == SuperboxType
            && box.Length >= header + 24
            && box.Slice(header + 4, 4).SequenceEqual("jumd"u8)
            && new Guid(box.Slice(header + 8, 16), bigEndian: true) == Manifest.C2paContentTypes.ManifestStore;
    }

    internal static Extraction Failed(ManifestLocation location, string error)
    {
        return new Extraction(null, location, 0, 0, error);
    }

    internal static Extraction TooLarge(ManifestLocation location, long size, int maxSize)
    {
        return Failed(location, string.Create(CultureInfo.InvariantCulture, $"The manifest store has {size} bytes; the limit is {maxSize}."));
    }

    /// <summary>A store and the bytes of the file that hold it.</summary>
    /// <param name="Store">The bytes of the store, or <see langword="null"/>.</param>
    /// <param name="Location">Where it is.</param>
    /// <param name="Start">The first byte of the chunk or of the segments.</param>
    /// <param name="Length">The number of their bytes.</param>
    /// <param name="Error">Why the store cannot be read.</param>
    internal readonly record struct Extraction(byte[]? Store, ManifestLocation Location, long Start, long Length, string? Error)
    {
        /// <summary>Gets further ranges that hold a checksum of the store and that this reader has compared with it, so a signature need not cover them.</summary>
        internal IReadOnlyList<DataHashRange> Checksums { get; init; } = [];

        /// <summary>Tells whether all bytes of a range belong to the manifest.</summary>
        internal bool Covers(DataHashRange range)
        {
            long start = Start;
            long end = Start + Length;
            return range.Length == 0 || (range.Start >= start && range.End <= end) || Checksums.Any(checksum => range.Start >= checksum.Start && range.End <= checksum.End);
        }

        /// <summary>Gives the extraction unless there is a store that cannot be read.</summary>
        /// <exception cref="FormatException">There is one.</exception>
        internal Extraction OrThrow()
        {
            return Error is null ? this : throw new FormatException("The file already has a manifest that cannot be read, so it cannot be kept as an ingredient: " + Error);
        }
    }
}
