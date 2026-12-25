// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>The blur of shadows, on one channel: the samples are those that <see cref="GaussianBlur.Blur16"/> gives for the alpha.</summary>
/// <remarks>
/// The exact kernel keeps the rows of its window only, so it needs no buffer of the size of the content. The three boxes run on four lines at a time, which take the places of the
/// four channels in <see cref="BoxBlurApproximation.Box"/>.
/// </remarks>
internal static class AlphaBlur
{
    // The lines that the boxes blur together.
    private const int Lanes = Surface16.SamplesPerPixel;

    /// <summary>Blurs alpha into a plane.</summary>
    /// <param name="context">The context of the render: buffers and cancellation.</param>
    /// <param name="source">The alpha to blur.</param>
    /// <param name="sourceBounds">The rectangle that <paramref name="source"/> covers.</param>
    /// <param name="destination">The plane that receives the result, which is not the source; its samples are 0.</param>
    /// <param name="destinationBounds">The rectangle, in the space of <paramref name="sourceBounds"/>, that <paramref name="destination"/> covers.</param>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <param name="outside">The value of every sample outside the source; 0 for the exact kernel.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    internal static void Blur(RenderContext context, AlphaRows source, LayerRect sourceBounds, AlphaPlane destination, LayerRect destinationBounds, double sigma, ushort outside = 0)
    {
        if (source.Width != sourceBounds.Width || source.Height != sourceBounds.Height)
        {
            throw new ArgumentException("The source does not have the size of its rectangle.", nameof(sourceBounds));
        }

        if (destination.Width != destinationBounds.Width || destination.Height != destinationBounds.Height)
        {
            throw new ArgumentException("The destination does not have the size of its rectangle.", nameof(destinationBounds));
        }

        int dx = checked(destinationBounds.Left - sourceBounds.Left);
        int dy = checked(destinationBounds.Top - sourceBounds.Top);
        if (GaussianBlur.UsesBoxApproximation(sigma))
        {
            Boxes(context, source, destination, dx, dy, sigma, outside);
        }
        else if (outside == 0)
        {
            Exact(context, source, destination, dx, dy, sigma);
        }
        else
        {
            throw new ArgumentOutOfRangeException(nameof(outside), outside, "The exact kernel takes the samples outside the source for 0.");
        }
    }

    private static void Exact(RenderContext context, AlphaRows source, AlphaPlane destination, int dx, int dy, double sigma)
    {
        int[] kernel = GaussianBlur.Kernel(sigma);
        int n = kernel.Length / 2;
        int width = destination.Width;

        // The horizontally blurred rows that the kernel covers; row r is at r modulo the number of rows.
        int rows = Math.Min(kernel.Length, source.Height);
        using RentedBuffer<ushort> window = context.Budget.Buffers.Rent<ushort>(checked(rows * width));
        using RentedBuffer<ushort> line = context.Budget.Buffers.Rent<ushort>(source.Width);
        using RentedBuffer<uint> sums = context.Budget.Buffers.Rent<uint>(width);
        Span<uint> sum = sums.Span;
        int ready = 0;
        for (int y = 0; y < destination.Height; y++)
        {
            GaussianBlur.CheckCancellation(context, y);
            int center = y + dy;
            int low = Math.Max(-n, -center);
            int high = Math.Min(n, source.Height - 1 - center);
            if (low > high)
            {
                continue;
            }

            for (ready = Math.Max(ready, center + low); ready <= center + high; ready++)
            {
                source.CopyRow(ready, line.Span);
                ExactRow(line.Span, window.Span.Slice(ready % rows * width, width), kernel, dx);
            }

            sum.Clear();
            for (int i = low; i <= high; i++)
            {
                uint weight = (uint)kernel[i + n];
                ReadOnlySpan<ushort> row = window.Span.Slice((center + i) % rows * width, width);
                for (int x = 0; x < sum.Length; x++)
                {
                    sum[x] += weight * row[x];
                }
            }

            Span<ushort> to = destination.GetRow(y);
            for (int x = 0; x < to.Length; x++)
            {
                to[x] = (ushort)((sum[x] + 32_768u) >> 16);
            }
        }
    }

