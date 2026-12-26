// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The passes of a <see cref="BlurPlan"/> over a surface or over the one channel of an <see cref="AlphaPlane"/> (spec 25 FR-RAS-231, FR-RAS-240, T25.14.05): the rows are reduced, then the columns,
/// the kernel runs over the rows and then over the columns of what is left, and the columns and then the rows are enlarged.
/// </summary>
/// <remarks>
/// <para>
/// Every pass gives 16-bit samples, each a weighted mean with weights that are not negative, rounded half up: a premultiplied pixel stays
/// premultiplied, and a plane of one value keeps it. All samples outside the source have the value <c>outside</c>, so a result is the same
/// whatever part of a plane of that value the source has.
/// </para>
/// <para>
/// <b>Memory.</b> The first reduction of the columns and the last enlargement keep the rows that they need only, so a blur with levels has at
/// most two planes at a time, each of a quarter of the pixels, and smaller ones with every level.
/// </para>
/// <para>
/// <b>Tiles.</b> Both passes of the kernel run in the tiles of <see cref="EffectTiler"/> and read their border from the plane before.
/// </para>
/// </remarks>
internal static class BlurPasses
{
    private const uint Half = 32_768;

    /// <summary>The rows of the filter of a reduction.</summary>
    private const int Taps = 5;

    /// <summary>Runs the passes.</summary>
    /// <param name="context">The context of the render: pool, buffers and cancellation.</param>
    /// <param name="plan">The plan of both axes.</param>
    /// <param name="source">The pixels to blur.</param>
    /// <param name="sourceBounds">The rectangle that they cover.</param>
    /// <param name="destination">The pixels that receive the result, with as many samples each; they can be those of <paramref name="source"/>.</param>
    /// <param name="destinationBounds">The rectangle that they cover.</param>
    /// <param name="outside">The value of every sample outside the source.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Run(RenderContext context, in BlurPlan plan, Pixels source, LayerRect sourceBounds, Pixels destination, LayerRect destinationBounds, ushort outside)
    {
        SimdKernelSet kernels = context.Simd.Kernels;
        int levels = plan.Levels;

        // The samples of the levels are counted from the page and not from the surface; only the place within a step of the highest level matters.
        int within = (1 << levels) - 1;
        (int gridX, int gridY) = (context.GridOrigin.X & within, context.GridOrigin.Y & within);
        sourceBounds = sourceBounds.Offset(gridX, gridY);
        destinationBounds = destinationBounds.Offset(gridX, gridY);
        var columns = new Axis(in plan, new Range(sourceBounds.Left, sourceBounds.Right), new Range(destinationBounds.Left, destinationBounds.Right));
        var rows = new Axis(in plan, new Range(sourceBounds.Top, sourceBounds.Bottom), new Range(destinationBounds.Top, destinationBounds.Bottom));
        using RentedBuffer<ushort> lines = context.Budget.Buffers.Rent<ushort>(checked(3 * columns.Longest(plan.Reach) * source.Samples));
        var work = new Lines(lines.Span, source.Samples);
        if (columns.Read[levels].IsEmpty || rows.Read[levels].IsEmpty)
        {
            Span<ushort> line = work.First[..(destinationBounds.Width * work.Samples)];
            line.Fill(outside);
            for (int y = 0; y < destinationBounds.Height; y++)
            {
                destination.Write(kernels, y, 0, line);
            }

            return;
        }

        if (levels == 0)
        {
            using Plane rowsOnly = BlurRows(context, in plan, in work, null, source, sourceBounds, columns, rows, outside);
            BlurColumns(context, in plan, in work, rowsOnly, null, destination, rows, outside);
            return;
        }

        // Each plane goes as soon as the next one is there: two at a time.
        Plane middle;
        using (Plane reduced = Reduce(context, in work, levels, source, sourceBounds, columns, rows, outside))
        {
            middle = BlurRows(context, in plan, in work, reduced, source, sourceBounds, columns, rows, outside);
        }

        Plane blurred;
        using (middle)
        {
            blurred = new Plane(context, columns.Written[levels].Length, rows.Written[levels].Length, work.Samples);
            try
            {
                BlurColumns(context, in plan, in work, middle, blurred, destination, rows, outside);
            }
            catch
            {
                blurred.Dispose();
                throw;
            }
        }

        Enlarge(context, in work, levels, blurred, destination, columns, rows);
    }

