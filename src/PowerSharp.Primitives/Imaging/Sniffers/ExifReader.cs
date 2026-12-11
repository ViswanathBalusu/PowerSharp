// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads the orientation and the resolution from the first directory of an Exif block, as found in JPEG APP1 segments,
/// PNG <c>eXIf</c> chunks and WebP <c>EXIF</c> chunks. Anything malformed is skipped.
/// </summary>
internal static class ExifReader
{
    private const ushort TagXResolution = 0x011A;
    private const ushort TagYResolution = 0x011B;
    private const ushort TagResolutionUnit = 0x0128;
    private const ushort TagOrientation = 0x0112;

    /// <summary>Reads the Exif fields of a TIFF structure.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="tiffStart">The offset of the TIFF header (after any <c>Exif\0\0</c> prefix).</param>
    /// <param name="tiffEnd">The offset where the block ends.</param>
    /// <param name="options">The limits.</param>
    /// <param name="image">The result being filled: orientation and (secondary) resolution.</param>
    internal static void Read(ref SniffReader reader, long tiffStart, long tiffEnd, SniffOptions options, ref SniffedImage image)
    {
        if (tiffEnd - tiffStart < 12 || !reader.TryRead(tiffStart, 4, out ReadOnlySpan<byte> header))
        {
            return;
        }

        bool bigEndian;
        if (header[0] == (byte)'I' && header[1] == (byte)'I' && header[2] == 0x2A && header[3] == 0)
        {
            bigEndian = false;
        }
        else if (header[0] == (byte)'M' && header[1] == (byte)'M' && header[2] == 0 && header[3] == 0x2A)
        {
            bigEndian = true;
        }
        else
        {
            return;
        }

        TiffContext context = new(bigEndian, bigTiff: false, tiffStart, tiffEnd);
        if (!reader.TryReadUInt32(tiffStart + 4, bigEndian, out uint ifdOffset)
            || !TiffIfd.TryReadHeader(ref reader, context, ifdOffset, options.MaxIfdEntries, out long entries, out int count))
        {
            return;
        }

        double xResolution = 0;
        double yResolution = 0;
        ulong unit = 2;
        for (int i = 0; i < count; i++)
        {
            if (!TiffIfd.TryReadEntry(ref reader, context, entries + ((long)i * context.EntrySize), out TiffEntry entry))
            {
                break;
            }

            switch (entry.Tag)
            {
                case TagOrientation:
                    if (TiffIfd.TryReadUnsigned(ref reader, context, entry, out ulong orientation))
                    {
                        image.Orientation = SniffedImage.ToOrientation(orientation);
                    }

                    break;
                case TagXResolution:
                    _ = TiffIfd.TryReadRational(ref reader, context, entry, out xResolution);
                    break;
                case TagYResolution:
                    _ = TiffIfd.TryReadRational(ref reader, context, entry, out yResolution);
                    break;
                case TagResolutionUnit:
                    _ = TiffIfd.TryReadUnsigned(ref reader, context, entry, out unit);
                    break;
                default:
                    break;
            }
        }

        double scale = unit switch
        {
            2 => 1.0,
            3 => 2.54,
            _ => 0.0,
        };

        if (scale > 0)
        {
            image.SetDensity(xResolution * scale, yResolution * scale, primary: false);
        }
    }
}
