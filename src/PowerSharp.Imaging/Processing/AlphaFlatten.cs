// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging.Processing;

/// <summary>
/// Composites pixels with alpha onto a background with source-over in gamma-encoded sRGB, that is on the stored values and without
/// linearization (spec 14 section 6.11.1, FR-IMG-584).
/// </summary>
/// <remarks>
/// <para>
/// The composite works on straight 8-bit pixels. For an opaque background the result is
/// <c>c = div255(c_s × a + c_b × (255 - a))</c>, which is the source colour at alpha 255 and the background colour at alpha 0, and
/// its alpha is 255. A translucent background composites in premultiplied form: <c>a_o = a + div255(a_b × (255 - a))</c>,
/// <c>c' = div255(c_s × a) + div255(div255(c_b × a_b) × (255 - a))</c> and the result is unpremultiplied by <c>a_o</c>.
/// </para>
/// <para>
/// A 16-bit source is reduced to 8 bits first and a 16-bit destination receives the 8-bit result scaled by 257, the same rule as in
/// <see cref="PixelConverter"/>. A destination without alpha keeps the composited colour; one with alpha gets <c>a_o</c>.
/// </para>
/// </remarks>
public static class AlphaFlatten
{
    /// <summary>Composites one row of pixels onto a background and converts the result to a pixel format.</summary>
    /// <param name="source">The pixels of the row, <see cref="PixelFormatExtensions.GetRowBytes"/> bytes or more.</param>
    /// <param name="sourceFormat">The format of <paramref name="source"/>.</param>
    /// <param name="destination">Receives the composited pixels, <see cref="PixelFormatExtensions.GetRowBytes"/> bytes or more. It may be the same memory as <paramref name="source"/> when both formats take the same bits per pixel, but must not otherwise overlap it.</param>
    /// <param name="destinationFormat">The format to produce; not an indexed format.</param>
    /// <param name="width">The number of pixels of the row; zero or more.</param>
    /// <param name="background">The colour behind the pixels, with straight alpha.</param>
    /// <param name="palette">The colours of an indexed source, four bytes per entry (<c>R, G, B, A</c>, straight alpha); ignored for the other sources.</param>
    /// <param name="reporter">The reporter that receives the diagnostic of a conversion that does not exist, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative, or a format is not a defined value.</exception>
    /// <exception cref="ArgumentException">A buffer is too short, the buffers overlap, or an indexed source has no palette.</exception>
    /// <exception cref="FeatureNotSupportedException"><paramref name="destinationFormat"/> is an indexed format, which needs quantization; PS1404 is reported first.</exception>
    public static void FlattenRow(
        ReadOnlySpan<byte> source,
        PixelFormat sourceFormat,
        Span<byte> destination,
        PixelFormat destinationFormat,
        int width,
        Rgba32 background,
        ReadOnlySpan<byte> palette = default,
        DiagnosticsReporter? reporter = null)
    {
        Flatten(source, sourceFormat, destination, destinationFormat, width, background, palette, reporter, SimdLevels.Best);
    }

    /// <summary>Composites an image onto a background and converts the result to a pixel format; the result has the size, resolution, profile and metadata of the source.</summary>
    /// <param name="source">The image to composite; it is not changed.</param>
    /// <param name="destinationFormat">The pixel format of the result; not an indexed format.</param>
    /// <param name="background">The colour behind the pixels, with straight alpha.</param>
    /// <param name="palette">The colours of an indexed source, four bytes per entry (<c>R, G, B, A</c>, straight alpha); ignored for the other sources.</param>
    /// <param name="reporter">The reporter that receives the diagnostic of a conversion that does not exist, or <see langword="null"/> for none.</param>
    /// <returns>A new image that the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="destinationFormat"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">An indexed source has no palette.</exception>
    /// <exception cref="FeatureNotSupportedException"><paramref name="destinationFormat"/> is an indexed format, which needs quantization; PS1404 is reported first.</exception>
    public static RasterImage Flatten(RasterImage source, PixelFormat destinationFormat, Rgba32 background, ReadOnlySpan<byte> palette = default, DiagnosticsReporter? reporter = null)
    {
        return PixelConverter.ConvertImage(source, destinationFormat, palette, reporter, background);
    }

    /// <summary>The flattening of one row with the kernels of one vector width (TR-IMG-018).</summary>
    internal static void Flatten(
        ReadOnlySpan<byte> source,
        PixelFormat sourceFormat,
        Span<byte> destination,
        PixelFormat destinationFormat,
        int width,
        Rgba32 background,
        ReadOnlySpan<byte> palette,
        DiagnosticsReporter? reporter,
        SimdLevel level)
    {
        PixelConverter.Convert(source, sourceFormat, destination, destinationFormat, width, palette, reporter, background, level);
    }
}
