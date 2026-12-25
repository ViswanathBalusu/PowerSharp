// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The three-box approximation of a Gaussian blur from the W3C Filter Effects Module Level 1 (<c>feGaussianBlur</c>), which
/// <see cref="GaussianBlur"/> uses above σ = <see cref="GaussianBlur.BoxApproximationThreshold"/> device pixels (spec 25 FR-RAS-231,
/// open question 8, T25.05.06).
/// </summary>
/// <remarks>
/// <para>
/// <b>Boxes.</b> d = ⌊σ × 3 √(2π) ÷ 4 + 0.5⌋, computed in <see cref="double"/> with the constant <see cref="BoxSizeFactor"/>. When d is odd,
/// three box blurs of size d centred on the output pixel; when d is even, a box of size d centred on the boundary between the output
/// pixel and the one to its left (it reaches d ÷ 2 pixels left and d ÷ 2 − 1 right), a box of size d centred on the boundary with the
/// one to its right (d ÷ 2 − 1 left, d ÷ 2 right), and a box of size d + 1 centred on the output pixel (<see cref="Boxes"/>).
/// </para>
/// <para>
/// <b>Passes.</b> The three boxes run horizontally on each row and then vertically on each column, separably, on 16-bit premultiplied
/// samples (v × 257 for an 8-bit value v): each box gives (Σ + ⌊size ÷ 2⌋) ÷ size in integers, the mean rounded half up, with 64-bit
/// running sums. The horizontal result is kept in a <see cref="Surface16"/>; the vertical result is narrowed to 8 bits with
/// <see cref="Surface16.Narrow"/>. Pixels outside the source are transparent; a line is processed over the source and the output
/// extended by the total reach of the three boxes, so every output pixel sees every source pixel it reaches, also when the output is a
/// part of the blurred area. The arithmetic is integer only, so the bytes are the same on every platform.
/// </para>
/// </remarks>
internal static class BoxBlurApproximation
{
    /// <summary>3 √(2π) ÷ 4, the factor from σ to the box size of the Filter Effects specification.</summary>
    internal const double BoxSizeFactor = 1.8799712059732503;

    /// <summary>Gives the box size d = ⌊σ × 3 √(2π) ÷ 4 + 0.5⌋, at least 1.</summary>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <returns>The size of the boxes.</returns>
    internal static int BoxSize(double sigma)
    {
        double clamped = Math.Min(Math.Max(sigma, 0.0), EffectRadius.MaxDeviceRadius);
        return Math.Max(1, (int)Math.Floor((clamped * BoxSizeFactor) + 0.5));
    }

    /// <summary>Gives the three boxes of a size: how many pixels each reaches to the left and to the right of the output pixel.</summary>
    /// <param name="size">The box size d.</param>
    /// <returns>The reaches of the first, second and third box.</returns>
    internal static (int Left, int Right)[] Boxes(int size)
    {
        if ((size & 1) == 1)
        {
            int half = (size - 1) / 2;
            return [(half, half), (half, half), (half, half)];
        }

        int h = size / 2;
        return [(h, h - 1), (h - 1, h), (h, h)];
    }

