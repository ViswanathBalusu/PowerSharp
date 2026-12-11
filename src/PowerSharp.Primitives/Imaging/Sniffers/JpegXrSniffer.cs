// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads JPEG XR (HD Photo) headers (spec 14 section 6.6, "IFD tags"): a little-endian TIFF-style directory whose
/// tags give the image width and height, the resolution in pixels per inch and the presence of a separate alpha plane.
/// </summary>
internal static class JpegXrSniffer
{
    private const ushort TagImageWidth = 0xBC80;
    private const ushort TagImageHeight = 0xBC81;
    private const ushort TagWidthResolution = 0xBC82;
    private const ushort TagHeightResolution = 0xBC83;
    private const ushort TagAlphaOffset = 0xBCC2;

    internal static bool TryRead(ref SniffReader reader, SniffOptions options, ref SniffedImage image)
    {
        if (!reader.TryRead(0, 8, out ReadOnlySpan<byte> header) || header[3] != 1)
        {
            return false;
        }

        TiffContext context = new(bigEndian: false, bigTiff: false, 0, SniffReader.WindowCapacity);
        ulong ifdOffset = (ulong)header[4] | ((ulong)header[5] << 8) | ((ulong)header[6] << 16) | ((ulong)header[7] << 24);
        if (!TiffIfd.TryReadHeader(ref reader, context, ifdOffset, options.MaxIfdEntries, out long entries, out int count))
        {
            return false;
        }

        ulong width = 0;
        ulong height = 0;
        double dpiX = 0;
        double dpiY = 0;
        for (int i = 0; i < count; i++)
        {
            if (!TiffIfd.TryReadEntry(ref reader, context, entries + ((long)i * context.EntrySize), out TiffEntry entry))
            {
                break;
            }

            switch (entry.Tag)
            {
                case TagImageWidth:
                    _ = TiffIfd.TryReadUnsigned(ref reader, context, entry, out width);
                    break;
                case TagImageHeight:
                    _ = TiffIfd.TryReadUnsigned(ref reader, context, entry, out height);
                    break;
                case TagWidthResolution:
                    _ = TiffIfd.TryReadFloat(ref reader, context, entry, out dpiX);
                    break;
                case TagHeightResolution:
                    _ = TiffIfd.TryReadFloat(ref reader, context, entry, out dpiY);
                    break;
                case TagAlphaOffset:
                    image.HasAlpha = true;
                    break;
                default:
                    break;
            }
        }

        if (width == 0 || height == 0 || width > int.MaxValue || height > int.MaxValue)
        {
            return false;
        }

        image.PixelWidth = (int)width;
        image.PixelHeight = (int)height;
        image.SetDensity(dpiX, dpiY, primary: true);
        return true;
    }
}