    // The samples of the highest level that the kernel reads. Takes the rows of the source one after the other.
    private static Plane Reduce(RenderContext context, in Lines work, int levels, Pixels source, LayerRect sourceBounds, Axis columns, Axis rows, ushort outside)
    {
        int pixel = work.Samples;
        SimdKernelSet kernels = context.Simd.Kernels;
        int width = columns.Read[levels].Length;
        int samples = width * pixel;

        // The last five rows, each at its number modulo 5, and a row of what is outside.
        using RentedBuffer<ushort> kept = context.Budget.Buffers.Rent<ushort>(checked((Taps + 1) * samples));
        Span<ushort> ring = kept.Span[..(Taps * samples)];
        Span<ushort> empty = kept.Span.Slice(Taps * samples, samples);
        empty.Fill(outside);
        Range from = rows.Read[0];
        Range to = rows.Read[1];
        int next = from.Start;
        var plane = new Plane(context, width, to.Length, pixel);
        try
        {
            for (int i = to.Start; i < to.End; i++)
            {
                int first = (2 * i) - 2;
                for (next = Math.Max(next, first); next < Math.Min(from.End, first + Taps); next++)
                {
                    GaussianBlur.CheckCancellation(context, next - from.Start);
                    int row = next - sourceBounds.Top;
                    Span<ushort> reduced = ring.Slice(Slot(next) * samples, samples);
                    if (next > Math.Max(from.Start, first) && source.RepeatsRow(row, 0, sourceBounds.Width))
                    {
                        // The row before is still there, as in the picture of a rectangle.
                        ring.Slice(Slot(next - 1) * samples, samples).CopyTo(reduced);
                    }
                    else
                    {
                        ReduceLine(kernels, in work, levels, source, row, sourceBounds.Left, columns, reduced, outside);
                    }
                }

                BlurKernels.Halve(
                    kernels,
                    plane.GetRow(i - to.Start),
                    from.Contains(first) ? ring.Slice(Slot(first) * samples, samples) : empty,
                    from.Contains(first + 1) ? ring.Slice(Slot(first + 1) * samples, samples) : empty,
                    from.Contains(first + 2) ? ring.Slice(Slot(first + 2) * samples, samples) : empty,
                    from.Contains(first + 3) ? ring.Slice(Slot(first + 3) * samples, samples) : empty,
                    from.Contains(first + 4) ? ring.Slice(Slot(first + 4) * samples, samples) : empty);
            }

            for (int level = 2; level <= levels; level++)
            {
                from = to;
                to = rows.Read[level];
                var smaller = new Plane(context, width, to.Length, pixel);
                for (int i = to.Start; i < to.End; i++)
                {
                    int first = (2 * i) - 2 - from.Start;
                    BlurKernels.Halve(
                        kernels,
                        smaller.GetRow(i - to.Start),
                        RowOr(plane, first, empty),
                        RowOr(plane, first + 1, empty),
                        RowOr(plane, first + 2, empty),
                        RowOr(plane, first + 3, empty),
                        RowOr(plane, first + 4, empty));
                }

                plane.Dispose();
                plane = smaller;
            }

            return plane;
        }
        catch
        {
            plane.Dispose();
            throw;
        }

        static int Slot(int row)
        {
            int rest = row % Taps;
            return rest < 0 ? rest + Taps : rest;
        }

        static ReadOnlySpan<ushort> RowOr(Plane plane, int row, ReadOnlySpan<ushort> other)
        {
            return (uint)row < (uint)plane.Height ? plane.GetRow(row) : other;
        }
    }

