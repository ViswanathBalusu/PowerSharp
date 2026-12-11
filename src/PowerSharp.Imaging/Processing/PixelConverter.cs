// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging.Processing;

/// <summary>
/// Converts the rows of a raster image between pixel formats with the integer formulas of spec 14 section 6.11.1 (FR-IMG-580), the same
/// bytes on every machine (TR-IMG-018).
/// </summary>
/// <remarks>
/// <para>
/// <b>Rules.</b> Gray = (77 R + 150 G + 29 B + 128) >> 8. Premultiplied formats hold <c>div255(c × a)</c> and are unpremultiplied with a
/// rounded division (see <see cref="Premultiply"/>); a premultiplied pixel is unpremultiplied before it changes colour model and
/// premultiplied after, but converting one premultiplied format to the other only exchanges red and blue, without any rounding. 8 to 16
/// bits is <c>v × 257</c>, 16 to 8 bits is <c>(v × 255 + 32,767) ÷ 65,535</c>. Gray to colour replicates the sample. A format without
/// alpha takes the straight colour of the source and drops its alpha (use <see cref="AlphaFlatten"/> to composite on a background);
/// a format with alpha gets 255 (65,535) when the source has none. CMYK is the naive model without inversion:
/// <c>R = div255((255 - C) × (255 - K))</c> and likewise G and B; RGB to CMYK is <c>K = 255 - max(R, G, B)</c>,
/// <c>C = ((max - R) × 255 + max ÷ 2) ÷ max</c> and likewise M and Y, and <c>C = M = Y = 0</c> when the maximum is 0 (spec 14 section
/// 6.11.1 does not define this direction; it inverts the naive model of section 6.4.7 exactly). Indexed formats look up the palette.
/// </para>
/// <para>
/// <b>Depth.</b> The colour model changes at the depth of the source and the samples are scaled afterwards, so the gray of an RGB 16-bit
/// pixel is computed from the 16-bit samples before a conversion to <see cref="PixelFormat.Gray8"/> reduces it. The premultiplied and the
/// CMYK formats are 8-bit: from a 16-bit format the samples are reduced to 8 bits first, and to a 16-bit format they are scaled last.
/// </para>
/// <para>
/// <b>Palettes.</b> A palette is a run of four bytes per entry, <c>R, G, B, A</c> with straight alpha. An index beyond the palette is
/// opaque black (FR-IMG-216, FR-IMG-316). An indexed destination takes only indices: <see cref="PixelFormat.Indexed1"/> to
/// <see cref="PixelFormat.Indexed8"/> convert to an indexed format of at least as many bits per pixel, with the same indices; reducing
/// colours to a palette is quantization (FR-IMG-590), not conversion.
/// </para>
/// <para>
/// Row conversion allocates nothing: it works through a few kilobytes of stack in chunks of 256 pixels, with
/// the vector kernels of <see cref="ConvertSimd"/> (128, 256 and 512 bits, by what the hardware accelerates) where they help (FR-IMG-582).
/// </para>
/// </remarks>
public static class PixelConverter
{
    /// <summary>
    /// Tells whether <see cref="ConvertRow"/> converts between two pixel formats: every pair does, except that an indexed destination
    /// needs an indexed source of at most as many bits per pixel (the indices cannot be derived from colours without quantization).
    /// </summary>
    /// <param name="source">The format of the pixels to read.</param>
    /// <param name="destination">The format of the pixels to write.</param>
    /// <returns><see langword="true"/> when the conversion exists.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A format is not a defined value.</exception>
    public static bool CanConvert(PixelFormat source, PixelFormat destination)
    {
        int sourceBits = source.GetBitsPerPixel();
        int destinationBits = destination.GetBitsPerPixel();
        return !IsIndexed(destination) || (IsIndexed(source) && destinationBits >= sourceBits);
    }