    /// <summary>Blurs a surface with the three boxes of σ, whatever σ is.</summary>
    /// <param name="context">The context of the render: pool, buffers and cancellation.</param>
    /// <param name="source">The premultiplied pixels to blur.</param>
    /// <param name="sourceBounds">The rectangle that <paramref name="source"/> covers; its size is that of the surface.</param>
    /// <param name="destination">The surface that receives the result; it may be <paramref name="source"/> when the rectangles are equal.</param>
    /// <param name="destinationBounds">The rectangle, in the space of <paramref name="sourceBounds"/>, that <paramref name="destination"/> covers.</param>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Blur(RenderContext context, Surface source, LayerRect sourceBounds, Surface destination, LayerRect destinationBounds, double sigma)
    {
        ArgumentNullException.ThrowIfNull(context);
        GaussianBlur.CheckSurfaces(source, sourceBounds, destination, destinationBounds);
        (int Left, int Right)[] boxes = Boxes(BoxSize(sigma));
        int reach = 0;
        foreach ((int left, int right) in boxes)
        {
            reach += Math.Max(left, right);
        }

        int sourceWidth = source.Width;
        int sourceHeight = source.Height;
        int width = destination.Width;
        int height = destination.Height;
        int dx = checked(destinationBounds.Left - sourceBounds.Left);
        int dy = checked(destinationBounds.Top - sourceBounds.Top);

        // The part of a line that is processed: the source and the output, each extended by the reach, intersected.
        (int startX, int lengthX) = Domain(sourceWidth, dx, width, reach);
        (int startY, int lengthY) = Domain(sourceHeight, dy, height, reach);
        int longest = Math.Max(1, Math.Max(lengthX, lengthY));

        using Surface16 middle = context.Surfaces.Rent16(width, sourceHeight);
        using RentedBuffer<ushort> first = context.Budget.Buffers.Rent<ushort>(checked(longest * Surface16.SamplesPerPixel));
        using RentedBuffer<ushort> second = context.Budget.Buffers.Rent<ushort>(checked(longest * Surface16.SamplesPerPixel));

        // Horizontal: each source row, widened, through the three boxes, into the destination's columns of the 16-bit surface.
        if (lengthX > 0)
        {
            for (int y = 0; y < sourceHeight; y++)
            {
                GaussianBlur.CheckCancellation(context, y);
                if (y > 0 && source.GetRow(y).SequenceEqual(source.GetRow(y - 1)))
                {
                    middle.GetRow(y - 1).CopyTo(middle.GetRow(y));
                    continue;
                }

                Span<ushort> line = first.Span[..(lengthX * Surface16.SamplesPerPixel)];
                Span<ushort> spare = second.Span[..(lengthX * Surface16.SamplesPerPixel)];
                line.Clear();
                ReadOnlySpan<byte> from = source.GetRow(y);
                int copyFrom = Math.Max(0, startX);
                int copyTo = Math.Min(sourceWidth, startX + lengthX);
                for (int x = copyFrom; x < copyTo; x++)
                {
                    int p = x * Surface.BytesPerPixel;
                    int o = (x - startX) * Surface16.SamplesPerPixel;
                    line[o] = Surface16.Widen(from[p]);
                    line[o + 1] = Surface16.Widen(from[p + 1]);
                    line[o + 2] = Surface16.Widen(from[p + 2]);
                    line[o + 3] = Surface16.Widen(from[p + 3]);
                }

                ReadOnlySpan<ushort> result = RunBoxes(boxes, line, spare);
                Span<ushort> to = middle.GetRow(y);
                for (int x = 0; x < width; x++)
                {
                    int index = x + dx - startX;
                    if ((uint)index < (uint)lengthX)
                    {
                        result.Slice(index * Surface16.SamplesPerPixel, Surface16.SamplesPerPixel).CopyTo(to.Slice(x * Surface16.SamplesPerPixel));
                    }
                }
            }
        }

        // Vertical: each column of the 16-bit surface through the three boxes, narrowed into the destination.
        for (int x = 0; x < width; x++)
        {
            GaussianBlur.CheckCancellation(context, x);
            int copyFrom = Math.Max(0, startY);
            int copyTo = Math.Min(sourceHeight, startY + lengthY);
            if (x == 0 || !RepeatsColumn(middle, x, copyFrom, copyTo))
            {
                Span<ushort> line = first.Span[..(lengthY * Surface16.SamplesPerPixel)];
                Span<ushort> spare = second.Span[..(lengthY * Surface16.SamplesPerPixel)];
                line.Clear();
                for (int y = copyFrom; y < copyTo; y++)
                {
                    middle.GetRow(y).Slice(x * Surface16.SamplesPerPixel, Surface16.SamplesPerPixel).CopyTo(line.Slice((y - startY) * Surface16.SamplesPerPixel));
                }

                if (lengthY > 0)
                {
                    _ = RunBoxes(boxes, line, spare);
                }
            }

            // The result of the three boxes is in the second buffer; a repeated column finds it there.
            ReadOnlySpan<ushort> result = second.Span[..(lengthY * Surface16.SamplesPerPixel)];
            int pixel = x * Surface.BytesPerPixel;
            for (int y = 0; y < height; y++)
            {
                Span<byte> to = destination.GetRow(y).Slice(pixel, Surface.BytesPerPixel);
                int index = y + dy - startY;
                if ((uint)index < (uint)lengthY)
                {
                    int o = index * Surface16.SamplesPerPixel;
                    to[0] = Surface16.Narrow(result[o]);
                    to[1] = Surface16.Narrow(result[o + 1]);
                    to[2] = Surface16.Narrow(result[o + 2]);
                    to[3] = Surface16.Narrow(result[o + 3]);
                }
                else
                {
                    to.Clear();
                }
            }
        }
    }

