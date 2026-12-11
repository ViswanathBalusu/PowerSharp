// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads JPEG headers (spec 14 section 6.6, FR-IMG-172): skips marker segments by their length (seeking when the stream
/// can) up to the first start-of-frame marker, collecting JFIF density, Exif orientation and resolution, ICC presence and
/// the Adobe colour transform on the way.
/// </summary>
internal static class JpegSniffer
{
    // Segments before the frame header: real files have a few dozen.
    private const int MaxSegments = 4096;

    // Bytes that are not a marker prefix, and fill bytes (0xFF) in front of a marker, tolerated in a row.
    private const int MaxPadding = 1024;

    private const int AdobeUnknown = -1;

    internal static bool TryRead(ref SniffReader reader, SniffOptions options, ref SniffedImage image)
    {
        long position = 2;
        int adobeTransform = AdobeUnknown;
        for (int segment = 0; segment < MaxSegments; segment++)
        {
            if (!TryFindMarker(ref reader, ref position, out byte marker))
            {
                return false;
            }

            // Markers without a length: TEM, SOI and the restart markers.
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD8))
            {
                continue;
            }

            // End of image or start of scan before a frame header: there is no size.
            if (marker == 0xD9 || marker == 0xDA)
            {
                return false;
            }

            if (!reader.TryReadUInt16(position, bigEndian: true, out ushort length) || length < 2)
            {
                return false;
            }

            long body = position + 2;
            int bodyLength = length - 2;
            if (IsStartOfFrame(marker))
            {
                return ReadFrame(ref reader, marker, body, bodyLength, adobeTransform, ref image);
            }

            switch (marker)
            {
                case 0xE0:
                    ReadJfif(ref reader, body, bodyLength, ref image);
                    break;
                case 0xE1:
                    ReadExif(ref reader, body, bodyLength, options, ref image);
                    break;
                case 0xE2:
                    ReadIcc(ref reader, body, bodyLength, ref image);
                    break;
                case 0xEE:
                    adobeTransform = ReadAdobe(ref reader, body, bodyLength, adobeTransform);
                    break;
                default:
                    break;
            }

            position += length;
        }

        return false;
    }

    // Moves to the byte after the next marker code. Stray bytes and 0xFF00 stuffing are skipped (up to a bound).
    private static bool TryFindMarker(ref SniffReader reader, ref long position, out byte marker)
    {
        marker = 0;
        int padding = 0;
        while (true)
        {
            if (!reader.TryReadByte(position, out byte value))
            {
                return false;
            }

            position++;
            if (value != 0xFF)
            {
                if (++padding > MaxPadding)
                {
                    return false;
                }

                continue;
            }

            byte next;
            do
            {
                if (!reader.TryReadByte(position, out next) || ++padding > MaxPadding)
                {
                    return false;
                }

                position++;
            }
            while (next == 0xFF);

            if (next == 0x00)
            {
                continue;
            }

            marker = next;
            return true;
        }
    }

    // SOF0..SOF15 except DHT (C4), JPG (C8) and DAC (CC).
    private static bool IsStartOfFrame(byte marker)
    {
        return marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
    }

    // SOF: precision, height, width, component count, then three bytes per component.
    private static bool ReadFrame(ref SniffReader reader, byte marker, long body, int bodyLength, int adobeTransform, ref SniffedImage image)
    {
        if (bodyLength < 6 || !reader.TryRead(body, 6, out ReadOnlySpan<byte> frame))
        {
            return false;
        }

        int precision = frame[0];
        int height = BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(1));
        int width = BinaryPrimitives.ReadUInt16BigEndian(frame.Slice(3));
        int components = frame[5];
        if (width == 0 || height == 0 || components == 0)
        {
            return false;
        }

        image.PixelWidth = width;
        image.PixelHeight = height;
        image.BitsPerSample = precision;
        image.SamplesPerPixel = components;
        image.HasAlpha = false;
        image.IsInterlaced = marker is 0xC2 or 0xC6 or 0xCA or 0xCE;
        image.ColorType = ClassifyColor(ref reader, body, bodyLength, components, adobeTransform);
        return true;
    }

    private static ImageColorType ClassifyColor(ref SniffReader reader, long body, int bodyLength, int components, int adobeTransform)
    {
        switch (components)
        {
            case 1:
                return ImageColorType.Gray;
            case 3:
                if (adobeTransform == 0)
                {
                    return ImageColorType.Rgb;
                }

                // Components named R, G and B (the ids 'R', 'G', 'B') are stored without a colour transform.
                if (adobeTransform == AdobeUnknown && bodyLength >= 6 + 9 && reader.TryRead(body + 6, 9, out ReadOnlySpan<byte> ids)
                    && ids[0] == (byte)'R' && ids[3] == (byte)'G' && ids[6] == (byte)'B')
                {
                    return ImageColorType.Rgb;
                }

                return ImageColorType.YCbCr;
            case 4:
                return adobeTransform == 2 ? ImageColorType.Ycck : ImageColorType.Cmyk;
            default:
                return ImageColorType.Unknown;
        }
    }

    // APP0 "JFIF\0", version (2), units (1), x density (2), y density (2). Units 0 is only an aspect ratio.
    private static void ReadJfif(ref SniffReader reader, long body, int bodyLength, ref SniffedImage image)
    {
        if (bodyLength < 14 || !reader.TryRead(body, 14, out ReadOnlySpan<byte> data)
            || !data.Slice(0, 5).SequenceEqual("JFIF\0"u8))
        {
            return;
        }

        int units = data[7];
        double x = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(8));
        double y = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(10));
        if (units == 1)
        {
            image.SetDensity(x, y, primary: true);
        }
        else if (units == 2)
        {
            image.SetDensity(x * 2.54, y * 2.54, primary: true);
        }
    }

    // APP1 "Exif\0\0" followed by a TIFF structure.
    private static void ReadExif(ref SniffReader reader, long body, int bodyLength, SniffOptions options, ref SniffedImage image)
    {
        if (bodyLength < 6 + 12 || !reader.TryRead(body, 6, out ReadOnlySpan<byte> prefix) || !prefix.SequenceEqual("Exif\0\0"u8))
        {
            return;
        }

        ExifReader.Read(ref reader, body + 6, body + bodyLength, options, ref image);
    }

    // APP2 "ICC_PROFILE\0": the profile may be split over several segments; one is enough to know it is there.
    private static void ReadIcc(ref SniffReader reader, long body, int bodyLength, ref SniffedImage image)
    {
        if (bodyLength >= 12 && reader.TryRead(body, 12, out ReadOnlySpan<byte> prefix) && prefix.SequenceEqual("ICC_PROFILE\0"u8))
        {
            image.HasIccProfile = true;
        }
    }

    // APP14 "Adobe": version (2), flags (4), then the colour transform byte.
    private static int ReadAdobe(ref SniffReader reader, long body, int bodyLength, int current)
    {
        if (bodyLength >= 12 && reader.TryRead(body, 12, out ReadOnlySpan<byte> data) && data.Slice(0, 5).SequenceEqual("Adobe"u8))
        {
            return data[11];
        }

        return current;
    }
}