    /// <summary>Converts one row of pixels.</summary>
    /// <param name="source">The pixels of the row, <see cref="PixelFormatExtensions.GetRowBytes"/> bytes or more.</param>
    /// <param name="sourceFormat">The format of <paramref name="source"/>.</param>
    /// <param name="destination">Receives the converted pixels, <see cref="PixelFormatExtensions.GetRowBytes"/> bytes or more; only those bytes are written, the unused bits of the last byte of a sub-byte format are zero. It may be the same memory as <paramref name="source"/> when both formats take the same bits per pixel, but must not otherwise overlap it.</param>
    /// <param name="destinationFormat">The format to produce.</param>
    /// <param name="width">The number of pixels of the row; zero or more.</param>
    /// <param name="palette">The colours of an indexed source, four bytes per entry (<c>R, G, B, A</c>, straight alpha); ignored for the other sources.</param>
    /// <param name="reporter">The reporter that receives the diagnostic of a conversion that does not exist, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative, or a format is not a defined value.</exception>
    /// <exception cref="ArgumentException">A buffer is too short, the buffers overlap, or an indexed source has no palette.</exception>
    /// <exception cref="FeatureNotSupportedException">The conversion does not exist (<see cref="CanConvert"/> is <see langword="false"/>); PS1404 is reported first.</exception>
    public static void ConvertRow(
        ReadOnlySpan<byte> source,
        PixelFormat sourceFormat,
        Span<byte> destination,
        PixelFormat destinationFormat,
        int width,
        ReadOnlySpan<byte> palette = default,
        DiagnosticsReporter? reporter = null)
    {
        Convert(source, sourceFormat, destination, destinationFormat, width, palette, reporter, null, SimdLevels.Best);
    }

    /// <summary>Converts an image to another pixel format; the result has the size, resolution, profile and metadata of the source.</summary>
    /// <param name="source">The image to convert; it is not changed.</param>
    /// <param name="format">The pixel format of the result.</param>
    /// <param name="palette">The colours of an indexed source, four bytes per entry (<c>R, G, B, A</c>, straight alpha); ignored for the other sources.</param>
    /// <param name="reporter">The reporter that receives the diagnostic of a conversion that does not exist, or <see langword="null"/> for none.</param>
    /// <returns>A new image that the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">An indexed source has no palette.</exception>
    /// <exception cref="FeatureNotSupportedException">The conversion does not exist (<see cref="CanConvert"/> is <see langword="false"/>); PS1404 is reported first.</exception>
    public static RasterImage Convert(RasterImage source, PixelFormat format, ReadOnlySpan<byte> palette = default, DiagnosticsReporter? reporter = null)
    {
        return ConvertImage(source, format, palette, reporter, null);
    }

    /// <summary>Converts an image, optionally compositing it on a background first (<see cref="AlphaFlatten"/>).</summary>
    internal static RasterImage ConvertImage(RasterImage source, PixelFormat format, ReadOnlySpan<byte> palette, DiagnosticsReporter? reporter, Rgba32? background)
    {
        return ConvertImage(source, format, palette, reporter, background, SimdLevels.Best);
    }

