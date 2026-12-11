// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PowerSharp.Imaging.Processing.Simd;

namespace PowerSharp.Imaging.Processing;

/// <summary>
/// Resizes raster images with separable filters and fixed-point weights (spec 14 section 6.11.2, FR-IMG-581), the same bytes on every
/// machine and on the scalar and vector paths (FR-IMG-582, TR-IMG-018).
/// </summary>
/// <remarks>
/// <para>
/// <b>Pipeline.</b> Each source row is converted to premultiplied <c>R, G, B, A</c> bytes (<see cref="PixelConverter"/>). The horizontal
/// pass runs first: each output sample is <c>Σ w × p</c> over its contributors (<see cref="ContributionTable"/>), with 14-bit weights that
/// sum to 16,384, kept as a 16-bit intermediate equal to the value times 128, <c>(Σ + 64) >> 7</c>, clamped to 0..32,640. The vertical
/// pass then sums the weighted intermediates of the contributing rows and rounds to 8 bits, <c>(Σ + 2^20) >> 21</c>, clamped to 0..255;
/// a colour sample above the alpha of its pixel, which the negative lobes of the cubic and Lanczos filters can produce, is lowered to
/// the alpha so that the premultiplied pixel stays valid. The result is converted to the pixel format of the result. All arithmetic
/// after the weights is integer, and the weights come from basic IEEE operations in a fixed order, so the bytes do not depend on the
/// machine.
/// </para>
/// <para>
/// <b>Formats.</b> The result has the pixel format of the source, except that an indexed source gives <see cref="PixelFormat.Rgba32"/>
/// (its palette is applied first) with every filter but <see cref="ResampleFilter.Nearest"/>. The filters work on 8-bit premultiplied
/// samples, so a 16-bit source is reduced to 8 bits and its result is scaled back by 257, and a CMYK source is filtered in RGB. Straight
/// alpha goes through premultiplication and back, which loses precision where the alpha is small.
/// </para>
/// <para>
/// <b>Exact copies.</b> <see cref="ResampleFilter.Nearest"/> copies each output pixel from the source pixel under its centre,
/// <c>⌊(i + 0.5) × n_in ÷ n_out⌋</c>, without converting it, so every format keeps its exact values. When both axes of a filter map
/// every pixel to itself (the same size with an interpolating filter: every filter but <see cref="ResampleFilter.MitchellNetravali"/>),
/// the result is an exact copy of the source.
/// </para>
/// <para>
/// The result keeps the colour profile and the metadata of the source; its resolution is scaled with the pixel count, so that the
/// physical size stays the same.
/// </para>
/// </remarks>
public static class Resampler
{
    /// <summary>The largest 16-bit intermediate: 255 × 128.</summary>
    private const int IntermediateMaximum = ResampleSimd.IntermediateMaximum;

    /// <summary>The shift of the horizontal pass: the weight bits less the intermediate bits.</summary>
    private const int HorizontalShift = ResampleSimd.HorizontalShift;

    /// <summary>The shift of the vertical pass: the weight bits and the intermediate bits.</summary>
    private const int VerticalShift = ResampleSimd.VerticalShift;

    /// <summary>Resizes an image.</summary>
    /// <param name="source">The image to resize; it is not changed.</param>
    /// <param name="width">The width of the result in pixels; at least 1.</param>
    /// <param name="height">The height of the result in pixels; at least 1.</param>
    /// <param name="filter">The reconstruction filter; Lanczos3 by default.</param>
    /// <param name="palette">The colours of an indexed source, four bytes per entry (<c>R, G, B, A</c>, straight alpha), needed by every filter but <see cref="ResampleFilter.Nearest"/>; ignored for the other sources.</param>
    /// <returns>A new image that the caller disposes, in the pixel format of the source (<see cref="PixelFormat.Rgba32"/> for an indexed source filtered by anything but <see cref="ResampleFilter.Nearest"/>).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is below 1, or <paramref name="filter"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">An indexed source has no palette and the filter is not <see cref="ResampleFilter.Nearest"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The result or the intermediate rows do not fit in memory (see <see cref="RasterImage.Create(int, int, PixelFormat)"/>).</exception>
    public static RasterImage Resample(RasterImage source, int width, int height, ResampleFilter filter = ResampleFilter.Lanczos3, ReadOnlySpan<byte> palette = default)
    {
        return Resample(source, width, height, filter, palette, SimdLevels.Best);
    }

