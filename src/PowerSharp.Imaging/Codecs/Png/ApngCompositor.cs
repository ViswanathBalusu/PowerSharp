// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>
/// The canvas operations of APNG (spec 14 section 6.4.5, FR-IMG-223): clearing and restoring the region of a frame, and drawing a frame
/// onto the canvas with <see cref="ApngBlend.Source"/> or <see cref="ApngBlend.Over"/>. The canvas and the frames are straight-alpha
/// <see cref="PixelFormat.Rgba32"/> or <see cref="PixelFormat.Rgba64"/> images.
/// </summary>
/// <remarks>
/// Source-over with straight alpha, for source alpha a<sub>s</sub> and canvas alpha a<sub>d</sub> at the maximum sample value M:
/// a<sub>o</sub> = a<sub>s</sub> + a<sub>d</sub> (M − a<sub>s</sub>) ÷ M and c<sub>o</sub> = (c<sub>s</sub> a<sub>s</sub> M + c<sub>d</sub>
/// a<sub>d</sub> (M − a<sub>s</sub>)) ÷ (a<sub>o</sub> M), both rounded to the nearest integer; a source that is opaque replaces the canvas
/// pixel and one that is transparent leaves it. The arithmetic is integer, so the result is the same on every platform.
/// </remarks>
internal static class ApngCompositor
{
    /// <summary>Clears the region of a frame to transparent (dispose_op 1).</summary>
    /// <param name="canvas">The canvas.</param>
    /// <param name="frame">The frame whose region is cleared.</param>
    internal static void Clear(RasterImage canvas, ApngFrame frame)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(frame);
        int bytes = canvas.PixelFormat.GetBytesPerPixel();
        for (int row = 0; row < frame.Height; row++)
        {
            canvas.GetRowSpan(frame.Y + row).Slice(frame.X * bytes, frame.Width * bytes).Clear();
        }
    }

    /// <summary>Draws a frame onto the canvas at its position.</summary>
    /// <param name="canvas">The canvas.</param>
    /// <param name="image">The decoded frame, of the size of <paramref name="frame"/> and the pixel format of the canvas.</param>
    /// <param name="frame">The frame, which gives the position and the blend operation.</param>
    internal static void Draw(RasterImage canvas, RasterImage image, ApngFrame frame)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(frame);
        int bytes = canvas.PixelFormat.GetBytesPerPixel();
        bool wide = canvas.PixelFormat == PixelFormat.Rgba64;
        for (int row = 0; row < frame.Height; row++)
        {
            ReadOnlySpan<byte> source = image.GetRowSpan(row)[..(frame.Width * bytes)];
            Span<byte> target = canvas.GetRowSpan(frame.Y + row).Slice(frame.X * bytes, frame.Width * bytes);
            if (frame.Blend == ApngBlend.Source)
            {
                source.CopyTo(target);
            }
            else if (wide)
            {
                BlendOver16(source, target);
            }
            else
            {
                BlendOver8(source, target);
            }
        }
    }

    private static void BlendOver8(ReadOnlySpan<byte> source, Span<byte> target)
    {
        for (int index = 0; index < source.Length; index += 4)
        {
            int alpha = source[index + 3];
            if (alpha == 0)
            {
                continue;
            }

            int below = target[index + 3];
            if (alpha == 255 || below == 0)
            {
                source.Slice(index, 4).CopyTo(target[index..]);
                continue;
            }

            long scaledAlpha = ((long)alpha * 255) + ((long)below * (255 - alpha));
            for (int channel = 0; channel < 3; channel++)
            {
                long mixed = ((long)source[index + channel] * alpha * 255) + ((long)target[index + channel] * below * (255 - alpha));
                target[index + channel] = (byte)((mixed + (scaledAlpha / 2)) / scaledAlpha);
            }

            target[index + 3] = (byte)((scaledAlpha + 127) / 255);
        }
    }

    private static void BlendOver16(ReadOnlySpan<byte> source, Span<byte> target)
    {
        for (int index = 0; index < source.Length; index += 8)
        {
            long alpha = BinaryPrimitives.ReadUInt16LittleEndian(source[(index + 6)..]);
            if (alpha == 0)
            {
                continue;
            }

            long below = BinaryPrimitives.ReadUInt16LittleEndian(target[(index + 6)..]);
            if (alpha == 65535 || below == 0)
            {
                source.Slice(index, 8).CopyTo(target[index..]);
                continue;
            }

            long scaledAlpha = (alpha * 65535) + (below * (65535 - alpha));
            for (int channel = 0; channel < 3; channel++)
            {
                int at = index + (channel * 2);
                long mixed = ((long)BinaryPrimitives.ReadUInt16LittleEndian(source[at..]) * alpha * 65535)
                    + ((long)BinaryPrimitives.ReadUInt16LittleEndian(target[at..]) * below * (65535 - alpha));
                BinaryPrimitives.WriteUInt16LittleEndian(target[at..], (ushort)((mixed + (scaledAlpha / 2)) / scaledAlpha));
            }

            BinaryPrimitives.WriteUInt16LittleEndian(target[(index + 6)..], (ushort)((scaledAlpha + 32767) / 65535));
        }
    }
}

/// <summary>
/// A copy of the region of a frame on the canvas, taken before the frame is drawn, for the dispose operation "previous" (dispose_op 2).
/// The bytes come from the array pool and go back on <see cref="Dispose"/>.
/// </summary>
internal sealed class ApngRegionSnapshot : IDisposable
{
    private readonly ApngFrame _frame;
    private readonly int _bytesPerPixel;
    private byte[]? _bytes;

    /// <summary>Copies the region.</summary>
    /// <param name="canvas">The canvas.</param>
    /// <param name="frame">The frame whose region is copied.</param>
    internal ApngRegionSnapshot(RasterImage canvas, ApngFrame frame)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        _bytesPerPixel = canvas.PixelFormat.GetBytesPerPixel();
        int rowBytes = frame.Width * _bytesPerPixel;
        _bytes = ArrayPool<byte>.Shared.Rent(checked(rowBytes * frame.Height));
        for (int row = 0; row < frame.Height; row++)
        {
            canvas.GetRowSpan(frame.Y + row).Slice(frame.X * _bytesPerPixel, rowBytes).CopyTo(_bytes.AsSpan(row * rowBytes));
        }
    }

    /// <summary>Writes the copy back to the canvas.</summary>
    /// <param name="canvas">The canvas the snapshot was taken from.</param>
    /// <exception cref="ObjectDisposedException">The snapshot was disposed.</exception>
    internal void Restore(RasterImage canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        byte[] bytes = _bytes ?? throw new ObjectDisposedException(nameof(ApngRegionSnapshot));
        int rowBytes = _frame.Width * _bytesPerPixel;
        for (int row = 0; row < _frame.Height; row++)
        {
            bytes.AsSpan(row * rowBytes, rowBytes).CopyTo(canvas.GetRowSpan(_frame.Y + row).Slice(_frame.X * _bytesPerPixel, rowBytes));
        }
    }

    /// <summary>Returns the bytes to the pool.</summary>
    public void Dispose()
    {
        if (_bytes is { } bytes)
        {
            _bytes = null;
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }
}
