// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using PowerSharp.Imaging.Codecs.Bmp;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Icon;

/// <summary>
/// The decoder of ICO and CUR files (the ICONDIR structure; spec 14 FR-IMG-370..372): every entry is a PNG stream or a DIB with a
/// colour image and an AND mask. <see cref="DecodeOptions.FrameIndex"/> selects the entry, and -1 the best one.
/// </summary>
/// <param name="format"><see cref="ImageFormat.Icon"/> or <see cref="ImageFormat.Cursor"/>.</param>
internal sealed class IconDecoder(ImageFormat format) : IImageDecoder
{
    private const int HeaderBytes = 6;
    private const int EntryBytes = 16;

    private static ReadOnlySpan<byte> PngSignature => [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10];

    /// <inheritdoc />
    public ImageFormat Format => format;

    /// <inheritdoc />
    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        byte[] buffer = CodecSupport.ReadAll(data, request, format, out int length);
        try
        {
            return Decode(buffer.AsSpan(0, length), request);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <inheritdoc />
    public RasterImage Decode(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (data.Length < HeaderBytes || data[0] != 0 || data[1] != 0 || data[3] != 0 || data[2] is not (1 or 2))
        {
            request.Fail(format, "The data is not an icon or cursor file or ends inside its header.", data.Length);
        }

        int declared = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
        int count = Math.Min(declared, (data.Length - HeaderBytes) / EntryBytes);
        if (count == 0)
        {
            request.Fail(format, "The data holds no entry.", data.Length);
        }

        if (count < declared)
        {
            request.Reporter.Report(DiagnosticDescriptors.ImageDataCorrupt, new DiagnosticLocation(PartName: format.ToString()), deduplicationKey: "directory");
        }

        int index = request.Options.FrameIndex < 0 ? Best(data, count, request) : CodecSupport.SelectFrame(request, format, count);
        ReadOnlySpan<byte> entry = data.Slice(HeaderBytes + (index * EntryBytes), EntryBytes);
        long length = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
        long offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
        if (offset < HeaderBytes || offset >= data.Length || length == 0)
        {
            request.Fail(format, "The entry lies outside the file.", offset);
        }

        ReadOnlySpan<byte> image = data.Slice((int)offset, (int)Math.Min(length, data.Length - offset));
        return image.StartsWith(PngSignature)
            ? new Png.PngDecoder().Decode(image, request)
            : BmpDecoder.DecodeDib(image, 0, true, request);
    }

    // The smallest entry at least as large as the target, else the largest one; ties go to the higher bit depth (FR-IMG-372).
    private static int Best(ReadOnlySpan<byte> data, int count, DecodeRequest request)
    {
        int wantedWidth = request.Options.TargetSize?.Width ?? int.MaxValue;
        int wantedHeight = request.Options.TargetSize?.Height ?? int.MaxValue;
        int best = 0;
        (bool Covers, long Area, int Depth) chosen = default;
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> entry = data.Slice(HeaderBytes + (i * EntryBytes), EntryBytes);
            int width = entry[0] == 0 ? 256 : entry[0];
            int height = entry[1] == 0 ? 256 : entry[1];
            (bool Covers, long Area, int Depth) next = (width >= wantedWidth && height >= wantedHeight, (long)width * height, Depth(data, entry));
            bool better = i == 0
                || (next.Covers != chosen.Covers ? next.Covers
                    : next.Area != chosen.Area ? next.Covers == (next.Area < chosen.Area)
                    : next.Depth > chosen.Depth);
            if (better)
            {
                best = i;
                chosen = next;
            }
        }

        return best;
    }

    // The bit depth of an entry from its image; a cursor keeps its hot spot where an icon states the depth.
    private static int Depth(ReadOnlySpan<byte> data, ReadOnlySpan<byte> entry)
    {
        long offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
        if (offset >= data.Length)
        {
            return 0;
        }

        ReadOnlySpan<byte> image = data[(int)offset..];
        if (image.StartsWith(PngSignature))
        {
            // IHDR: the bit depth and the colour type are at 24 and 25.
            if (image.Length < 26)
            {
                return 0;
            }

            int channels = image[25] switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };
            return image[24] * channels;
        }

        return image.Length >= 16 ? BinaryPrimitives.ReadUInt16LittleEndian(image[14..]) : 0;
    }
}