    /// <summary>
    /// Blurs a 16-bit surface with the three boxes of σ, whatever σ is, without widening or narrowing (the 16-bit intermediates of
    /// T25.05.08). The boxes and the processed parts of the lines are those of <see cref="Blur"/>, so for a surface widened from 8 bits
    /// narrowing the result gives exactly the bytes of <see cref="Blur"/>.
    /// </summary>
    /// <param name="context">The context of the render: pool, buffers and cancellation.</param>
    /// <param name="source">The premultiplied 16-bit samples to blur.</param>
    /// <param name="sourceBounds">The rectangle that <paramref name="source"/> covers; its size is that of the surface.</param>
    /// <param name="destination">The surface that receives the result; it may be <paramref name="source"/> when the rectangles are equal.</param>
    /// <param name="destinationBounds">The rectangle, in the space of <paramref name="sourceBounds"/>, that <paramref name="destination"/> covers.</param>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <param name="outside">The value of every sample outside the source.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Blur16(RenderContext context, Surface16 source, LayerRect sourceBounds, Surface16 destination, LayerRect destinationBounds, double sigma, ushort outside = 0)
    {
        ArgumentNullException.ThrowIfNull(context);
        GaussianBlur.CheckSurfaces16(source, sourceBounds, destination, destinationBounds);
        (int Left, int Right)[] boxes = Boxes(BoxSize(sigma));
        int reach = 0;
        foreach ((int left, int right) in boxes)
        {
            reach += Math.Max(left, right);
        }

        int sourceWidth = source.Width;
        int sourceHeight = source.Height;
        int width = destination.Width;
        int height = destination.Height;
        int dx = checked(destinationBounds.Left - sourceBounds.Left);
        int dy = checked(destinationBounds.Top - sourceBounds.Top);
        (int startX, int lengthX) = Domain(sourceWidth, dx, width, reach, outside);
        (int startY, int lengthY) = Domain(sourceHeight, dy, height, reach, outside);
        int longest = Math.Max(1, Math.Max(lengthX, lengthY));

        using Surface16 middle = context.Surfaces.Rent16(width, sourceHeight);
        using RentedBuffer<ushort> first = context.Budget.Buffers.Rent<ushort>(checked(longest * Surface16.SamplesPerPixel));
        using RentedBuffer<ushort> second = context.Budget.Buffers.Rent<ushort>(checked(longest * Surface16.SamplesPerPixel));

        if (lengthX > 0)
        {
            for (int y = 0; y < sourceHeight; y++)
            {
                GaussianBlur.CheckCancellation(context, y);
                if (y > 0 && source.GetRow(y).SequenceEqual(source.GetRow(y - 1)))
                {
                    middle.GetRow(y - 1).CopyTo(middle.GetRow(y));
                    continue;
                }

                Span<ushort> line = first.Span[..(lengthX * Surface16.SamplesPerPixel)];
                Span<ushort> spare = second.Span[..(lengthX * Surface16.SamplesPerPixel)];
                line.Fill(outside);
                int copyFrom = Math.Max(0, startX);
                int copyTo = Math.Min(sourceWidth, startX + lengthX);
                if (copyTo > copyFrom)
                {
                    source.GetRow(y)[(copyFrom * Surface16.SamplesPerPixel)..(copyTo * Surface16.SamplesPerPixel)]
                        .CopyTo(line[((copyFrom - startX) * Surface16.SamplesPerPixel)..]);
                }

                ReadOnlySpan<ushort> result = RunBoxes(boxes, line, spare);
                Span<ushort> to = middle.GetRow(y);
                for (int x = 0; x < width; x++)
                {
                    int index = x + dx - startX;
                    if ((uint)index < (uint)lengthX)
                    {
                        result.Slice(index * Surface16.SamplesPerPixel, Surface16.SamplesPerPixel).CopyTo(to.Slice(x * Surface16.SamplesPerPixel));
                    }
                }
            }
        }

        for (int x = 0; x < width; x++)
        {
            GaussianBlur.CheckCancellation(context, x);
            int copyFrom = Math.Max(0, startY);
            int copyTo = Math.Min(sourceHeight, startY + lengthY);
            if (x == 0 || !RepeatsColumn(middle, x, copyFrom, copyTo))
            {
                Span<ushort> line = first.Span[..(lengthY * Surface16.SamplesPerPixel)];
                Span<ushort> spare = second.Span[..(lengthY * Surface16.SamplesPerPixel)];
                line.Fill(outside);
                for (int y = copyFrom; y < copyTo; y++)
                {
                    middle.GetRow(y).Slice(x * Surface16.SamplesPerPixel, Surface16.SamplesPerPixel).CopyTo(line.Slice((y - startY) * Surface16.SamplesPerPixel));
                }

                if (lengthY > 0)
                {
                    _ = RunBoxes(boxes, line, spare);
                }
            }

            // The result of the three boxes is in the second buffer; a repeated column finds it there.
            ReadOnlySpan<ushort> result = second.Span[..(lengthY * Surface16.SamplesPerPixel)];
            int column = x * Surface16.SamplesPerPixel;
            for (int y = 0; y < height; y++)
            {
                Span<ushort> to = destination.GetRow(y).Slice(column, Surface16.SamplesPerPixel);
                int index = y + dy - startY;
                if ((uint)index < (uint)lengthY)
                {
                    result.Slice(index * Surface16.SamplesPerPixel, Surface16.SamplesPerPixel).CopyTo(to);
                }
                else
                {
                    to.Clear();
                }
            }
        }
    }