    /// <summary>The conversion of an image with the kernels of one <see cref="SimdLevel"/> (TR-IMG-018).</summary>
    internal static RasterImage ConvertImage(RasterImage source, PixelFormat format, ReadOnlySpan<byte> palette, DiagnosticsReporter? reporter, Rgba32? background, SimdLevel level)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);
        if (!CanConvert(source.PixelFormat, format) || (background is not null && IsIndexed(format)))
        {
            ThrowUnsupported(source.PixelFormat, format, reporter);
        }

        RequirePalette(source.PixelFormat, format, source.Width, palette);
        var result = RasterImage.Create(source.Width, source.Height, format);
        try
        {
            for (int y = 0; y < source.Height; y++)
            {
                Convert(source.GetRowSpan(y), source.PixelFormat, result.GetRowSpan(y), format, source.Width, palette, reporter, background, level);
            }

            result.SetDpi(source.DpiX, source.DpiY);
            result.SetProfile(source.Profile);
            result.SetMetadata(source.Metadata);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The conversion of one row. <paramref name="background"/> composites the straight pixels at 8 bits before they are written;
    /// <paramref name="level"/> is the widest vector width the kernels may use, <see cref="SimdLevel.Scalar"/> for none (TR-IMG-018).
    /// </summary>
    internal static void Convert(
        ReadOnlySpan<byte> source,
        PixelFormat sourceFormat,
        Span<byte> destination,
        PixelFormat destinationFormat,
        int width,
        ReadOnlySpan<byte> palette,
        DiagnosticsReporter? reporter,
        Rgba32? background,
        SimdLevel level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        long sourceRow = sourceFormat.GetRowBytes(width);
        long destinationRow = destinationFormat.GetRowBytes(width);
        if (source.Length < sourceRow)
        {
            throw new ArgumentException("The source row is shorter than its pixels.", nameof(source));
        }

        if (destination.Length < destinationRow)
        {
            throw new ArgumentException("The destination row is shorter than its pixels.", nameof(destination));
        }

        if (!CanConvert(sourceFormat, destinationFormat) || (background is not null && IsIndexed(destinationFormat)))
        {
            ThrowUnsupported(sourceFormat, destinationFormat, reporter);
        }

        if (width == 0)
        {
            return;
        }

        RequirePalette(sourceFormat, destinationFormat, width, palette);
        source = source.Slice(0, (int)sourceRow);
        destination = destination.Slice(0, (int)destinationRow);
        int sourceBits = sourceFormat.GetBitsPerPixel();
        int destinationBits = destinationFormat.GetBitsPerPixel();
        if (source.Overlaps(destination, out int offset) && (offset != 0 || sourceBits != destinationBits))
        {
            throw new ArgumentException("The destination overlaps the source other than exactly.", nameof(destination));
        }

        bool flatten = background is not null;
        if (!flatten)
        {
            if (sourceFormat == destinationFormat)
            {
                source.CopyTo(destination);
                return;
            }

            if (IsPremultiplied(sourceFormat) && IsPremultiplied(destinationFormat))
            {
                PixelKernels.SwapRedBlue(source, destination, level);
                return;
            }

            if (sourceFormat == PixelFormat.Rgba32 && IsPremultiplied(destinationFormat))
            {
                PixelKernels.PremultiplyRgba(source, destination, destinationFormat == PixelFormat.Bgra32Premultiplied, level);
                return;
            }

            if (IsPremultiplied(sourceFormat) && destinationFormat == PixelFormat.Rgba32)
            {
                PixelKernels.UnpremultiplyRgba(source, destination, sourceFormat == PixelFormat.Bgra32Premultiplied, level);
                return;
            }
        }

        Rgba32 flat = background ?? default;
        bool sourceWide = IsWide(sourceFormat);
        bool destinationWide = IsWide(destinationFormat);
        bool destinationGray = IsGray(destinationFormat);
        bool indexed = IsIndexed(sourceFormat);
        Span<byte> rgba = stackalloc byte[PixelKernels.ChunkPixels * 4];
        Span<ushort> wide = (sourceWide || destinationWide) ? stackalloc ushort[PixelKernels.ChunkPixels * 4] : default;
        Span<byte> indices = indexed ? stackalloc byte[PixelKernels.ChunkPixels] : default;
        for (int first = 0; first < width; first += PixelKernels.ChunkPixels)
        {
            int count = Math.Min(PixelKernels.ChunkPixels, width - first);
            ReadOnlySpan<byte> from = source.Slice((int)(((long)first * sourceBits) >> 3));
            Span<byte> to = destination.Slice((int)(((long)first * destinationBits) >> 3));
            if (IsIndexed(destinationFormat))
            {
                UnpackIndices(from, sourceBits, indices, count);
                PackIndices(indices, to, destinationBits, count);
                continue;
            }

            if (sourceWide && destinationWide && !flatten)
            {
                Unpack16(from, sourceFormat, wide, count);
                Pack16(wide, to, destinationFormat, count);
                continue;
            }

            if (sourceWide)
            {
                Unpack16(from, sourceFormat, wide, count);
                if (!flatten && destinationGray)
                {
                    PixelKernels.GrayReplaceWide(wide, count);
                }

                PixelKernels.Narrow(wide, rgba, 4 * count, level);
            }
            else
            {
                Unpack8(from, sourceFormat, rgba, indices, count, palette, level);
            }

            if (flatten)
            {
                PixelKernels.FlattenRgba(rgba, count, flat.R, flat.G, flat.B, flat.A, level);
            }

            if (destinationWide)
            {
                if (destinationGray)
                {
                    PixelKernels.GrayReplaceRgba(rgba, count, level);
                }

                PixelKernels.Widen(rgba, wide, 4 * count, level);
                Pack16(wide, to, destinationFormat, count);
            }
            else
            {
                Pack8(rgba, to, destinationFormat, count, level);
            }
        }
    }

    /// <summary>Tells whether a format holds palette indices.</summary>
    internal static bool IsIndexed(PixelFormat format)
    {
        return format is PixelFormat.Indexed1 or PixelFormat.Indexed2 or PixelFormat.Indexed4 or PixelFormat.Indexed8;
    }

    private static bool IsPremultiplied(PixelFormat format)
    {
        return format is PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied;
    }

    private static bool IsWide(PixelFormat format)
    {
        return format is PixelFormat.Gray16 or PixelFormat.Rgb48 or PixelFormat.Rgba64;
    }

    private static bool IsGray(PixelFormat format)
    {
        return format is PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.GrayAlpha16;
    }

    private static void RequirePalette(PixelFormat sourceFormat, PixelFormat destinationFormat, int width, ReadOnlySpan<byte> palette)
    {
        if (width > 0 && IsIndexed(sourceFormat) && !IsIndexed(destinationFormat) && palette.Length < 4)
        {
            throw new ArgumentException("A row of palette indices needs a palette of at least one entry.", nameof(palette));
        }
    }

    [DoesNotReturn]
    private static void ThrowUnsupported(PixelFormat sourceFormat, PixelFormat destinationFormat, DiagnosticsReporter? reporter)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
        string message = "Converting " + sourceFormat + " pixels to " + destinationFormat + " needs quantization; only indices convert to an indexed format.";
        (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(descriptor, new FeatureNotSupportedException(descriptor.Code, message));
    }

    // ------------------------------------------------------------------ unpacking to the pivots

    private static void Unpack8(ReadOnlySpan<byte> source, PixelFormat format, Span<byte> rgba, Span<byte> indices, int count, ReadOnlySpan<byte> palette, SimdLevel level)
    {
        switch (format)
        {
            case PixelFormat.Rgba32:
                source.Slice(0, 4 * count).CopyTo(rgba);
                break;
            case PixelFormat.Rgba32Premultiplied:
                PixelKernels.UnpremultiplyRgba(source.Slice(0, 4 * count), rgba, false, level);
                break;
            case PixelFormat.Bgra32Premultiplied:
                PixelKernels.UnpremultiplyRgba(source.Slice(0, 4 * count), rgba, true, level);
                break;
            case PixelFormat.Rgb24:
                PixelKernels.Rgb24ToRgba(source, rgba, count, level);
                break;
            case PixelFormat.Gray8:
                for (int i = 0; i < count; i++)
                {
                    byte gray = source[i];
                    rgba[4 * i] = gray;
                    rgba[(4 * i) + 1] = gray;
                    rgba[(4 * i) + 2] = gray;
                    rgba[(4 * i) + 3] = 255;
                }

                break;
            case PixelFormat.GrayAlpha16:
                for (int i = 0; i < count; i++)
                {
                    byte gray = source[2 * i];
                    rgba[4 * i] = gray;
                    rgba[(4 * i) + 1] = gray;
                    rgba[(4 * i) + 2] = gray;
                    rgba[(4 * i) + 3] = source[(2 * i) + 1];
                }

                break;
            case PixelFormat.Cmyk32:
                for (int i = 0; i < count; i++)
                {
                    int key = source[(4 * i) + 3];
                    rgba[4 * i] = (byte)PixelKernels.CmykToChannel(source[4 * i], key);
                    rgba[(4 * i) + 1] = (byte)PixelKernels.CmykToChannel(source[(4 * i) + 1], key);
                    rgba[(4 * i) + 2] = (byte)PixelKernels.CmykToChannel(source[(4 * i) + 2], key);
                    rgba[(4 * i) + 3] = 255;
                }

                break;
            default:
                UnpackIndices(source, format.GetBitsPerPixel(), indices, count);
                int entries = palette.Length / 4;
                for (int i = 0; i < count; i++)
                {
                    int index = indices[i];
                    if (index < entries)
                    {
                        palette.Slice(4 * index, 4).CopyTo(rgba.Slice(4 * i, 4));
                    }
                    else
                    {
                        rgba[4 * i] = 0;
                        rgba[(4 * i) + 1] = 0;
                        rgba[(4 * i) + 2] = 0;
                        rgba[(4 * i) + 3] = 255;
                    }
                }

                break;
        }
    }

    private static void Unpack16(ReadOnlySpan<byte> source, PixelFormat format, Span<ushort> wide, int count)
    {
        switch (format)
        {
            case PixelFormat.Rgba64:
                PixelKernels.LoadWords(source, wide, 4 * count);
                break;
            case PixelFormat.Rgb48:
                PixelKernels.LoadWords(source, wide.Slice(0, 3 * count), 3 * count);
                for (int i = count - 1; i >= 0; i--)
                {
                    wide[(4 * i) + 3] = ushort.MaxValue;
                    wide[(4 * i) + 2] = wide[(3 * i) + 2];
                    wide[(4 * i) + 1] = wide[(3 * i) + 1];
                    wide[4 * i] = wide[3 * i];
                }

                break;
            default:
                PixelKernels.LoadWords(source, wide.Slice(0, count), count);
                for (int i = count - 1; i >= 0; i--)
                {
                    ushort gray = wide[i];
                    wide[4 * i] = gray;
                    wide[(4 * i) + 1] = gray;
                    wide[(4 * i) + 2] = gray;
                    wide[(4 * i) + 3] = ushort.MaxValue;
                }

                break;
        }
    }

    // ------------------------------------------------------------------ packing from the pivots

    private static void Pack8(ReadOnlySpan<byte> rgba, Span<byte> destination, PixelFormat format, int count, SimdLevel level)
    {
        switch (format)
        {
            case PixelFormat.Rgba32:
                rgba.Slice(0, 4 * count).CopyTo(destination);
                break;
            case PixelFormat.Rgba32Premultiplied:
                PixelKernels.PremultiplyRgba(rgba.Slice(0, 4 * count), destination, false, level);
                break;
            case PixelFormat.Bgra32Premultiplied:
                PixelKernels.PremultiplyRgba(rgba.Slice(0, 4 * count), destination, true, level);
                break;
            case PixelFormat.Rgb24:
                PixelKernels.RgbaToRgb24(rgba, destination, count, level);
                break;
            case PixelFormat.Gray8:
                PixelKernels.GrayFromRgba(rgba, destination, count, level);
                break;
            case PixelFormat.GrayAlpha16:
                PixelKernels.GrayAlphaFromRgba(rgba, destination, count, level);
                break;
            case PixelFormat.Cmyk32:
                for (int i = 0; i < count; i++)
                {
                    int red = rgba[4 * i];
                    int green = rgba[(4 * i) + 1];
                    int blue = rgba[(4 * i) + 2];
                    int max = Math.Max(red, Math.Max(green, blue));
                    if (max == 0)
                    {
                        destination[4 * i] = 0;
                        destination[(4 * i) + 1] = 0;
                        destination[(4 * i) + 2] = 0;
                    }
                    else
                    {
                        destination[4 * i] = (byte)((((max - red) * 255) + (max >> 1)) / max);
                        destination[(4 * i) + 1] = (byte)((((max - green) * 255) + (max >> 1)) / max);
                        destination[(4 * i) + 2] = (byte)((((max - blue) * 255) + (max >> 1)) / max);
                    }

                    destination[(4 * i) + 3] = (byte)(255 - max);
                }

                break;
            default:
                throw new InvalidOperationException("The pixel format is not an 8-bit colour format.");
        }
    }

    private static void Pack16(ReadOnlySpan<ushort> wide, Span<byte> destination, PixelFormat format, int count)
    {
        switch (format)
        {
            case PixelFormat.Rgba64:
                PixelKernels.StoreWords(wide, destination, 4 * count);
                break;
            case PixelFormat.Rgb48:
                for (int i = 0; i < count; i++)
                {
                    WriteWord(destination, 3 * i, wide[4 * i]);
                    WriteWord(destination, (3 * i) + 1, wide[(4 * i) + 1]);
                    WriteWord(destination, (3 * i) + 2, wide[(4 * i) + 2]);
                }

                break;
            case PixelFormat.Gray16:
                for (int i = 0; i < count; i++)
                {
                    WriteWord(destination, i, (ushort)PixelKernels.Gray(wide[4 * i], wide[(4 * i) + 1], wide[(4 * i) + 2]));
                }

                break;
            default:
                throw new InvalidOperationException("The pixel format is not a 16-bit format.");
        }
    }

    private static void WriteWord(Span<byte> destination, int index, ushort value)
    {
        destination[2 * index] = (byte)value;
        destination[(2 * index) + 1] = (byte)(value >> 8);
    }

    // ------------------------------------------------------------------ palette indices

    /// <summary>Unpacks 1, 2, 4 or 8 bit indices, the leftmost pixel in the most significant bits of a byte.</summary>
    private static void UnpackIndices(ReadOnlySpan<byte> source, int bits, Span<byte> indices, int count)
    {
        if (bits == 8)
        {
            source.Slice(0, count).CopyTo(indices);
            return;
        }

        int mask = (1 << bits) - 1;
        int perByte = 8 / bits;
        for (int i = 0; i < count; i++)
        {
            int shift = 8 - bits - (bits * (i % perByte));
            indices[i] = (byte)((source[i / perByte] >> shift) & mask);
        }
    }

    /// <summary>Packs indices to 1, 2, 4 or 8 bits, zero in the unused bits of the last byte.</summary>
    private static void PackIndices(ReadOnlySpan<byte> indices, Span<byte> destination, int bits, int count)
    {
        if (bits == 8)
        {
            indices.Slice(0, count).CopyTo(destination);
            return;
        }

        int perByte = 8 / bits;
        int bytes = (count + perByte - 1) / perByte;
        destination.Slice(0, bytes).Clear();
        int mask = (1 << bits) - 1;
        for (int i = 0; i < count; i++)
        {
            int shift = 8 - bits - (bits * (i % perByte));
            destination[i / perByte] |= (byte)((indices[i] & mask) << shift);
        }
    }
}