    private static void ExactRow(ReadOnlySpan<ushort> from, Span<ushort> to, int[] kernel, int dx)
    {
        int n = kernel.Length / 2;
        for (int x = 0; x < to.Length; x++)
        {
            int center = x + dx;
            int low = Math.Max(-n, -center);
            int high = Math.Min(n, from.Length - 1 - center);
            uint sum = 0;
            for (int i = low; i <= high; i++)
            {
                sum += (uint)kernel[i + n] * from[center + i];
            }

            to[x] = (ushort)((sum + 32_768u) >> 16);
        }
    }

    private static void Boxes(RenderContext context, AlphaRows source, AlphaPlane destination, int dx, int dy, double sigma, ushort outside)
    {
        (int Left, int Right)[] boxes = BoxBlurApproximation.Boxes(BoxBlurApproximation.BoxSize(sigma));
        int reach = 0;
        foreach ((int left, int right) in boxes)
        {
            reach += Math.Max(left, right);
        }

        int width = destination.Width;
        (int startX, int lengthX) = BoxBlurApproximation.Domain(source.Width, dx, width, reach, outside);
        (int startY, int lengthY) = BoxBlurApproximation.Domain(source.Height, dy, destination.Height, reach, outside);
        if (lengthX == 0 || lengthY == 0)
        {
            return;
        }

        int longest = checked(Math.Max(lengthX, lengthY) * Lanes);
        using var middle = AlphaPlane.Rent(context, width, source.Height);
        using RentedBuffer<ushort> first = context.Budget.Buffers.Rent<ushort>(longest);
        using RentedBuffer<ushort> second = context.Budget.Buffers.Rent<ushort>(longest);
        using RentedBuffer<ushort> samples = context.Budget.Buffers.Rent<ushort>(source.Width);

        // Horizontal: four rows of the source into four rows of the middle.
        for (int y = 0; y < source.Height; y += Lanes)
        {
            context.ThrowIfCancellationRequested();
            Span<ushort> line = first.Span[..(lengthX * Lanes)];
            line.Fill(outside);
            int count = Math.Min(Lanes, source.Height - y);
            for (int lane = 0; lane < count; lane++)
            {
                source.CopyRow(y + lane, samples.Span);
                int end = Math.Min(source.Width, startX + lengthX);
                for (int x = Math.Max(0, startX); x < end; x++)
                {
                    line[((x - startX) * Lanes) + lane] = samples.Span[x];
                }
            }

            ReadOnlySpan<ushort> blurred = Run(boxes, line, second.Span[..line.Length], outside);
            for (int lane = 0; lane < count; lane++)
            {
                Spread(blurred, lane, middle.GetRow(y + lane), 1, dx - startX, lengthX);
            }
        }

        // Vertical: four columns of the middle into four columns of the destination.
        for (int x = 0; x < width; x += Lanes)
        {
            context.ThrowIfCancellationRequested();
            Span<ushort> line = first.Span[..(lengthY * Lanes)];
            line.Fill(outside);
            int count = Math.Min(Lanes, width - x);
            int end = Math.Min(source.Height, startY + lengthY);
            for (int y = Math.Max(0, startY); y < end; y++)
            {
                middle.GetRow(y).Slice(x, count).CopyTo(line[((y - startY) * Lanes)..]);
            }

            ReadOnlySpan<ushort> blurred = Run(boxes, line, second.Span[..line.Length], outside);
            for (int lane = 0; lane < count; lane++)
            {
                Spread(blurred, lane, destination.Samples[(x + lane)..], width, dy - startY, lengthY);
            }
        }
    }

    // A line that is the value outside everywhere is its own blur: the rounded mean of equal samples is the sample.
    private static ReadOnlySpan<ushort> Run((int Left, int Right)[] boxes, Span<ushort> line, Span<ushort> spare, ushort outside)
    {
        return outside == 0 && !line.ContainsAnyExcept(outside) ? line : BoxBlurApproximation.RunBoxes(boxes, line, spare);
    }

    // One lane of a blurred line into the samples that are a step apart; those that the line does not reach stay 0.
    private static void Spread(ReadOnlySpan<ushort> line, int lane, Span<ushort> to, int step, int shift, int length)
    {
        int index = shift;
        for (int at = 0; at < to.Length; at += step, index++)
        {
            if ((uint)index < (uint)length)
            {
                to[at] = line[(index * Lanes) + lane];
            }
        }
    }
}
