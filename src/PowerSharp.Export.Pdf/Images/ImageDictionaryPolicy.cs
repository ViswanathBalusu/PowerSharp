// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Images;

/// <summary>The rules of image dictionaries: color keys, interpolation and what PDF/A allows (spec 27 FR-PDF-151 to FR-PDF-153).</summary>
internal static class ImageDictionaryPolicy
{
    private const int HeaderBytes = 64 * 1024;

    /// <summary>Gets the ranges of the <c>/Mask</c> array of a color key.</summary>
    /// <param name="key">The color and its tolerance.</param>
    /// <param name="components">1 for a gray image, 3 for an RGB image.</param>
    /// <returns>Minimum and maximum per component, or <see langword="null"/> when a gray image cannot have the color.</returns>
    public static int[]? ColorKey(ColorKeyMask key, int components)
    {
        Span<int> channels = [Level(key.Color.R), Level(key.Color.G), Level(key.Color.B)];
        if (components == 1)
        {
            // A gray value matches when it is within the tolerance of all three channels.
            int low = Math.Max(0, Math.Max(channels[0], Math.Max(channels[1], channels[2])) - key.Tolerance);
            int high = Math.Min(255, Math.Min(channels[0], Math.Min(channels[1], channels[2])) + key.Tolerance);
            return low <= high ? [low, high] : null;
        }

        int[] ranges = new int[6];
        for (int i = 0; i < 3; i++)
        {
            ranges[2 * i] = Math.Max(0, channels[i] - key.Tolerance);
            ranges[(2 * i) + 1] = Math.Min(255, channels[i] + key.Tolerance);
        }

        return ranges;

        static int Level(float value)
        {
            return (int)Math.Clamp(MathF.Round(value * 255f), 0f, 255f);
        }
    }

    /// <summary>Tells whether <c>/Interpolate true</c> is written.</summary>
    /// <param name="interpolation">How the picture is to be sampled.</param>
    /// <param name="pdfA">Whether the file is PDF/A, which forbids it.</param>
    /// <returns>Whether to write it.</returns>
    public static bool Interpolate(ImageInterpolation interpolation, bool pdfA)
    {
        return !pdfA && interpolation != ImageInterpolation.Nearest;
    }

    /// <summary>Tells whether a PDF/A file needs a larger image instead of interpolation: an enlargement of more than four times.</summary>
    /// <param name="interpolation">How the picture is to be sampled.</param>
    /// <param name="pdfA">Whether the file is PDF/A.</param>
    /// <param name="source">The pixels of the source.</param>
    /// <param name="needed">The pixels that the largest use needs.</param>
    /// <returns>Whether to resample.</returns>
    public static bool NeedsPreResample(ImageInterpolation interpolation, bool pdfA, Size2I source, (double Width, double Height) needed)
    {
        return pdfA && interpolation != ImageInterpolation.Nearest && (needed.Width > 4.0 * source.Width || needed.Height > 4.0 * source.Height);
    }

    /// <summary>Gets the filter of the resampler for an interpolation.</summary>
    /// <param name="interpolation">The interpolation.</param>
    /// <returns>The filter.</returns>
    public static ResampleFilter Filter(ImageInterpolation interpolation)
    {
        return interpolation switch
        {
            ImageInterpolation.Bilinear => ResampleFilter.Triangle,
            _ => ResampleFilter.Lanczos3,
        };
    }

    /// <summary>
    /// Tells whether a picture can have transparent pixels, from the header of its file, so that a page knows about its transparency before
    /// the image is encoded at the end of the document (FR-PDF-098). The answer errs towards <see langword="true"/>.
    /// </summary>
    /// <param name="image">The picture.</param>
    /// <param name="file">The file of the picture, or <see langword="null"/> when it cannot be read.</param>
    /// <returns><see langword="false"/> only when no pixel can be transparent.</returns>
    public static bool MayHaveAlpha(ImageResource image, IBlobSource? file)
    {
        RectangleF crop = image.Crop;
        if (file is null || !image.Effects.IsEmpty || crop.Left < 0f || crop.Top < 0f || crop.Right > 1f || crop.Bottom > 1f)
        {
            return true;
        }

        if (image.Format == ImageFormat.Jpeg)
        {
            return false;
        }

        if (image.Format != ImageFormat.Png)
        {
            return true;
        }

        byte[] header = new byte[(int)Math.Min(file.Length, HeaderBytes)];
        using (Stream stream = file.OpenRead())
        {
            stream.ReadExactly(header);
        }

        // Signature, then chunks of length, type, data and checksum; IHDR is first and has the color type at its tenth byte.
        if (header.Length < 33 || header[25] is 4 or 6)
        {
            return true;
        }

        long position = 8;
        while (position + 8 <= header.Length)
        {
            ReadOnlySpan<byte> chunk = header.AsSpan((int)position);
            ReadOnlySpan<byte> type = chunk.Slice(4, 4);
            if (type.SequenceEqual("IDAT"u8))
            {
                return false;
            }

            if (type.SequenceEqual("tRNS"u8))
            {
                return true;
            }

            position += 12L + BinaryPrimitives.ReadUInt32BigEndian(chunk);
        }

        return true;
    }
}
