// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads TIFF and BigTIFF headers (spec 14 section 6.6): the tags of the first image file directory, then the pages
/// counted along the directory chain, up to <see cref="SniffOptions.MaxTiffPages"/>.
/// </summary>
internal static class TiffSniffer
{
    private const ushort TagImageWidth = 256;
    private const ushort TagImageLength = 257;
    private const ushort TagBitsPerSample = 258;
    private const ushort TagPhotometric = 262;
    private const ushort TagOrientation = 274;
    private const ushort TagSamplesPerPixel = 277;
    private const ushort TagXResolution = 282;
    private const ushort TagYResolution = 283;
    private const ushort TagResolutionUnit = 296;
    private const ushort TagExtraSamples = 338;
    private const ushort TagIccProfile = 34675;

    // The bytes a page hop reads: the entry count and the next-directory offset.
    private const long BytesPerPageHop = 16;

    internal static bool TryRead(ref SniffReader reader, SniffOptions options, ref SniffedImage image)
    {
        if (!reader.TryRead(0, 8, out ReadOnlySpan<byte> header))
        {
            return false;
        }

        bool bigEndian = header[0] == (byte)'M';
        bool bigTiff = bigEndian ? header[3] == 0x2B : header[2] == 0x2B;
        ulong firstIfd;
        if (bigTiff)
        {
            // Offset size (must be 8), a zero word, then the 8-byte offset of the first directory.
            if (!reader.TryReadUInt16(4, bigEndian, out ushort offsetSize) || offsetSize != 8
                || !reader.TryReadUInt16(6, bigEndian, out ushort zero) || zero != 0
                || !reader.TryReadUInt64(8, bigEndian, out firstIfd))
            {
                return false;
            }
        }
        else
        {
            if (!reader.TryReadUInt32(4, bigEndian, out uint small))
            {
                return false;
            }

            firstIfd = small;
        }

        TiffContext context = new(bigEndian, bigTiff, 0, long.MaxValue);
        reader.ReadAhead = 1024;
        if (!TiffIfd.TryReadHeader(ref reader, context, firstIfd, options.MaxIfdEntries, out long entries, out int count)
            || !ReadFirstDirectory(ref reader, context, entries, count, options, ref image))
        {
            return false;
        }

        image.FrameCount = CountPages(ref reader, context, entries, count, options);
        return true;
    }

    private static bool ReadFirstDirectory(ref SniffReader reader, in TiffContext context, long entries, int count, SniffOptions options, ref SniffedImage image)
    {
        ulong width = 0;
        ulong height = 0;
        ulong bitsPerSample = 1;
        ulong samples = 1;
        ulong photometric = ulong.MaxValue;
        ulong extraSamples = ulong.MaxValue;
        ulong unit = 2;
        double xResolution = 0;
        double yResolution = 0;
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
                case TagImageLength:
                    _ = TiffIfd.TryReadUnsigned(ref reader, context, entry, out height);
                    break;
                case TagBitsPerSample:
                    if (!TiffIfd.TryReadUnsigned(ref reader, context, entry, out bitsPerSample))
                    {
                        bitsPerSample = 0;
                    }

                    break;
                case TagPhotometric:
                    if (!TiffIfd.TryReadUnsigned(ref reader, context, entry, out photometric))
                    {
                        photometric = ulong.MaxValue;
                    }

                    break;
                case TagSamplesPerPixel:
                    if (!TiffIfd.TryReadUnsigned(ref reader, context, entry, out samples))
                    {
                        samples = 0;
                    }

                    break;
                case TagExtraSamples:
                    if (!TiffIfd.TryReadUnsigned(ref reader, context, entry, out extraSamples))
                    {
                        extraSamples = ulong.MaxValue;
                    }

                    break;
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
                case TagIccProfile:
                    image.HasIccProfile = true;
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
        image.BitsPerSample = (int)Math.Min(bitsPerSample, 64);
        image.SamplesPerPixel = (int)Math.Min(samples, 256);

        // ResolutionUnit: 1 = none, 2 = inch (the default), 3 = centimetre.
        double scale = unit switch
        {
            2 => 1.0,
            3 => 2.54,
            _ => 0.0,
        };

        if (scale > 0)
        {
            image.SetDensity(xResolution * scale, yResolution * scale, primary: true);
        }

        SetColor(photometric, extraSamples, ref image);
        return true;
    }

    // Photometric interpretation and the number of samples decide the colour type; ExtraSamples says whether the extra sample is alpha.
    private static void SetColor(ulong photometric, ulong extraSamples, ref SniffedImage image)
    {
        int samples = image.SamplesPerPixel;
        int colorSamples;
        ImageColorType colorType;
        ImageColorType withAlpha = ImageColorType.Unknown;
        switch (photometric)
        {
            case 0:
            case 1:
                colorSamples = 1;
                colorType = image.BitsPerSample == 1 && samples == 1 ? ImageColorType.Bilevel : ImageColorType.Gray;
                withAlpha = ImageColorType.GrayAlpha;
                break;
            case 2:
                colorSamples = 3;
                colorType = ImageColorType.Rgb;
                withAlpha = ImageColorType.Rgba;
                break;
            case 3:
                colorSamples = 1;
                colorType = ImageColorType.Palette;
                break;
            case 5:
                colorSamples = 4;
                colorType = ImageColorType.Cmyk;
                break;
            case 6:
                colorSamples = 3;
                colorType = ImageColorType.YCbCr;
                break;
            case 8 or 9 or 10:
                colorSamples = 3;
                colorType = ImageColorType.Lab;
                break;
            default:
                return;
        }

        if (samples <= colorSamples)
        {
            image.ColorType = colorType;
            image.HasAlpha = false;
            return;
        }

        // Extra samples: 1 = associated alpha, 2 = unassociated alpha, 0 = unspecified.
        if (extraSamples is 1 or 2)
        {
            image.ColorType = withAlpha != ImageColorType.Unknown ? withAlpha : colorType;
            image.HasAlpha = true;
        }
        else
        {
            image.ColorType = colorType;
            image.HasAlpha = extraSamples == 0 ? null : false;
        }
    }

    // Follows the directory chain; offsets must increase, which also ends cycles. The reads are tiny, so the budget of a
    // stream grows with the cap.
    private static int CountPages(ref SniffReader reader, in TiffContext context, long entries, int count, SniffOptions options)
    {
        reader.ReadAhead = 0;
        reader.ExtendBudget(options.MaxTiffPages * BytesPerPageHop);
        int pages = 1;
        ulong current = (ulong)(entries - (context.BigTiff ? 8 : 2));
        long currentEntries = entries;
        int currentCount = count;
        while (pages < options.MaxTiffPages
            && TiffIfd.TryReadNext(ref reader, context, currentEntries, currentCount, out ulong next)
            && next > current
            && TiffIfd.TryReadHeader(ref reader, context, next, options.MaxIfdEntries, out currentEntries, out currentCount))
        {
            current = next;
            pages++;
        }

        return pages;
    }
}
