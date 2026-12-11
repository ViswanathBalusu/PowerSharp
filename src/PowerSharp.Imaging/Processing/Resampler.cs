// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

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
    private const int IntermediateMaximum = 255 << IntermediateBits;

    /// <summary>The fractional bits of the 16-bit intermediate (value × 128).</summary>
    private const int IntermediateBits = 7;

    /// <summary>The shift of the horizontal pass: the weight bits less the intermediate bits.</summary>
    private const int HorizontalShift = ContributionTable.WeightBits - IntermediateBits;

    /// <summary>The shift of the vertical pass: the weight bits and the intermediate bits.</summary>
    private const int VerticalShift = ContributionTable.WeightBits + IntermediateBits;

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
        return Resample(source, width, height, filter, palette, allowVector: true);
    }

    /// <summary>The resampling with the scalar kernels only, or with the vector kernels where the hardware has them (TR-IMG-018).</summary>
    internal static RasterImage Resample(RasterImage source, int width, int height, ResampleFilter filter, ReadOnlySpan<byte> palette, bool allowVector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        _ = ResampleKernels.GetDoubledRadius(filter);
        PixelFormat sourceFormat = source.PixelFormat;
        if (filter == ResampleFilter.Nearest)
        {
            return Finish(source, ResampleNearest(source, width, height));
        }

        var columns = ContributionTable.Create(filter, source.Width, width);
        var rows = ContributionTable.Create(filter, source.Height, height);
        if (columns.IsIdentity && rows.IsIdentity)
        {
            return Finish(source, ResampleNearest(source, width, height));
        }

        if (PixelConverter.IsIndexed(sourceFormat) && palette.Length < 4)
        {
            throw new ArgumentException("A filtered resampling of palette indices needs a palette of at least one entry.", nameof(palette));
        }

        PixelFormat format = PixelConverter.IsIndexed(sourceFormat) ? PixelFormat.Rgba32 : sourceFormat;
        int firstRow = rows.FirstSource;

        // The scratch rows are images too, so that their bytes count against the memory budget like the result; once the intermediate
        // rows (8 bytes per pixel) exist, the 4 × width sums and bytes fit in arrays.
        var intermediate = RasterImage.Create(width, rows.EndSource - firstRow, PixelFormat.Rgba64);
        RasterImage? sourceRow = null;
        RasterImage? result = null;
        byte[] outputRow = ArrayPool<byte>.Shared.Rent(4 * width);
        int[] sums = ArrayPool<int>.Shared.Rent(4 * width);
        try
        {
            sourceRow = RasterImage.Create(source.Width, 1, PixelFormat.Rgba32Premultiplied);
            Span<byte> premultiplied = sourceRow.GetRowSpan(0);
            for (int y = firstRow; y < rows.EndSource; y++)
            {
                PixelConverter.Convert(source.GetRowSpan(y), sourceFormat, premultiplied, PixelFormat.Rgba32Premultiplied, source.Width, palette, null, null, allowVector);
                HorizontalPass(premultiplied, Words(intermediate.GetRowSpan(y - firstRow)), columns, allowVector);
            }

            result = RasterImage.Create(width, height, format);
            Span<int> accumulator = sums.AsSpan(0, 4 * width);
            Span<byte> output = outputRow.AsSpan(0, 4 * width);
            bool direct = format == PixelFormat.Rgba32Premultiplied;
            for (int y = 0; y < height; y++)
            {
                int start = rows.GetStart(y) - firstRow;
                ReadOnlySpan<int> weights = rows.GetWeights(y);
                accumulator.Clear();
                for (int k = 0; k < weights.Length; k++)
                {
                    Accumulate(Words(intermediate.GetRowSpan(start + k)), weights[k], accumulator, allowVector);
                }

                Span<byte> target = direct ? result.GetRowSpan(y) : output;
                RoundRow(accumulator, target, allowVector);
                if (!direct)
                {
                    PixelConverter.Convert(output, PixelFormat.Rgba32Premultiplied, result.GetRowSpan(y), format, width, default, null, null, allowVector);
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
            ArrayPool<int>.Shared.Return(sums);
            ArrayPool<byte>.Shared.Return(outputRow);
        }
    }

    /// <summary>
    /// The horizontal pass of one row: premultiplied <c>R, G, B, A</c> bytes, <see cref="ContributionTable.SourceLength"/> pixels, to
    /// 16-bit intermediates (value × 128), <see cref="ContributionTable.Length"/> pixels.
    /// </summary>
    internal static void HorizontalPass(ReadOnlySpan<byte> source, Span<ushort> destination, ContributionTable table, bool allowVector)
    {
        if (source.Length < 4L * table.SourceLength || destination.Length < 4L * table.Length)
        {
            throw new ArgumentException("A row is shorter than the pixels of its table.", nameof(source));
        }

        int x = 0;
        if (allowVector && Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            ref byte src = ref MemoryMarshal.GetReference(source);
            ref ushort dst = ref MemoryMarshal.GetReference(destination);
            var bias = Vector128.Create(1 << (HorizontalShift - 1));
            var maximum = Vector128.Create(IntermediateMaximum);
            for (; x < table.Length; x++)
            {
                ref byte first = ref Unsafe.Add(ref src, 4 * table.GetStart(x));
                ReadOnlySpan<int> weights = table.GetWeights(x);
                Vector128<int> sum = Vector128<int>.Zero;
                for (int k = 0; k < weights.Length; k++)
                {
                    uint pixel = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref first, 4 * k));
                    Vector128<int> samples = Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalarUnsafe(pixel).AsByte())).AsInt32();
                    sum += samples * Vector128.Create(weights[k]);
                }

                var value = Vector128.Min(Vector128.Max((sum + bias) >> HorizontalShift, Vector128<int>.Zero), maximum);
                ulong packed = Vector128.Narrow(value, value).AsUInt64().ToScalar();
                Unsafe.WriteUnaligned(ref Unsafe.As<ushort, byte>(ref Unsafe.Add(ref dst, 4 * x)), packed);
            }
        }

        for (; x < table.Length; x++)
        {
            int start = 4 * table.GetStart(x);
            ReadOnlySpan<int> weights = table.GetWeights(x);
            int red = 0;
            int green = 0;
            int blue = 0;
            int alpha = 0;
            for (int k = 0; k < weights.Length; k++)
            {
                int weight = weights[k];
                int index = start + (4 * k);
                red += weight * source[index];
                green += weight * source[index + 1];
                blue += weight * source[index + 2];
                alpha += weight * source[index + 3];
            }

            destination[4 * x] = ToIntermediate(red);
            destination[(4 * x) + 1] = ToIntermediate(green);
            destination[(4 * x) + 2] = ToIntermediate(blue);
            destination[(4 * x) + 3] = ToIntermediate(alpha);
        }
    }

    /// <summary>Adds one weighted row of intermediates to the sums of the vertical pass.</summary>
    internal static void Accumulate(ReadOnlySpan<ushort> row, int weight, Span<int> sums, bool allowVector)
    {
        int length = sums.Length;
        if (row.Length < length)
        {
            throw new ArgumentException("The row is shorter than the sums.", nameof(row));
        }

        int i = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref ushort src = ref MemoryMarshal.GetReference(row);
            ref int dst = ref MemoryMarshal.GetReference(sums);
            var factor = Vector128.Create(weight);
            for (; i <= length - 8; i += 8)
            {
                (Vector128<uint> low, Vector128<uint> high) = Vector128.Widen(Vector128.LoadUnsafe(ref src, (nuint)i));
                (Vector128.LoadUnsafe(ref dst, (nuint)i) + (low.AsInt32() * factor)).StoreUnsafe(ref dst, (nuint)i);
                (Vector128.LoadUnsafe(ref dst, (nuint)(i + 4)) + (high.AsInt32() * factor)).StoreUnsafe(ref dst, (nuint)(i + 4));
            }
        }

        for (; i < length; i++)
        {
            sums[i] += weight * row[i];
        }
    }

    /// <summary>
    /// Rounds the sums of the vertical pass to premultiplied bytes: <c>(Σ + 2^20) >> 21</c> clamped to 0..255, then each colour sample
    /// lowered to the alpha of its pixel.
    /// </summary>
    internal static void RoundRow(ReadOnlySpan<int> sums, Span<byte> destination, bool allowVector)
    {
        int length = sums.Length;
        if ((length & 3) != 0 || destination.Length < length)
        {
            throw new ArgumentException("The sums are not whole pixels or the destination is shorter.", nameof(destination));
        }

        int i = 0;
        if (allowVector && Vector128.IsHardwareAccelerated)
        {
            ref int src = ref MemoryMarshal.GetReference(sums);
            ref byte dst = ref MemoryMarshal.GetReference(destination);
            var bias = Vector128.Create(1 << (VerticalShift - 1));
            var maximum = Vector128.Create(255);
            var alphaIndices = Vector128.Create((byte)3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15);
            for (; i <= length - 16; i += 16)
            {
                Vector128<uint> a = RoundLanes(Vector128.LoadUnsafe(ref src, (nuint)i), bias, maximum);
                Vector128<uint> b = RoundLanes(Vector128.LoadUnsafe(ref src, (nuint)(i + 4)), bias, maximum);
                Vector128<uint> c = RoundLanes(Vector128.LoadUnsafe(ref src, (nuint)(i + 8)), bias, maximum);
                Vector128<uint> d = RoundLanes(Vector128.LoadUnsafe(ref src, (nuint)(i + 12)), bias, maximum);
                var bytes = Vector128.Narrow(Vector128.Narrow(a, b), Vector128.Narrow(c, d));
                Vector128.Min(bytes, Vector128.Shuffle(bytes, alphaIndices)).StoreUnsafe(ref dst, (nuint)i);
            }
        }

        for (; i < length; i += 4)
        {
            int alpha = ToByte(sums[i + 3]);
            destination[i] = (byte)Math.Min(ToByte(sums[i]), alpha);
            destination[i + 1] = (byte)Math.Min(ToByte(sums[i + 1]), alpha);
            destination[i + 2] = (byte)Math.Min(ToByte(sums[i + 2]), alpha);
            destination[i + 3] = (byte)alpha;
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> RoundLanes(Vector128<int> sums, Vector128<int> bias, Vector128<int> maximum)
    {
        return Vector128.Min(Vector128.Max((sums + bias) >> VerticalShift, Vector128<int>.Zero), maximum).AsUInt32();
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
