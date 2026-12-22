// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Rendering.Images;

/// <summary>Encodes pictures anew when they are inserted, with the decoders and encoders of <c>PowerSharp.Imaging</c> (FR-IMG-383, spec 14 section 6.4.9).</summary>
internal sealed class CompatibilityTranscoder : IImageTranscoder
{
    private const int JpegQuality = 92;

    public ReadOnlyMemory<byte>? Transcode(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        using RasterImage? image = TryDecode(data, cancellationToken);
        if (image is null)
        {
            return null;
        }

        using RasterImage upright = ImageGeometry.Orient(image, image.Metadata.Orientation);
        bool png = upright.PixelFormat is not (PixelFormat.Rgb24 or PixelFormat.Gray8) || IsLosslessWebP(data.Span);
        return Encode(upright, png ? new PngEncoderOptions() : new JpegEncoderOptions(JpegQuality), cancellationToken);
    }

    public ReadOnlyMemory<byte>? Reorient(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        EncoderOptions? options = ImageSniffer.DetectFormat(data.Span) switch
        {
            ImageFormat.Jpeg => new JpegEncoderOptions(JpegQuality),
            ImageFormat.Png => new PngEncoderOptions(),
            ImageFormat.Tiff => new TiffEncoderOptions(TiffCompression.Deflate),
            _ => null,
        };
        if (options is null)
        {
            return null;
        }

        using RasterImage? image = TryDecode(data, cancellationToken);
        if (image is null)
        {
            return null;
        }

        using RasterImage upright = ImageGeometry.Orient(image, image.Metadata.Orientation);
        return Encode(upright, options, cancellationToken);
    }

    // The decoder leaves the orientation to the caller, which applies it once.
    private static RasterImage? TryDecode(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        try
        {
            var options = new DecodeOptions { Color = ColorConversion.KeepProfile };
            return RasterImage.Decode(data.Span, options, cancellationToken);
        }
        catch (PowerSharpException)
        {
            return null;
        }
    }

    private static byte[] Encode(RasterImage image, EncoderOptions options, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        image.Encode(output, options, cancellationToken);
        return output.ToArray();
    }

    // A lossless WebP file holds a VP8L chunk, alone or inside the first frame of an animation (RFC 9649, section 2).
    private static bool IsLosslessWebP(ReadOnlySpan<byte> data)
    {
        if (ImageSniffer.DetectFormat(data) != ImageFormat.WebP)
        {
            return false;
        }

        int position = 12;
        while (position + 8 <= data.Length)
        {
            ReadOnlySpan<byte> type = data.Slice(position, 4);
            uint size = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data[(position + 4)..]);
            if (type.SequenceEqual("VP8L"u8))
            {
                return true;
            }

            if (type.SequenceEqual("VP8 "u8))
            {
                return false;
            }

            // The frame header of an animation frame has sixteen bytes, and chunks follow it.
            long next = type.SequenceEqual("ANMF"u8) ? position + 8L + 16 : position + 8L + size + (size & 1);
            if (next > data.Length)
            {
                break;
            }

            position = (int)next;
        }

        return false;
    }
}