    /// <summary>The resampling with the kernels of one vector width, <see cref="SimdLevel.Scalar"/> for the scalar ones (TR-IMG-018).</summary>
    internal static RasterImage Resample(RasterImage source, int width, int height, ResampleFilter filter, ReadOnlySpan<byte> palette, SimdLevel level)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        _ = ResampleKernels.GetDoubledRadius(filter);
        if (!SimdLevels.IsDefined(level))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The vector width is not a defined value.");
        }

        PixelFormat sourceFormat = source.PixelFormat;
        if (filter == ResampleFilter.Nearest)
        {
            return Finish(source, ResampleNearest(source, width, height));
        }

        var columns = ContributionTable.Create(filter, source.Width, width, level);
        var rows = ContributionTable.Create(filter, source.Height, height, level);
        if (columns.IsIdentity && rows.IsIdentity)
        {
            return Finish(source, ResampleNearest(source, width, height));
        }

        if (PixelConverter.IsIndexed(sourceFormat) && palette.Length < 4)
        {
            throw new ArgumentException("A filtered resampling of palette indices needs a palette of at least one entry.", nameof(palette));
        }

        PixelFormat format = PixelConverter.IsIndexed(sourceFormat) ? PixelFormat.Rgba32 : sourceFormat;

        // The intermediate rows live in a ring of rows.Window rows, filled in source order as the output rows need them: every row of
        // an output row is among the last Window rows produced (ContributionTable.Window), so no row is computed twice and the ring
        // stays small enough for the cache. The scratch rows are images too, so that their bytes count against the memory budget like
        // the result; once they exist, the 4 × width bytes of an output row and the row offsets fit in arrays.
        int capacity = rows.Window;
        var intermediate = RasterImage.Create(width, capacity, PixelFormat.Rgba64);
        RasterImage? sourceRow = null;
        RasterImage? result = null;
        byte[] outputRow = ArrayPool<byte>.Shared.Rent(4 * width);
        int[] offsets = ArrayPool<int>.Shared.Rent(rows.MaxCount);
        try
        {
            sourceRow = RasterImage.Create(source.Width, 1, PixelFormat.Rgba32Premultiplied);
            Span<byte> premultiplied = sourceRow.GetRowSpan(0);
            result = RasterImage.Create(width, height, format);
            Span<byte> output = outputRow.AsSpan(0, 4 * width);
            bool direct = format == PixelFormat.Rgba32Premultiplied;
            ReadOnlySpan<ushort> words = MemoryMarshal.Cast<byte, ushort>(intermediate.GetBufferSpan());
            int stride = intermediate.Stride / sizeof(ushort);
            int produced = rows.FirstSource;
            for (int y = 0; y < height; y++)
            {
                int start = rows.GetStart(y);
                ReadOnlySpan<int> weights = rows.GetWeights(y);
                for (; produced < start + weights.Length; produced++)
                {
                    // A premultiplied RGBA source row is read in place; any other is converted first.
                    ReadOnlySpan<byte> pixels = source.GetRowSpan(produced);
                    if (sourceFormat != PixelFormat.Rgba32Premultiplied)
                    {
                        PixelConverter.Convert(pixels, sourceFormat, premultiplied, PixelFormat.Rgba32Premultiplied, source.Width, palette, null, null, level);
                        pixels = premultiplied;
                    }

                    HorizontalPass(pixels, Words(intermediate.GetRowSpan((produced - rows.FirstSource) % capacity)), columns, level);
                }

                Span<int> rowOffsets = offsets.AsSpan(0, weights.Length);
                for (int k = 0; k < rowOffsets.Length; k++)
                {
                    rowOffsets[k] = ((start + k - rows.FirstSource) % capacity) * stride;
                }

                Span<byte> target = direct ? result.GetRowSpan(y) : output;
                VerticalRow(words, rowOffsets, weights, target, 4 * width, level);
                if (!direct)
                {
                    PixelConverter.Convert(output, PixelFormat.Rgba32Premultiplied, result.GetRowSpan(y), format, width, default, null, null, level);
                }
            }

            RasterImage finished = Finish(source, result);
            result = null;
            return finished;
        }
        finally
        {
            result?.Dispose();
            sourceRow?.Dispose();
            intermediate.Dispose();
            ArrayPool<byte>.Shared.Return(outputRow);
            ArrayPool<int>.Shared.Return(offsets);
        }
    }

    /// <summary>
    /// The horizontal pass of one row: premultiplied <c>R, G, B, A</c> bytes, <see cref="ContributionTable.SourceLength"/> pixels, to
    /// 16-bit intermediates (value × 128), <see cref="ContributionTable.Length"/> pixels.
    /// </summary>
    internal static void HorizontalPass(ReadOnlySpan<byte> source, Span<ushort> destination, ContributionTable table, SimdLevel level)
    {
        if (source.Length < 4L * table.SourceLength || destination.Length < 4L * table.Length)
        {
            throw new ArgumentException("A row is shorter than the pixels of its table.", nameof(source));
        }

        if (level != SimdLevel.Scalar)
        {
            ResampleSimd.HorizontalRow(source, destination, table, level);
            return;
        }

        // One sample at a time; the table keeps every range inside its source length, which the row holds, so the reads go through
        // references without a bounds check per sample.
        ReadOnlySpan<int> starts = table.Starts;
        ReadOnlySpan<int> offsets = table.Offsets;
        ref int weight = ref MemoryMarshal.GetReference(table.Weights);
        ref byte first = ref MemoryMarshal.GetReference(source);
        for (int x = 0; x < table.Length; x++)
        {
            ref byte pixel = ref Unsafe.Add(ref first, 4 * starts[x]);
            int red = 0;
            int green = 0;
            int blue = 0;
            int alpha = 0;
            for (int k = offsets[x]; k < offsets[x + 1]; k++)
            {
                int w = Unsafe.Add(ref weight, k);
                red += w * pixel;
                green += w * Unsafe.Add(ref pixel, 1);
                blue += w * Unsafe.Add(ref pixel, 2);
                alpha += w * Unsafe.Add(ref pixel, 3);
                pixel = ref Unsafe.Add(ref pixel, 4);
            }

            destination[4 * x] = ToIntermediate(red);
            destination[(4 * x) + 1] = ToIntermediate(green);
            destination[(4 * x) + 2] = ToIntermediate(blue);
            destination[(4 * x) + 3] = ToIntermediate(alpha);
        }
    }

    /// <summary>
    /// The vertical pass of one output row: the weighted sum of the intermediate rows <c>firstRow</c> to <c>firstRow + weights.Length - 1</c>
    /// of a buffer, rounded to 8 bits, <c>(Σ + 2^20) >> 21</c> clamped to 0..255; a colour sample above the alpha of its pixel is
    /// lowered to the alpha.
    /// </summary>
    /// <param name="buffer">The intermediate rows, <paramref name="stride"/> samples apart.</param>
    /// <param name="stride">The distance in samples between the starts of two rows; at least <paramref name="length"/>.</param>
    /// <param name="firstRow">The index of the row of the first weight.</param>
    /// <param name="weights">The weights of the rows, at least one.</param>
    /// <param name="destination">Receives the bytes; at least <paramref name="length"/> long.</param>
    /// <param name="length">The number of samples of a row, four per pixel.</param>
    /// <param name="level">The widest vector width the kernel may use.</param>
    internal static void VerticalRow(ReadOnlySpan<ushort> buffer, int stride, int firstRow, ReadOnlySpan<int> weights, Span<byte> destination, int length, SimdLevel level)
    {
        if ((length & 3) != 0 || length < 0 || destination.Length < length || weights.Length == 0 || firstRow < 0 || stride < length
            || (length > 0 && buffer.Length < (((long)(firstRow + weights.Length - 1)) * stride) + length))
        {
            throw new ArgumentException("The rows or the destination do not hold the pixels of the vertical pass.", nameof(buffer));
        }

        // Every row start is below the length of the buffer, which was checked above, so it fits an int.
        int[] offsets = new int[weights.Length];
        for (int k = 0; k < offsets.Length; k++)
        {
            offsets[k] = (int)Math.Min(((long)(firstRow + k)) * stride, buffer.Length);
        }

        VerticalRow(buffer, offsets, weights, destination, length, level);
    }

    /// <summary>
    /// The vertical pass of one output row over rows anywhere in a buffer: the weighted sum of the intermediate rows that start at the
    /// samples <paramref name="rows"/>, rounded to 8 bits as <see cref="VerticalRow(ReadOnlySpan{ushort}, int, int, ReadOnlySpan{int}, Span{byte}, int, SimdLevel)"/>
    /// does. The resampling keeps its intermediate rows in a ring, so consecutive taps need not be consecutive rows.
    /// </summary>
    /// <param name="buffer">The intermediate rows; every sample at most 32,640, as the horizontal pass gives.</param>
    /// <param name="rows">The start in samples of the row of each tap.</param>
    /// <param name="weights">The weights of the rows, at least one, as many as <paramref name="rows"/>.</param>
    /// <param name="destination">Receives the bytes; at least <paramref name="length"/> long.</param>
    /// <param name="length">The number of samples of a row, four per pixel.</param>
    /// <param name="level">The widest vector width the kernel may use.</param>
    internal static void VerticalRow(ReadOnlySpan<ushort> buffer, ReadOnlySpan<int> rows, ReadOnlySpan<int> weights, Span<byte> destination, int length, SimdLevel level)
    {
        bool fits = (length & 3) == 0 && length >= 0 && destination.Length >= length && weights.Length > 0 && rows.Length == weights.Length;
        for (int k = 0; fits && k < rows.Length; k++)
        {
            fits = rows[k] >= 0 && (long)rows[k] + length <= buffer.Length;
        }

        if (!fits)
        {
            throw new ArgumentException("The rows or the destination do not hold the pixels of the vertical pass.", nameof(buffer));
        }

        // The checks above keep every read inside the buffer, so the scalar loop reads through references.
        int i = level == SimdLevel.Scalar ? 0 : ResampleSimd.VerticalRow(buffer, rows, weights, destination, length, level);
        ref ushort first = ref MemoryMarshal.GetReference(buffer);
        for (; i < length; i += 4)
        {
            int red = 0;
            int green = 0;
            int blue = 0;
            int alpha = 0;
            for (int k = 0; k < weights.Length; k++)
            {
                int weight = weights[k];
                ref ushort pixel = ref Unsafe.Add(ref first, rows[k] + i);
                red += weight * pixel;
                green += weight * Unsafe.Add(ref pixel, 1);
                blue += weight * Unsafe.Add(ref pixel, 2);
                alpha += weight * Unsafe.Add(ref pixel, 3);
            }

            int a = ToByte(alpha);
            destination[i] = (byte)Math.Min(ToByte(red), a);
            destination[i + 1] = (byte)Math.Min(ToByte(green), a);
            destination[i + 2] = (byte)Math.Min(ToByte(blue), a);
            destination[i + 3] = (byte)a;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ushort ToIntermediate(int sum)
    {
        return (ushort)Math.Clamp((sum + (1 << (HorizontalShift - 1))) >> HorizontalShift, 0, IntermediateMaximum);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ToByte(int sum)
    {
        return Math.Clamp((sum + (1 << (VerticalShift - 1))) >> VerticalShift, 0, 255);
    }

    private static Span<ushort> Words(Span<byte> row)
    {
        return MemoryMarshal.Cast<byte, ushort>(row);
    }
    /// <summary>Copies the pixel under the centre of each output pixel, in the format of the source.</summary>
    private static RasterImage ResampleNearest(RasterImage source, int width, int height)
    {
        int bits = source.PixelFormat.GetBitsPerPixel();
        int[] columns = new int[width];
        for (int x = 0; x < width; x++)
        {
            columns[x] = ContributionTable.NearestSource(x, source.Width, width);
        }

        var result = RasterImage.Create(width, height, source.PixelFormat);
        try
        {
            int bytes = bits >> 3;
            for (int y = 0; y < height; y++)
            {
                ReadOnlySpan<byte> from = source.GetRowSpan(ContributionTable.NearestSource(y, source.Height, height));
                Span<byte> to = result.GetRowSpan(y);
                if (bits >= 8)
                {
                    for (int x = 0; x < width; x++)
                    {
                        from.Slice(columns[x] * bytes, bytes).CopyTo(to.Slice(x * bytes, bytes));
                    }

                    continue;
                }

                // Sub-byte palette indices, the leftmost pixel in the most significant bits; the new row is cleared.
                int mask = (1 << bits) - 1;
                for (int x = 0; x < width; x++)
                {
                    int sourceBit = columns[x] * bits;
                    int index = (from[sourceBit >> 3] >> (8 - bits - (sourceBit & 7))) & mask;
                    int targetBit = x * bits;
                    to[targetBit >> 3] |= (byte)(index << (8 - bits - (targetBit & 7)));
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

    /// <summary>Gives the result the profile and metadata of the source and the resolution scaled with the pixel count.</summary>
    private static RasterImage Finish(RasterImage source, RasterImage result)
    {
        result.SetDpi(source.DpiX * result.Width / source.Width, source.DpiY * result.Height / source.Height);
        result.SetProfile(source.Profile);
        result.SetMetadata(source.Metadata);
        return result;
    }
}
