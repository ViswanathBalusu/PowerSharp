// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads PNG headers (spec 14 section 6.6): <c>IHDR</c>, then the chunks that precede the image data (<c>pHYs</c>,
/// <c>acTL</c>, <c>cICP</c>, <c>iCCP</c>, <c>tRNS</c>, <c>eXIf</c>).
/// </summary>
internal static class PngSniffer
{
    private const int MaxChunks = 1024;
    private const int SignatureLength = 8;
    private const int IhdrBodyLength = 13;

    // Chunk types as big-endian four-character codes.
    private const uint Ihdr = 0x49484452;
    private const uint Idat = 0x49444154;
    private const uint Iend = 0x49454E44;
    private const uint Phys = 0x70485973;
    private const uint Actl = 0x6163544C;
    private const uint Cicp = 0x63494350;
    private const uint Iccp = 0x69434350;
    private const uint Trns = 0x74524E53;
    private const uint Exif = 0x65584966;

    private const uint TransferPq = 16;
    private const uint TransferHlg = 18;

    internal static bool TryRead(ref SniffReader reader, SniffOptions options, ref SniffedImage image)
    {
        if (!reader.TryRead(SignatureLength, 8 + IhdrBodyLength, out ReadOnlySpan<byte> ihdr)
            || BinaryPrimitives.ReadUInt32BigEndian(ihdr) != IhdrBodyLength
            || BinaryPrimitives.ReadUInt32BigEndian(ihdr.Slice(4)) != Ihdr)
        {
            return false;
        }

        uint width = BinaryPrimitives.ReadUInt32BigEndian(ihdr.Slice(8));
        uint height = BinaryPrimitives.ReadUInt32BigEndian(ihdr.Slice(12));
        byte depth = ihdr[16];
        byte colorType = ihdr[17];
        byte compression = ihdr[18];
        byte filter = ihdr[19];
        byte interlace = ihdr[20];
        if (width is 0 or > int.MaxValue || height is 0 or > int.MaxValue || compression != 0 || filter != 0 || interlace > 1
            || !TrySetColor(colorType, depth, ref image))
        {
            return false;
        }

        image.PixelWidth = (int)width;
        image.PixelHeight = (int)height;
        image.IsInterlaced = interlace == 1;

        bool hasAlphaChannel = colorType is 4 or 6;
        bool transparency = false;
        bool reachedData = false;
        long offset = SignatureLength + 8 + IhdrBodyLength + 4;
        for (int chunk = 0; chunk < MaxChunks; chunk++)
        {
            if (!reader.TryRead(offset, 8, out ReadOnlySpan<byte> header))
            {
                break;
            }

            uint length = BinaryPrimitives.ReadUInt32BigEndian(header);
            uint type = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(4));
            long body = offset + 8;
            if (length > int.MaxValue)
            {
                break;
            }

            if (type is Idat or Iend)
            {
                reachedData = true;
                break;
            }

            switch (type)
            {
                case Phys:
                    ReadDensity(ref reader, body, length, ref image);
                    break;
                case Actl:
                    ReadAnimation(ref reader, body, length, options, ref image);
                    break;
                case Cicp:
                    if (length >= 4 && reader.TryRead(body, 4, out ReadOnlySpan<byte> cicp))
                    {
                        image.IsHdr = cicp[1] is (byte)TransferPq or (byte)TransferHlg;
                    }

                    break;
                case Iccp:
                    image.HasIccProfile = true;
                    break;
                case Trns:
                    transparency = true;
                    break;
                case Exif:
                    ExifReader.Read(ref reader, body, body + length, options, ref image);
                    break;
                default:
                    break;
            }

            offset = body + length + 4;
        }

        if (hasAlphaChannel || transparency)
        {
            image.HasAlpha = true;
        }
        else if (reachedData)
        {
            image.HasAlpha = false;
        }

        return true;
    }

    // Colour types and the bit depths the format allows for each.
    private static bool TrySetColor(byte colorType, byte depth, ref SniffedImage image)
    {
        switch (colorType)
        {
            case 0 when depth is 1 or 2 or 4 or 8 or 16:
                image.ColorType = depth == 1 ? ImageColorType.Bilevel : ImageColorType.Gray;
                image.SamplesPerPixel = 1;
                break;
            case 2 when depth is 8 or 16:
                image.ColorType = ImageColorType.Rgb;
                image.SamplesPerPixel = 3;
                break;
            case 3 when depth is 1 or 2 or 4 or 8:
                image.ColorType = ImageColorType.Palette;
                image.SamplesPerPixel = 1;
                break;
            case 4 when depth is 8 or 16:
                image.ColorType = ImageColorType.GrayAlpha;
                image.SamplesPerPixel = 2;
                break;
            case 6 when depth is 8 or 16:
                image.ColorType = ImageColorType.Rgba;
                image.SamplesPerPixel = 4;
                break;
            default:
                return false;
        }

        image.BitsPerSample = depth;
        return true;
    }

    // pHYs: pixels per unit on x, on y, then the unit (1 = metre).
    private static void ReadDensity(ref SniffReader reader, long body, uint length, ref SniffedImage image)
    {
        if (length < 9 || !reader.TryRead(body, 9, out ReadOnlySpan<byte> data) || data[8] != 1)
        {
            return;
        }

        double x = BinaryPrimitives.ReadUInt32BigEndian(data) * 0.0254;
        double y = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(4)) * 0.0254;
        image.SetDensity(x, y, primary: true);
    }

    // acTL: the number of frames, then the number of plays.
    private static void ReadAnimation(ref SniffReader reader, long body, uint length, SniffOptions options, ref SniffedImage image)
    {
        if (length < 8 || !reader.TryReadUInt32(body, bigEndian: true, out uint frames) || frames == 0)
        {
            return;
        }

        image.FrameCount = (int)Math.Min(frames, (uint)options.MaxFrames);
        image.IsAnimated = frames > 1;
    }
}
