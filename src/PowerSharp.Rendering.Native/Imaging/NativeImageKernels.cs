// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;

namespace PowerSharp.Rendering.Native.Imaging;

/// <summary>
/// The image functions of the core for premultiplied RGBA pixels (spec 26 FR-NAT-070). Their results are those of the managed
/// <see cref="Resampler"/> and blur, so a caller that gets <see langword="false"/> uses these.
/// </summary>
/// <param name="api">The functions of the library.</param>
/// <param name="contexts">The contexts that the calls use.</param>
internal sealed class NativeImageKernels(INativeKernelApi api, ContextPool contexts)
{
    private const int BytesPerPixel = 4;

    // PS_FORMAT_RGBA8_PREMUL.
    private const uint Format = 1;

    /// <summary>Resamples an image into another that does not share its memory.</summary>
    /// <param name="source">The pixels of the source.</param>
    /// <param name="sourceLayout">The size of the source.</param>
    /// <param name="target">The pixels that are written. The bytes between its rows stay.</param>
    /// <param name="targetLayout">The size of the target.</param>
    /// <param name="filter">The filter.</param>
    /// <returns>Whether the target was written; otherwise it is unchanged.</returns>
    /// <exception cref="ArgumentException">A size does not fit its pixels.</exception>
    // SAFETY: Check compared both layouts with the lengths of the spans, which stay pinned for the call.
    internal unsafe bool TryResample(ReadOnlySpan<byte> source, PixelLayout sourceLayout, Span<byte> target, PixelLayout targetLayout, ResampleFilter filter)
    {
        Check(source.Length, sourceLayout, nameof(sourceLayout));
        Check(target.Length, targetLayout, nameof(targetLayout));
        fixed (byte* read = source, written = target)
        {
            var from = new PsImageDesc { Pixels = read, Width = (uint)sourceLayout.Width, Height = (uint)sourceLayout.Height, Stride = (nuint)sourceLayout.Stride, Format = Format };
            PsSurfaceDesc to = Describe(written, targetLayout);
            NativeContext? context = Rent();
            if (context is null)
            {
                return false;
            }

            try
            {
                return api.Resample(context.Handle, from, to, unchecked((uint)filter)) == PsStatus.Ok;
            }
            finally
            {
                contexts.Return(context);
            }
        }
    }

    /// <summary>Blurs an image in place.</summary>
    /// <param name="image">The pixels. The bytes between the rows stay.</param>
    /// <param name="layout">The size of the image.</param>
    /// <param name="sigmaX">The standard deviation along the rows in pixels; 0 leaves this axis as it is.</param>
    /// <param name="sigmaY">The standard deviation along the columns in pixels.</param>
    /// <returns>Whether the image was blurred; otherwise it is unchanged.</returns>
    /// <exception cref="ArgumentException">The size does not fit the pixels.</exception>
    // SAFETY: Check compared the layout with the length of the span, which stays pinned for the call.
    internal unsafe bool TryBlur(Span<byte> image, PixelLayout layout, float sigmaX, float sigmaY)
    {
        Check(image.Length, layout, nameof(layout));
        fixed (byte* pixels = image)
        {
            PsSurfaceDesc desc = Describe(pixels, layout);
            NativeContext? context = Rent();
            if (context is null)
            {
                return false;
            }

            try
            {
                return api.Blur(context.Handle, desc, sigmaX, sigmaY) == PsStatus.Ok;
            }
            finally
            {
                contexts.Return(context);
            }
        }
    }

    // The effect-radius limit is one of pages, so any value will do for a context of these calls.
    private NativeContext? Rent()
    {
        return contexts.Rent(0f, out NativeContext? context) == PsStatus.Ok ? context : null;
    }

    // SAFETY: the pointer is stored, not read.
    private static unsafe PsSurfaceDesc Describe(byte* pixels, PixelLayout layout)
    {
        return new PsSurfaceDesc { Pixels = pixels, Width = (uint)layout.Width, Height = (uint)layout.Height, Stride = (nuint)layout.Stride, Format = Format };
    }

    private static void Check(int length, PixelLayout layout, string parameter)
    {
        if (layout.Width <= 0 || layout.Height <= 0 || layout.Stride < (long)layout.Width * BytesPerPixel)
        {
            throw new ArgumentException("The size is not positive, or the stride is less than a row.", parameter);
        }

        // The last row needs no padding.
        if (((long)layout.Stride * (layout.Height - 1)) + ((long)layout.Width * BytesPerPixel) > length)
        {
            throw new ArgumentException("The rows need more bytes than there are.", parameter);
        }
    }
}

/// <summary>The size of an image with four bytes a pixel.</summary>
/// <param name="Width">The pixels of a row.</param>
/// <param name="Height">The rows.</param>
/// <param name="Stride">The bytes from one row to the next.</param>
internal readonly record struct PixelLayout(int Width, int Height, int Stride);
