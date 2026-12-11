// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Processing;

/// <summary>
/// Lossless pixel operations that move pixels without changing them (spec 14 section 6.11, FR-IMG-583): <see cref="Crop"/>,
/// <see cref="Orient"/> for the eight Exif orientations, the right-angle rotations and the two flips. Every operation works on
/// every <see cref="PixelFormat"/>, indexed formats included, copies whole pixels bit for bit, and allocates only the image that it
/// returns; the source is not changed.
/// </summary>
/// <remarks>
/// <para>
/// Each result has the colour profile of the source and the metadata of the source. An operation that turns the grid by a quarter turn
/// or transposes it (<see cref="Rotate90"/>, <see cref="Rotate270"/> and the orientations 5 to 8) swaps <see cref="RasterImage.DpiX"/>
/// and <see cref="RasterImage.DpiY"/>, because the pixels' horizontal direction becomes vertical.
/// </para>
/// <para>
/// The orientation that the metadata states describes how the stored pixels are to be displayed, so every operation that moves pixels
/// (<see cref="Orient"/> with an orientation other than 1, and the rotations and flips) sets it to <see cref="ExifOrientation.Normal"/>
/// when the source stated one, so that applying the result's own orientation again does nothing. <see cref="Crop"/> keeps the
/// orientation, because it does not change which way the stored pixels face.
/// </para>
/// </remarks>
public static class ImageGeometry
{
    /// <summary>Copies a rectangle of pixels into a new image.</summary>
    /// <param name="source">The image to crop; it is not changed.</param>
    /// <param name="rect">The rectangle in pixels, inside the image; at least one pixel wide and high.</param>
    /// <returns>A new image of <paramref name="rect"/>'s size that the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="rect"/> is empty or has a negative size, or reaches outside the image. Padding for a rectangle that exceeds the
    /// image is the business of the caller (spec 14 section 6.13.1 step 3), not of this lossless copy.
    /// </exception>
    public static RasterImage Crop(RasterImage source, PixelRect rect)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);
        if (rect.X < 0
            || rect.Y < 0
            || rect.Width < 1
            || rect.Height < 1
            || (long)rect.X + rect.Width > source.Width
            || (long)rect.Y + rect.Height > source.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(rect), rect, "The crop rectangle is empty or lies outside the image.");
        }

        var result = RasterImage.Create(rect.Width, rect.Height, source.PixelFormat);
        try
        {
            CopyRectangle(source, rect, result);
            Carry(source, result, swapAxes: false, source.Metadata);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Applies an orientation: moves the pixels so that an image stored with <paramref name="orientation"/> becomes upright. The
    /// result of the eight values is the one that the Exif and TIFF <c>Orientation</c> tag defines (CIPA DC-008): 2 mirrors left to
    /// right, 3 turns by 180 degrees, 4 mirrors top to bottom, 5 mirrors about the main diagonal, 6 turns 90 degrees clockwise, 7
    /// mirrors about the anti-diagonal and 8 turns 90 degrees anticlockwise.
    /// </summary>
    /// <param name="source">The image in its stored orientation; it is not changed.</param>
    /// <param name="orientation">The orientation to undo. <see cref="ExifOrientation.Unspecified"/> and <see cref="ExifOrientation.Normal"/> copy the image.</param>
    /// <returns>A new image that the caller disposes. For the orientations 5 to 8 its width is the height of the source and its height the width.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="orientation"/> is not a defined value.</exception>
    public static RasterImage Orient(RasterImage source, ExifOrientation orientation)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);
        if (!Enum.IsDefined(orientation))
        {
            throw new ArgumentOutOfRangeException(nameof(orientation), orientation, "The orientation is not defined.");
        }

        int code = orientation == ExifOrientation.Unspecified ? (int)ExifOrientation.Normal : (int)orientation;
        bool swapAxes = code >= (int)ExifOrientation.Transpose;
        var result = RasterImage.Create(
            swapAxes ? source.Height : source.Width,
            swapAxes ? source.Width : source.Height,
            source.PixelFormat);
        try
        {
            Remap(source, result, code);
            Carry(source, result, swapAxes, code == (int)ExifOrientation.Normal ? source.Metadata : WithNormalOrientation(source.Metadata));
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>Rotates an image by 90 degrees clockwise; the result is as wide as the source is high.</summary>
    /// <param name="source">The image to rotate; it is not changed.</param>
    /// <returns>A new image that the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    public static RasterImage Rotate90(RasterImage source)
    {
        return Orient(source, ExifOrientation.Rotate90);
    }

    /// <summary>Rotates an image by 180 degrees.</summary>
    /// <param name="source">The image to rotate; it is not changed.</param>
    /// <returns>A new image that the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    public static RasterImage Rotate180(RasterImage source)
    {
        return Orient(source, ExifOrientation.Rotate180);
    }

    /// <summary>Rotates an image by 270 degrees clockwise (90 degrees anticlockwise); the result is as wide as the source is high.</summary>
    /// <param name="source">The image to rotate; it is not changed.</param>
    /// <returns>A new image that the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    public static RasterImage Rotate270(RasterImage source)
    {
        return Orient(source, ExifOrientation.Rotate270);
    }

    /// <summary>Mirrors an image left to right.</summary>
    /// <param name="source">The image to flip; it is not changed.</param>
    /// <returns>A new image that the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    public static RasterImage FlipHorizontal(RasterImage source)
    {
        return Orient(source, ExifOrientation.FlipHorizontal);
    }

    /// <summary>Mirrors an image top to bottom.</summary>
    /// <param name="source">The image to flip; it is not changed.</param>
    /// <returns>A new image that the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    public static RasterImage FlipVertical(RasterImage source)
    {
        return Orient(source, ExifOrientation.FlipVertical);
    }

    private static ImageMetadata WithNormalOrientation(ImageMetadata metadata)
    {
        if (metadata.Orientation == ExifOrientation.Unspecified)
        {
            return metadata;
        }

        return new ImageMetadata
        {
            Orientation = ExifOrientation.Normal,
            IccProfile = metadata.IccProfile,
            TextEntries = metadata.TextEntries,
            FrameDelays = metadata.FrameDelays,
            LoopCount = metadata.LoopCount,
        };
    }

    private static void Carry(RasterImage source, RasterImage result, bool swapAxes, ImageMetadata metadata)
    {
        if (swapAxes)
        {
            result.SetDpi(source.DpiY, source.DpiX);
        }
        else
        {
            result.SetDpi(source.DpiX, source.DpiY);
        }

        result.SetProfile(source.Profile);
        result.SetMetadata(metadata);
    }

    private static void CopyRectangle(RasterImage source, PixelRect rect, RasterImage result)
    {
        int bits = source.PixelFormat.GetBitsPerPixel();
        if (bits >= 8)
        {
            int bytesPerPixel = bits / 8;
            int offset = rect.X * bytesPerPixel;
            int length = rect.Width * bytesPerPixel;
            for (int y = 0; y < rect.Height; y++)
            {
                source.GetRowSpan(rect.Y + y).Slice(offset, length).CopyTo(result.GetRowSpan(y));
            }

            return;
        }

        long bitOffset = (long)rect.X * bits;
        if ((bitOffset & 7) == 0)
        {
            // The first pixel starts a byte: copy whole bytes and clear the bits after the last pixel, which belong to pixels outside the rectangle.
            int byteOffset = (int)(bitOffset >> 3);
            int usedBitsInLastByte = (rect.Width * bits) & 7;
            for (int y = 0; y < rect.Height; y++)
            {
                Span<byte> destination = result.GetRowSpan(y);
                source.GetRowSpan(rect.Y + y).Slice(byteOffset, destination.Length).CopyTo(destination);
                if (usedBitsInLastByte != 0)
                {
                    destination[^1] &= (byte)(0xFF << (8 - usedBitsInLastByte));
                }
            }

            return;
        }

        int mask = (1 << bits) - 1;
        for (int y = 0; y < rect.Height; y++)
        {
            ReadOnlySpan<byte> sourceRow = source.GetRowSpan(rect.Y + y);
            Span<byte> destinationRow = result.GetRowSpan(y);
            for (int x = 0; x < rect.Width; x++)
            {
                int sourceBit = (rect.X + x) * bits;
                int value = (sourceRow[sourceBit >> 3] >> (8 - bits - (sourceBit & 7))) & mask;
                int destinationBit = x * bits;
                destinationRow[destinationBit >> 3] |= (byte)(value << (8 - bits - (destinationBit & 7)));
            }
        }
    }

    /// <summary>
    /// Fills <paramref name="result"/> so that its pixel (<c>xo</c>, <c>yo</c>) is the pixel of <paramref name="source"/> at
    /// <c>xs = a·xo + b·yo + c</c>, <c>ys = d·xo + e·yo + f</c>, with the coefficients of the orientation <paramref name="code"/> (1 to 8).
    /// </summary>
    private static void Remap(RasterImage source, RasterImage result, int code)
    {
        int sourceWidth = source.Width;
        int sourceHeight = source.Height;
        Affine xs;
        Affine ys;
        switch (code)
        {
            case 1:
                xs = new Affine(1, 0, 0);
                ys = new Affine(0, 1, 0);
                break;
            case 2:
                xs = new Affine(-1, 0, sourceWidth - 1);
                ys = new Affine(0, 1, 0);
                break;
            case 3:
                xs = new Affine(-1, 0, sourceWidth - 1);
                ys = new Affine(0, -1, sourceHeight - 1);
                break;
            case 4:
                xs = new Affine(1, 0, 0);
                ys = new Affine(0, -1, sourceHeight - 1);
                break;
            case 5:
                xs = new Affine(0, 1, 0);
                ys = new Affine(1, 0, 0);
                break;
            case 6:
                xs = new Affine(0, 1, 0);
                ys = new Affine(-1, 0, sourceHeight - 1);
                break;
            case 7:
                xs = new Affine(0, -1, sourceWidth - 1);
                ys = new Affine(-1, 0, sourceHeight - 1);
                break;
            default:
                xs = new Affine(0, -1, sourceWidth - 1);
                ys = new Affine(1, 0, 0);
                break;
        }

        ReadOnlySpan<byte> sourceBuffer = source.GetBufferSpan();
        Span<byte> resultBuffer = result.GetBufferSpan();
        int bits = source.PixelFormat.GetBitsPerPixel();
        if (bits < 8)
        {
            RemapBits(sourceBuffer, source.Stride, resultBuffer, result.Stride, result.Width, result.Height, bits, xs, ys);
            return;
        }

        int bytesPerPixel = bits / 8;
        long step = ((long)ys.PerX * source.Stride) + ((long)xs.PerX * bytesPerPixel);
        for (int yo = 0; yo < result.Height; yo++)
        {
            long start = (((long)ys.PerY * yo) + ys.Offset) * source.Stride
                + ((((long)xs.PerY * yo) + xs.Offset) * bytesPerPixel);
            Span<byte> destination = resultBuffer.Slice(yo * result.Stride, result.Width * bytesPerPixel);
            if (step == bytesPerPixel)
            {
                sourceBuffer.Slice((int)start, destination.Length).CopyTo(destination);
                continue;
            }

            RemapRow(sourceBuffer, start, step, destination, bytesPerPixel);
        }
    }

    private static void RemapRow(ReadOnlySpan<byte> source, long start, long step, Span<byte> destination, int bytesPerPixel)
    {
        int count = destination.Length / bytesPerPixel;
        long offset = start;
        switch (bytesPerPixel)
        {
            case 1:
                for (int i = 0; i < count; i++)
                {
                    destination[i] = source[(int)offset];
                    offset += step;
                }

                break;
            case 2:
                for (int i = 0; i < count; i++)
                {
                    MemoryMarshal.Write(destination.Slice(2 * i), MemoryMarshal.Read<ushort>(source.Slice((int)offset)));
                    offset += step;
                }

                break;
            case 4:
                for (int i = 0; i < count; i++)
                {
                    MemoryMarshal.Write(destination.Slice(4 * i), MemoryMarshal.Read<uint>(source.Slice((int)offset)));
                    offset += step;
                }

                break;
            case 8:
                for (int i = 0; i < count; i++)
                {
                    MemoryMarshal.Write(destination.Slice(8 * i), MemoryMarshal.Read<ulong>(source.Slice((int)offset)));
                    offset += step;
                }

                break;
            default:
                for (int i = 0; i < count; i++)
                {
                    source.Slice((int)offset, bytesPerPixel).CopyTo(destination.Slice(i * bytesPerPixel, bytesPerPixel));
                    offset += step;
                }

                break;
        }
    }

    private static void RemapBits(
        ReadOnlySpan<byte> source,
        int sourceStride,
        Span<byte> destination,
        int destinationStride,
        int width,
        int height,
        int bits,
        Affine xs,
        Affine ys)
    {
        int mask = (1 << bits) - 1;
        for (int yo = 0; yo < height; yo++)
        {
            int rowStart = yo * destinationStride;
            for (int xo = 0; xo < width; xo++)
            {
                int xSource = (xs.PerX * xo) + (xs.PerY * yo) + xs.Offset;
                int ySource = (ys.PerX * xo) + (ys.PerY * yo) + ys.Offset;
                int sourceBit = xSource * bits;
                int value = (source[(ySource * sourceStride) + (sourceBit >> 3)] >> (8 - bits - (sourceBit & 7))) & mask;
                int destinationBit = xo * bits;
                destination[rowStart + (destinationBit >> 3)] |= (byte)(value << (8 - bits - (destinationBit & 7)));
            }
        }
    }

    /// <summary>One source coordinate as a function of the destination column and row: <c>PerX·xo + PerY·yo + Offset</c>.</summary>
    private readonly record struct Affine(int PerX, int PerY, int Offset);
}
