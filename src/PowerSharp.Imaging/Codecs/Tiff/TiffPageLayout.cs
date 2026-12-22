// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Tiff;

/// <summary>What the entries of one directory say about the pixels of its page, checked for what this decoder can read.</summary>
internal sealed class TiffPageLayout
{
    internal int Width { get; private init; }

    internal int Height { get; private init; }

    internal int Bits { get; private init; }

    internal int Samples { get; private init; }

    internal int Compression { get; private init; }

    internal int Photometric { get; private init; }

    internal bool Planar { get; private set; }

    internal bool Predictor { get; private set; }

    internal bool LeastSignificantBitFirst { get; private init; }

    internal uint T4Options { get; private init; }

    internal bool Tiled { get; private set; }

    /// <summary>The width of a strip or tile.</summary>
    internal int SegmentWidth { get; private set; }

    /// <summary>The height of a tile, or the rows of a strip but the last.</summary>
    internal int SegmentHeight { get; private set; }

    internal TiffField Offsets { get; private set; }

    internal TiffField? Counts { get; private set; }

    /// <summary>The colour channels before the extra samples.</summary>
    internal int Colors { get; private set; }

    /// <summary>Whether the sample after the colour channels is an alpha.</summary>
    internal bool Alpha { get; private set; }

    internal bool Associated { get; private set; }

    internal PixelFormat Format { get; private set; }

    /// <summary>The planes, each with its own strips or tiles.</summary>
    internal int Planes => Planar ? Samples : 1;

    /// <summary>Reads a layout; fails through the request when the page cannot be decoded.</summary>
    internal static TiffPageLayout Read(scoped TiffReader reader, Dictionary<int, TiffField> entries, DecodeRequest request)
    {
        long width = Get(reader, entries, TiffTags.ImageWidth, 0);
        long height = Get(reader, entries, TiffTags.ImageLength, 0);
        if (width < 1 || height < 1 || width > int.MaxValue || height > int.MaxValue)
        {
            request.Fail(ImageFormat.Tiff, "The page has no width or height.");
        }

        long compression = Get(reader, entries, TiffTags.Compression, TiffTags.CompressionNone);
        bool fax = compression is TiffTags.CompressionCcittRle or TiffTags.CompressionGroup3 or TiffTags.CompressionGroup4;
        if (!fax && compression is not (TiffTags.CompressionNone or TiffTags.CompressionLzw or TiffTags.CompressionJpeg
            or TiffTags.CompressionDeflate or TiffTags.CompressionOldDeflate or TiffTags.CompressionPackBits))
        {
            request.FailUnsupported(ImageFormat.Tiff, "The compression of the page is not supported.");
        }

        long samples = Get(reader, entries, TiffTags.SamplesPerPixel, 1);
        long bits = Get(reader, entries, TiffTags.BitsPerSample, 1);
        if (samples is < 1 or > 16)
        {
            request.FailUnsupported(ImageFormat.Tiff, "The number of samples per pixel is not supported.");
        }

        if (entries.TryGetValue(TiffTags.BitsPerSample, out TiffField each))
        {
            for (int i = 1; i < Math.Min(each.Count, samples); i++)
            {
                if (reader.Value(each, i) != bits)
                {
                    request.FailUnsupported(ImageFormat.Tiff, "Samples of different sizes are not supported.");
                }
            }
        }

        if (bits is not (1 or 2 or 4 or 8 or 16))
        {
            request.FailUnsupported(ImageFormat.Tiff, "The number of bits per sample is not supported.");
        }

        if (Get(reader, entries, TiffTags.SampleFormat, 1) is not (1 or 4))
        {
            request.FailUnsupported(ImageFormat.Tiff, "Signed and floating-point samples are not supported.");
        }

        long photometric = Get(reader, entries, TiffTags.Photometric, fax ? 0 : -1);
        var layout = new TiffPageLayout
        {
            Width = (int)width,
            Height = (int)height,
            Bits = (int)bits,
            Samples = (int)samples,
            Compression = (int)compression,
            Photometric = (int)Math.Clamp(photometric, -1, int.MaxValue),
            LeastSignificantBitFirst = Get(reader, entries, TiffTags.FillOrder, 1) == 2,
            T4Options = (uint)Get(reader, entries, TiffTags.T4Options, 0),
        };
        layout.ChooseFormat(reader, entries, request);
        layout.ChooseSegments(reader, entries, request);
        if (fax && (bits != 1 || samples != 1))
        {
            request.Fail(ImageFormat.Tiff, "A CCITT compression needs one sample of one bit.");
        }

        long predictor = Get(reader, entries, TiffTags.Predictor, 1);
        if (predictor != 1 && compression is TiffTags.CompressionLzw or TiffTags.CompressionDeflate or TiffTags.CompressionOldDeflate)
        {
            if (predictor != 2 || bits < 8 || photometric == 6)
            {
                request.FailUnsupported(ImageFormat.Tiff, "The predictor is not supported for these samples.");
            }

            layout.Predictor = true;
        }

        return layout;
    }

