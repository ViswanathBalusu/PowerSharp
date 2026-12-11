// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads WebP headers (spec 14 section 6.6): the first chunk (<c>VP8 </c>, <c>VP8L</c> or <c>VP8X</c>) and, for the
/// extended format, the chunks that follow it (<c>EXIF</c>, <c>ANMF</c>, <c>ALPH</c>).
/// </summary>
internal static class WebPSniffer
{
    private const int RiffHeaderLength = 12;
    private const int ChunkHeaderLength = 8;

    // Chunk types as big-endian four-character codes.
    private const uint Vp8 = 0x56503820;
    private const uint Vp8L = 0x5650384C;
    private const uint Vp8X = 0x56503858;
    private const uint Anmf = 0x414E4D46;
    private const uint Alph = 0x414C5048;
    private const uint ExifChunk = 0x45584946;

    // The canvas dimensions of VP8X and the animation flag live in the first ten payload bytes.
    private const int Vp8XPayload = 10;

    internal static bool TryRead(ref SniffReader reader, SniffOptions options, ref SniffedImage image)
    {
        if (!reader.TryRead(RiffHeaderLength, ChunkHeaderLength, out ReadOnlySpan<byte> chunk))
        {
            return false;
        }

        uint type = BinaryPrimitives.ReadUInt32BigEndian(chunk);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunk.Slice(4));
        long payload = RiffHeaderLength + ChunkHeaderLength;
        switch (type)
        {
            case Vp8:
                return ReadLossy(ref reader, payload, size, ref image);
            case Vp8L:
                return ReadLossless(ref reader, payload, size, ref image);
            case Vp8X:
                return ReadExtended(ref reader, payload, size, options, ref image);
            default:
                return false;
        }
    }

    // VP8 key frame: a 3-byte frame tag (bit 0 clear = key frame), the start code 9D 01 2A, then 14-bit width and height.
    private static bool ReadLossy(ref SniffReader reader, long payload, uint size, ref SniffedImage image)
    {
        if (size < 10 || !reader.TryRead(payload, 10, out ReadOnlySpan<byte> frame)
            || (frame[0] & 1) != 0 || frame[3] != 0x9D || frame[4] != 0x01 || frame[5] != 0x2A)
        {
            return false;
        }

        int width = BinaryPrimitives.ReadUInt16LittleEndian(frame.Slice(6)) & 0x3FFF;
        int height = BinaryPrimitives.ReadUInt16LittleEndian(frame.Slice(8)) & 0x3FFF;
        if (width == 0 || height == 0)
        {
            return false;
        }

        image.PixelWidth = width;
        image.PixelHeight = height;
        SetColor(alpha: false, ref image);
        image.HasAlpha = false;
        return true;
    }

    // VP8L: the signature byte 0x2F, then 14 bits of width - 1, 14 bits of height - 1, an alpha flag and a 3-bit version.
    private static bool ReadLossless(ref SniffReader reader, long payload, uint size, ref SniffedImage image)
    {
        if (size < 5 || !reader.TryRead(payload, 5, out ReadOnlySpan<byte> header) || header[0] != 0x2F)
        {
            return false;
        }

        uint bits = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(1));
        if ((bits >> 29) != 0)
        {
            return false;
        }

        image.PixelWidth = (int)(bits & 0x3FFF) + 1;
        image.PixelHeight = (int)((bits >> 14) & 0x3FFF) + 1;
        bool alpha = ((bits >> 28) & 1) != 0;
        SetColor(alpha, ref image);
        image.HasAlpha = alpha;
        return true;
    }

    // VP8X: a flags byte, three reserved bytes, then the canvas width - 1 and height - 1 as 24-bit integers.
    private static bool ReadExtended(ref SniffReader reader, long payload, uint size, SniffOptions options, ref SniffedImage image)
    {
        if (size < Vp8XPayload || !reader.TryRead(payload, Vp8XPayload, out ReadOnlySpan<byte> header))
        {
            return false;
        }

        int flags = header[0];
        int width = (header[4] | (header[5] << 8) | (header[6] << 16)) + 1;
        int height = (header[7] | (header[8] << 8) | (header[9] << 16)) + 1;
        bool alpha = (flags & 0x10) != 0;
        bool animated = (flags & 0x02) != 0;
        image.PixelWidth = width;
        image.PixelHeight = height;
        image.HasIccProfile = (flags & 0x20) != 0;
        image.IsAnimated = animated;
        SetColor(alpha, ref image);
        image.HasAlpha = alpha;

        // The chunks after the header: frames, then (usually after the image data) the Exif block.
        int frames = 0;
        long offset = payload + size + (size & 1);
        reader.ReadAhead = 0;
        int maxChunks = (options.MaxFrames * 4) + 64;
        for (int i = 0; i < maxChunks && frames < options.MaxFrames; i++)
        {
            if (!reader.TryRead(offset, ChunkHeaderLength, out ReadOnlySpan<byte> next))
            {
                break;
            }

            uint nextType = BinaryPrimitives.ReadUInt32BigEndian(next);
            uint nextSize = BinaryPrimitives.ReadUInt32LittleEndian(next.Slice(4));
            long body = offset + ChunkHeaderLength;
            switch (nextType)
            {
                case Anmf:
                    frames++;
                    break;
                case Alph:
                    image.HasAlpha = true;
                    break;
                case ExifChunk:
                    ReadExif(ref reader, body, nextSize, options, ref image);
                    break;
                default:
                    break;
            }

            offset = body + nextSize + (nextSize & 1);
        }

        if (animated)
        {
            // The number of frames is as counted; 0 when none was reached within the scan bounds.
            image.FrameCount = frames;
        }

        return true;
    }

    // An EXIF chunk holds a TIFF structure, with or without the "Exif\0\0" prefix some writers add.
    private static void ReadExif(ref SniffReader reader, long body, uint size, SniffOptions options, ref SniffedImage image)
    {
        if (size < 12 || !reader.TryRead(body, 6, out ReadOnlySpan<byte> prefix))
        {
            return;
        }

        long start = prefix.SequenceEqual("Exif\0\0"u8) ? body + 6 : body;
        ExifReader.Read(ref reader, start, body + size, options, ref image);
    }

    private static void SetColor(bool alpha, ref SniffedImage image)
    {
        image.ColorType = alpha ? ImageColorType.Rgba : ImageColorType.Rgb;
        image.BitsPerSample = 8;
        image.SamplesPerPixel = alpha ? 4 : 3;
    }
}