    // Takes a row of the source to the highest level.
    private static void ReduceLine(SimdKernelSet kernels, in Lines work, int levels, Pixels source, int row, int left, Axis columns, Span<ushort> result, ushort outside)
    {
        int pixel = work.Samples;
        Span<ushort> line = work.First;
        Span<ushort> other = work.Second;
        Range read = columns.Read[0];
        Range padded = Axis.Under(columns.Read[1]);
        line[..(padded.Length * pixel)].Fill(outside);
        source.Read(kernels, row, read.Start - left, line.Slice((read.Start - padded.Start) * pixel, read.Length * pixel));
        for (int level = 1; level <= levels; level++)
        {
            read = columns.Read[level];
            int samples = read.Length * pixel;
            Span<ushort> output = result;
            if (level < levels)
            {
                padded = Axis.Under(columns.Read[level + 1]);
                other[..(padded.Length * pixel)].Fill(outside);
                output = other.Slice((read.Start - padded.Start) * pixel, samples);
            }

            // The samples with even and with odd numbers apart, from the one two before the first.
            Span<ushort> even = work.Third[..(samples + (2 * pixel))];
            Span<ushort> odd = work.Third.Slice(even.Length, samples + pixel);
            Split(pixel, line, even, odd);
            BlurKernels.Halve(kernels, output, even, odd, even[pixel..], odd[pixel..], even[(2 * pixel)..]);
            Span<ushort> swap = line;
            line = other;
            other = swap;
        }
    }