    private static long Get(scoped TiffReader reader, Dictionary<int, TiffField> entries, int tag, long missing)
    {
        return entries.TryGetValue(tag, out TiffField field) ? reader.Value(field, 0) : missing;
    }

    // The colour model decides the pixel format of the image and which sample is its alpha.
    private void ChooseFormat(scoped TiffReader reader, Dictionary<int, TiffField> entries, DecodeRequest request)
    {
        bool wide = Bits == 16;
        switch (Photometric)
        {
            case 0 or 1:
                Colors = 1;
                break;
            case 2:
                Colors = 3;
                break;
            case 3:
                Colors = 1;
                if (Bits > 8 || !entries.TryGetValue(TiffTags.ColorMap, out TiffField map) || map.Count < 3 << Bits)
                {
                    request.Fail(ImageFormat.Tiff, "The palette page has no complete colour map.");
                }

                break;
            case 5:
                Colors = 4;
                if (Get(reader, entries, TiffTags.InkSet, 1) != 1 || Bits < 8)
                {
                    request.FailUnsupported(ImageFormat.Tiff, "Only 8-bit and 16-bit CMYK separations are supported.");
                }

                break;
            case 6:
                Colors = 3;
                if (Bits != 8 || (Compression != TiffTags.CompressionJpeg && Samples != 3))
                {
                    request.FailUnsupported(ImageFormat.Tiff, "Only 8-bit YCbCr of three samples is supported.");
                }

                break;
            default:
                request.FailUnsupported(ImageFormat.Tiff, "The photometric interpretation is not supported.");
                break;
        }

        if (Samples < Colors || (Colors > 1 && Bits < 8))
        {
            request.FailUnsupported(ImageFormat.Tiff, "The samples of the page do not fit its colour model.");
        }

        if (Samples > Colors && Photometric is 0 or 1 or 2 && Bits >= 8)
        {
            long extra = Get(reader, entries, TiffTags.ExtraSamples, 0);
            Alpha = extra is 1 or 2 || (extra == 0 && Samples == Colors + 1);
            Associated = extra == 1;
        }

        Format = Photometric switch
        {
            0 or 1 => Alpha ? (wide ? PixelFormat.Rgba64 : PixelFormat.GrayAlpha16) : wide ? PixelFormat.Gray16 : PixelFormat.Gray8,
            3 or 6 => PixelFormat.Rgb24,
            5 => PixelFormat.Cmyk32,
            _ => Alpha ? (wide ? PixelFormat.Rgba64 : PixelFormat.Rgba32) : wide ? PixelFormat.Rgb48 : PixelFormat.Rgb24,
        };
    }

    private void ChooseSegments(scoped TiffReader reader, Dictionary<int, TiffField> entries, DecodeRequest request)
    {
        Planar = Get(reader, entries, TiffTags.PlanarConfiguration, 1) == 2 && Samples > 1;
        if (Planar && (Photometric == 6 || Compression == TiffTags.CompressionJpeg))
        {
            request.FailUnsupported(ImageFormat.Tiff, "Separate planes are not supported for YCbCr and JPEG pages.");
        }

        Tiled = entries.ContainsKey(TiffTags.TileWidth);
        long segmentWidth = Tiled ? Get(reader, entries, TiffTags.TileWidth, 0) : Width;
        long segmentHeight = Tiled
            ? Get(reader, entries, TiffTags.TileLength, 0)
            : Math.Min(Get(reader, entries, TiffTags.RowsPerStrip, Height), Height);
        if (segmentWidth < 1 || segmentHeight < 1 || segmentWidth > request.Limits.MaxDimension
            || (Tiled && (segmentHeight > request.Limits.MaxDimension || segmentWidth * segmentHeight > request.Limits.MaxPixels)))
        {
            request.Fail(ImageFormat.Tiff, "The strips or tiles of the page have a size outside the limits.");
        }

        SegmentWidth = (int)segmentWidth;
        SegmentHeight = (int)segmentHeight;
        if (!entries.TryGetValue(Tiled ? TiffTags.TileOffsets : TiffTags.StripOffsets, out TiffField offsets))
        {
            request.Fail(ImageFormat.Tiff, "The page has no strips or tiles.");
        }

        Offsets = offsets;
        Counts = entries.TryGetValue(Tiled ? TiffTags.TileByteCounts : TiffTags.StripByteCounts, out TiffField counts) ? counts : null;
    }
}