    /// <summary>Runs one box over a line of 16-bit pixels: each output is the rounded mean of the inputs from p − left to p + right, zero outside the line.</summary>
    /// <param name="input">The input samples, four per pixel.</param>
    /// <param name="output">The output samples, as many as the input.</param>
    /// <param name="left">The pixels the box reaches to the left.</param>
    /// <param name="right">The pixels the box reaches to the right.</param>
    internal static void Box(ReadOnlySpan<ushort> input, Span<ushort> output, int left, int right)
    {
        int length = input.Length / Surface16.SamplesPerPixel;
        long size = (long)left + right + 1;
        if (size == 1)
        {
            input[..(length * Surface16.SamplesPerPixel)].CopyTo(output);
            return;
        }

        // A pixel is four 16-bit samples, moved as one word. The mean is rounded half up; the division by the size is the high word
        // of a product with ceil(2^64 / size), which is exact because a window sum times the size stays far below 2^64.
        ReadOnlySpan<ulong> from = MemoryMarshal.Cast<ushort, ulong>(input)[..length];
        Span<ulong> to = MemoryMarshal.Cast<ushort, ulong>(output)[..length];
        ulong half = (ulong)size / 2;
        ulong reciprocal = (ulong.MaxValue / (ulong)size) + 1;
        ulong s0 = 0;
        ulong s1 = 0;
        ulong s2 = 0;
        ulong s3 = 0;

        // The window of pixel 0 is [−left, right]: the inputs from 0 to min(right, length − 1).
        int initial = Math.Min(right, length - 1);
        for (int k = 0; k <= initial; k++)
        {
            ulong pixel = from[k];
            s0 += (ushort)pixel;
            s1 += (ushort)(pixel >> 16);
            s2 += (ushort)(pixel >> 32);
            s3 += pixel >> 48;
        }

        for (int p = 0; p < to.Length; p++)
        {
            to[p] = Math.BigMul(s0 + half, reciprocal, out _)
                | (Math.BigMul(s1 + half, reciprocal, out _) << 16)
                | (Math.BigMul(s2 + half, reciprocal, out _) << 32)
                | (Math.BigMul(s3 + half, reciprocal, out _) << 48);

            // Slide the window to p + 1: the pixel p + 1 + right enters, the pixel p − left leaves.
            long entering = (long)p + 1 + right;
            if (entering < length)
            {
                ulong pixel = from[(int)entering];
                s0 += (ushort)pixel;
                s1 += (ushort)(pixel >> 16);
                s2 += (ushort)(pixel >> 32);
                s3 += pixel >> 48;
            }

            long leaving = (long)p - left;
            if (leaving >= 0)
            {
                ulong pixel = from[(int)leaving];
                s0 -= (ushort)pixel;
                s1 -= (ushort)(pixel >> 16);
                s2 -= (ushort)(pixel >> 32);
                s3 -= pixel >> 48;
            }
        }
    }

    // Whether column x of the rows from..to equals column x − 1, so that its blur is the one that was just computed.
    private static bool RepeatsColumn(Surface16 surface, int x, int from, int to)
    {
        for (int y = from; y < to; y++)
        {
            ReadOnlySpan<ulong> row = MemoryMarshal.Cast<ushort, ulong>(surface.GetRow(y));
            if (row[x] != row[x - 1])
            {
                return false;
            }
        }

        return true;
    }

    // The start (in source coordinates) and length of the processed part of a line: [−reach, size + reach) ∩ [offset − reach, offset + count + reach). With a value other than 0
    // outside the source, no part of the output can be left out.
    internal static (int Start, int Length) Domain(int size, int offset, int count, int reach, ushort outside = 0)
    {
        if (outside != 0)
        {
            return (checked(offset - reach), checked(count + (2 * reach)));
        }

        long start = Math.Max(-(long)reach, (long)offset - reach);
        long end = Math.Min((long)size + reach, (long)offset + count + reach);
        return end > start ? (checked((int)start), checked((int)(end - start))) : (0, 0);
    }

    // Runs the three boxes, ping-ponging between the two buffers; returns the buffer that holds the result.
    internal static ReadOnlySpan<ushort> RunBoxes((int Left, int Right)[] boxes, Span<ushort> line, Span<ushort> spare)
    {
        Box(line, spare, boxes[0].Left, boxes[0].Right);
        Box(spare, line, boxes[1].Left, boxes[1].Right);
        Box(line, spare, boxes[2].Left, boxes[2].Right);
        return spare;
    }
}