    // The kernel over the rows of the highest level, which are those of the source when there is no other.
    private static Plane BlurRows(RenderContext context, in BlurPlan plan, in Lines work, Plane? reduced, Pixels source, LayerRect sourceBounds, Axis columns, Axis rows, ushort outside)
    {
        int pixel = work.Samples;
        SimdKernelSet kernels = context.Simd.Kernels;
        Range read = columns.Read[plan.Levels];
        Range written = columns.Written[plan.Levels];
        Range lines = rows.Read[plan.Levels];
        var result = new Plane(context, written.Length, lines.Length, pixel);
        try
        {
            foreach (LayerRect tile in EffectTiler.Cut(new LayerRect(written.Start, 0, written.End, lines.Length), context.EffectTileSize))
            {
                // The samples of the tile and of its border; those that are not there have the value outside.
                Range needed = read.Intersect((long)tile.Left - plan.Reach, (long)tile.Right + plan.Reach);
                Span<ushort> padded = work.First[..((tile.Width + (2 * plan.Reach)) * pixel)];
                padded.Fill(outside);
                Span<ushort> line = needed.IsEmpty ? default : padded.Slice((needed.Start - (tile.Left - plan.Reach)) * pixel, needed.Length * pixel);
                int first = (tile.Left - written.Start) * pixel;
                int count = tile.Width * pixel;
                for (int y = tile.Top; y < tile.Bottom; y++)
                {
                    GaussianBlur.CheckCancellation(context, y - tile.Top);
                    Span<ushort> output = result.GetRow(y).Slice(first, count);
                    int row = lines.Start + y - sourceBounds.Top;
                    int column = needed.Start - sourceBounds.Left;
                    ReadOnlySpan<ushort> samples = reduced is null || needed.IsEmpty ? default : reduced.GetRow(y).Slice((needed.Start - read.Start) * pixel, line.Length);
                    if (y > tile.Top
                        && (needed.IsEmpty
                            || (reduced is null
                                ? source.RepeatsRow(row, column, needed.Length)
                                : samples.SequenceEqual(reduced.GetRow(y - 1).Slice((needed.Start - read.Start) * pixel, line.Length)))))
                    {
                        result.GetRow(y - 1).Slice(first, count).CopyTo(output);
                        continue;
                    }

                    // A tile whose border does not reach the source has only what is outside.
                    if (reduced is not null)
                    {
                        samples.CopyTo(line);
                    }
                    else if (!needed.IsEmpty)
                    {
                        source.Read(kernels, row, column, line);
                    }

                    BlurKernels.Convolve(kernels, output, padded, pixel, plan.Kernel, Half);
                }
            }

            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    // The kernel over the columns, into a plane or into the destination.
    private static void BlurColumns(RenderContext context, in BlurPlan plan, in Lines work, Plane middle, Plane? result, Pixels destination, Axis rows, ushort outside)
    {
        int pixel = work.Samples;
        SimdKernelSet kernels = context.Simd.Kernels;
        Range read = rows.Read[plan.Levels];
        Range written = rows.Written[plan.Levels];
        ReadOnlySpan<int> kernel = plan.Kernel;
        foreach (LayerRect tile in EffectTiler.Cut(new LayerRect(0, written.Start, middle.Width, written.End), context.EffectTileSize))
        {
            int left = tile.Left * pixel;
            Span<ushort> line = work.First[..(tile.Width * pixel)];
            for (int y = tile.Top; y < tile.Bottom; y++)
            {
                GaussianBlur.CheckCancellation(context, y - tile.Top);

                // The weights whose rows are there; the others weigh what is outside.
                int first = y - plan.Reach;
                int from = Math.Clamp(read.Start - first, 0, kernel.Length);
                int to = Math.Clamp(read.End - first, from, kernel.Length);
                ReadOnlySpan<int> weights = kernel[from..to];
                uint start = Half;
                if (outside != 0)
                {
                    int present = 0;
                    foreach (int weight in weights)
                    {
                        present += weight;
                    }

                    start += (uint)(GaussianBlur.WeightOne - present) * outside;
                }

                Span<ushort> output = result is null ? line : result.GetRow(y - written.Start).Slice(left, line.Length);
                ReadOnlySpan<ushort> inputs = weights.IsEmpty ? default : middle.Content[(((first + from - read.Start) * middle.Stride) + left)..];
                BlurKernels.Convolve(kernels, output, inputs, middle.Stride, weights, start);
                if (result is null)
                {
                    destination.Write(kernels, y - written.Start, tile.Left, line);
                }
            }
        }
    }

    // Takes the samples of the highest level back to the pixels; disposes the plane.
    private static void Enlarge(RenderContext context, in Lines work, int levels, Plane plane, Pixels destination, Axis columns, Axis rows)
    {
        SimdKernelSet kernels = context.Simd.Kernels;
        int samples = plane.Width * work.Samples;
        try
        {
            for (int level = levels - 1; level > 0; level--)
            {
                Range written = rows.Written[level];
                var larger = new Plane(context, plane.Width, written.Length, work.Samples);
                for (int y = written.Start; y < written.End; y++)
                {
                    EnlargeRow(kernels, plane, rows.Written[level + 1], y, larger.GetRow(y - written.Start));
                }

                plane.Dispose();
                plane = larger;
            }

            Range pixels = rows.Written[0];
            for (int y = pixels.Start; y < pixels.End; y++)
            {
                GaussianBlur.CheckCancellation(context, y - pixels.Start);
                EnlargeRow(kernels, plane, rows.Written[1], y, work.First[..samples]);
                destination.Write(kernels, y - pixels.Start, 0, EnlargeLine(kernels, in work, levels, columns));
            }
        }
        finally
        {
            plane.Dispose();
        }
    }

    private static void EnlargeRow(SimdKernelSet kernels, Plane plane, Range rows, int y, Span<ushort> output)
    {
        int at = (y >> 1) - rows.Start;
        if ((y & 1) == 0)
        {
            BlurKernels.DoubleEven(kernels, output, plane.GetRow(at - 1), plane.GetRow(at), plane.GetRow(at + 1));
        }
        else
        {
            BlurKernels.DoubleOdd(kernels, output, plane.GetRow(at), plane.GetRow(at + 1));
        }
    }

    // Takes the row of the highest level in the first line to the pixels.
    private static ReadOnlySpan<ushort> EnlargeLine(SimdKernelSet kernels, in Lines work, int levels, Axis columns)
    {
        int pixel = work.Samples;
        Span<ushort> line = work.First;
        Span<ushort> other = work.Second;
        Span<ushort> result = line;
        for (int level = levels - 1; level >= 0; level--)
        {
            Range written = columns.Written[level];
            int samples = (((written.End - 1) >> 1) - (written.Start >> 1) + 1) * pixel;
            ReadOnlySpan<ushort> from = result;
            Span<ushort> even = work.Third[..samples];
            Span<ushort> odd = work.Third.Slice(samples, samples);
            BlurKernels.DoubleEven(kernels, even, from, from[pixel..], from[(2 * pixel)..]);
            BlurKernels.DoubleOdd(kernels, odd, from[pixel..], from[(2 * pixel)..]);
            Join(pixel, even, odd, other);
            result = other.Slice((written.Start & 1) * pixel, written.Length * pixel);
            Span<ushort> swap = line;
            line = other;
            other = swap;
        }

        return result;
    }

    // A pixel of four samples is moved as one word.
    private static void Split(int pixel, ReadOnlySpan<ushort> line, Span<ushort> even, Span<ushort> odd)
    {
        if (pixel == 1)
        {
            Split(line, even, odd);
        }
        else
        {
            Split(MemoryMarshal.Cast<ushort, ulong>(line), MemoryMarshal.Cast<ushort, ulong>(even), MemoryMarshal.Cast<ushort, ulong>(odd));
        }
    }

    private static void Split<T>(ReadOnlySpan<T> line, Span<T> even, Span<T> odd)
        where T : unmanaged
    {
        odd = odd[..(even.Length - 1)];
        line = line[..((2 * odd.Length) + 1)];
        for (int i = 0; i < odd.Length; i++)
        {
            even[i] = line[2 * i];
            odd[i] = line[(2 * i) + 1];
        }

        even[^1] = line[^1];
    }

    private static void Join(int pixel, ReadOnlySpan<ushort> even, ReadOnlySpan<ushort> odd, Span<ushort> line)
    {
        if (pixel == 1)
        {
            Join(even, odd, line);
        }
        else
        {
            Join(MemoryMarshal.Cast<ushort, ulong>(even), MemoryMarshal.Cast<ushort, ulong>(odd), MemoryMarshal.Cast<ushort, ulong>(line));
        }
    }

    private static void Join<T>(ReadOnlySpan<T> even, ReadOnlySpan<T> odd, Span<T> line)
        where T : unmanaged
    {
        odd = odd[..even.Length];
        line = line[..(2 * even.Length)];
        for (int i = 0; i < even.Length; i++)
        {
            line[2 * i] = even[i];
            line[(2 * i) + 1] = odd[i];
        }
    }

    /// <summary>The samples from a number to the one before another.</summary>
    /// <param name="Start">The first one.</param>
    /// <param name="End">The one after the last.</param>
    private readonly record struct Range(int Start, int End)
    {
        internal int Length => End - Start;

        internal bool IsEmpty => End <= Start;

        internal bool Contains(int index)
        {
            return index >= Start && index < End;
        }

        internal Range Intersect(long start, long end)
        {
            var result = new Range((int)Math.Max(Start, start), (int)Math.Min(End, end));
            return result.IsEmpty ? default : result;
        }
    }

    /// <summary>The samples of an axis that the passes read and write at each level.</summary>
    private sealed class Axis
    {
        internal Axis(in BlurPlan plan, Range source, Range destination)
        {
            int levels = plan.Levels;
            Read = new Range[levels + 1];
            Written = new Range[levels + 1];
            Read[0] = source;
            Written[0] = destination;
            for (int level = 1; level <= levels; level++)
            {
                // The samples that a sample of the level below changes, and those that it is made of.
                Range below = Read[level - 1];
                Read[level] = new Range((below.Start - 1) >> 1, ((below.End + 1) >> 1) + 1);
                below = Written[level - 1];
                Written[level] = new Range((below.Start >> 1) - 1, ((below.End - 1) >> 1) + 2);
            }

            Read[levels] = Read[levels].Intersect((long)Written[levels].Start - plan.Reach, (long)Written[levels].End + plan.Reach);
            for (int level = levels - 1; level >= 0 && !Read[level + 1].IsEmpty; level--)
            {
                Range under = Under(Read[level + 1]);
                Read[level] = Read[level].Intersect(under.Start, under.End);
            }
        }

        /// <summary>Gets for each level the samples that are read and that the source can make different from what is outside.</summary>
        internal Range[] Read { get; }

        /// <summary>Gets for each level the samples of the result that are computed.</summary>
        internal Range[] Written { get; }

        /// <summary>Gives the samples of the level below that make those of a range.</summary>
        internal static Range Under(Range range)
        {
            return new Range((2 * range.Start) - 2, (2 * range.End) + 1);
        }

        /// <summary>Gives the pixels of the longest line that a pass needs.</summary>
        internal int Longest(int reach)
        {
            int longest = checked(Written[^1].Length + (2 * reach));
            foreach (Range written in Written)
            {
                longest = Math.Max(longest, written.Length + 2);
            }

            foreach (Range read in Read.AsSpan(1))
            {
                longest = Math.Max(longest, Under(read).Length);
            }

            return longest;
        }
    }

    /// <summary>Three lines of pixels.</summary>
    private readonly ref struct Lines
    {
        internal Lines(Span<ushort> content, int samples)
        {
            int length = content.Length / 3 / samples * samples;
            Samples = samples;
            First = content[..length];
            Second = content.Slice(length, length);
            Third = content.Slice(2 * length, length);
        }

        /// <summary>Gets the samples of a pixel: one or four.</summary>
        internal int Samples { get; }

        internal Span<ushort> First { get; }

        internal Span<ushort> Second { get; }

        internal Span<ushort> Third { get; }
    }

    /// <summary>The pixels between two passes, one or four samples each. What it holds at first is not known.</summary>
    private sealed class Plane : IDisposable
    {
        private readonly RentedBuffer<ushort> _buffer;

        internal Plane(RenderContext context, int width, int height, int samples)
        {
            Width = width;
            Height = height;
            Stride = checked(width * samples);
            _buffer = context.Budget.Buffers.Rent<ushort>(checked(Stride * height));
        }

        internal int Width { get; }

        internal int Height { get; }

        /// <summary>Gets the number of samples from one row to the next.</summary>
        internal int Stride { get; }

        internal Span<ushort> Content => _buffer.Span;

        internal Span<ushort> GetRow(int y)
        {
            return Content.Slice(y * Stride, Stride);
        }

        public void Dispose()
        {
            _buffer.Dispose();
        }
    }

    /// <summary>The pixels of a surface of 8 or of 16 bits or the samples of alpha, read and written as samples of 16 bits.</summary>
    internal readonly struct Pixels
    {
        private readonly Surface? _narrow;
        private readonly Surface16? _wide;
        private readonly AlphaRows _alpha;
        private readonly AlphaPlane? _plane;

        internal Pixels(Surface surface)
        {
            _narrow = surface;
            Samples = Surface.BytesPerPixel;
        }

        internal Pixels(Surface16 surface)
        {
            _wide = surface;
            Samples = Surface16.SamplesPerPixel;
        }

        /// <summary>Alpha that is read only.</summary>
        internal Pixels(AlphaRows alpha)
        {
            _alpha = alpha;
            Samples = 1;
        }

        internal Pixels(AlphaPlane plane)
        {
            _alpha = new AlphaRows(plane);
            _plane = plane;
            Samples = 1;
        }

        /// <summary>Gets the samples of a pixel: one or four.</summary>
        internal int Samples { get; }

        /// <summary>Reads the samples of a row from a column on.</summary>
        internal void Read(SimdKernelSet kernels, int row, int column, Span<ushort> samples)
        {
            if (_wide is not null)
            {
                _wide.GetRow(row).Slice(column * Samples, samples.Length).CopyTo(samples);
            }
            else if (_narrow is not null)
            {
                BlurKernels.Widen(kernels, samples, _narrow.GetRow(row).Slice(column * Samples, samples.Length));
            }
            else
            {
                _alpha.CopyRow(row, column, samples);
            }
        }

        /// <summary>Writes samples into a row from a column on.</summary>
        internal void Write(SimdKernelSet kernels, int row, int column, ReadOnlySpan<ushort> samples)
        {
            if (_wide is not null)
            {
                samples.CopyTo(_wide.GetRow(row)[(column * Samples)..]);
            }
            else if (_narrow is not null)
            {
                BlurKernels.Narrow(kernels, _narrow.GetRow(row).Slice(column * Samples, samples.Length), samples);
            }
            else
            {
                samples.CopyTo(_plane!.GetRow(row)[column..]);
            }
        }

        /// <summary>Tells whether some pixels of a row are those of the row before it.</summary>
        internal bool RepeatsRow(int row, int column, int count)
        {
            (int first, int length) = (column * Samples, count * Samples);
            return _wide is not null ? Repeats(_wide.GetRow(row), _wide.GetRow(row - 1), first, length)
                : _narrow is not null ? Repeats(_narrow.GetRow(row), _narrow.GetRow(row - 1), first, length)
                : _alpha.RepeatsRow(row, column, count);

            static bool Repeats<T>(ReadOnlySpan<T> row, ReadOnlySpan<T> before, int first, int length)
                where T : unmanaged, IEquatable<T>
            {
                return row.Slice(first, length).SequenceEqual(before.Slice(first, length));
            }
        }
    }
}
