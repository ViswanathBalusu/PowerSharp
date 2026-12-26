// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;

namespace PowerSharp.Rendering.Raster.Compositing;

/// <summary>
/// The pixel kernels of the span compositor (spec 25 section 6.4, FR-RAS-046, RR-RAS-003, RR-RAS-012): a solid fill, source-over of one
/// constant colour, source-over of a row of colours, and the products of values with a coverage and with a mask, each in a scalar form and in
/// forms for vectors of 128, 256 and 512 bits that give the same bytes for every input. This part holds the scalar kernels, which are also what the vector kernels use for the
/// pixels that do not fill a whole vector.
/// </summary>
/// <remarks>
/// <para>
/// A kernel works on whole pixels: <c>destination</c> holds premultiplied RGBA8 pixels, 4 bytes each, and a trailing partial pixel is
/// ignored. Source-over is <c>d = s' + div255(d × (255 − α(s')))</c> on every channel, where s' is the source after the coverage was
/// applied, s' = div255(s × coverage) (spec 25 section 6.4). For valid premultiplied pixels the sum is at most 255; an invalid pixel (a
/// colour channel above its alpha) saturates at 255 on every path, so that the paths agree on every input. All products are at most
/// 255 × 255, so the vector kernels compute them in 16-bit lanes.
/// </para>
/// </remarks>
internal static partial class SpanKernels
{
    /// <summary>Sets every pixel of <paramref name="destination"/> to one colour.</summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="red">The premultiplied red.</param>
    /// <param name="green">The premultiplied green.</param>
    /// <param name="blue">The premultiplied blue.</param>
    /// <param name="alpha">The alpha.</param>
    internal static void FillScalar(Span<byte> destination, byte red, byte green, byte blue, byte alpha)
    {
        int length = destination.Length & ~3;
        for (int i = 0; i < length; i += 4)
        {
            destination[i] = red;
            destination[i + 1] = green;
            destination[i + 2] = blue;
            destination[i + 3] = alpha;
        }
    }

    /// <summary>Composites one constant premultiplied colour source-over onto <paramref name="destination"/>.</summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="red">The premultiplied red of the source, coverage already applied.</param>
    /// <param name="green">The premultiplied green of the source.</param>
    /// <param name="blue">The premultiplied blue of the source.</param>
    /// <param name="alpha">The alpha of the source.</param>
    internal static void SourceOverSolidScalar(Span<byte> destination, byte red, byte green, byte blue, byte alpha)
    {
        int length = destination.Length & ~3;
        int inverse = 255 - alpha;
        for (int i = 0; i < length; i += 4)
        {
            destination[i] = Saturate(red + Div255.Divide(destination[i] * inverse));
            destination[i + 1] = Saturate(green + Div255.Divide(destination[i + 1] * inverse));
            destination[i + 2] = Saturate(blue + Div255.Divide(destination[i + 2] * inverse));
            destination[i + 3] = Saturate(alpha + Div255.Divide(destination[i + 3] * inverse));
        }
    }

    /// <summary>
    /// Composites a row of premultiplied colours source-over onto <paramref name="destination"/>, each source pixel first multiplied by
    /// a constant coverage.
    /// </summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="source">The source pixels; at least as many as <paramref name="destination"/> holds (the shorter length counts).</param>
    /// <param name="coverage">The 8-bit coverage of the run; 255 leaves the source as it is.</param>
    internal static void SourceOverRowScalar(Span<byte> destination, ReadOnlySpan<byte> source, byte coverage)
    {
        int length = Math.Min(destination.Length, source.Length) & ~3;
        for (int i = 0; i < length; i += 4)
        {
            int red = source[i];
            int green = source[i + 1];
            int blue = source[i + 2];
            int alpha = source[i + 3];
            if (coverage != 255)
            {
                red = Div255.Divide(red * coverage);
                green = Div255.Divide(green * coverage);
                blue = Div255.Divide(blue * coverage);
                alpha = Div255.Divide(alpha * coverage);
            }

            int inverse = 255 - alpha;
            destination[i] = Saturate(red + Div255.Divide(destination[i] * inverse));
            destination[i + 1] = Saturate(green + Div255.Divide(destination[i + 1] * inverse));
            destination[i + 2] = Saturate(blue + Div255.Divide(destination[i + 2] * inverse));
            destination[i + 3] = Saturate(alpha + Div255.Divide(destination[i + 3] * inverse));
        }
    }

    /// <summary>Multiplies values by a coverage: v = div255(v × coverage).</summary>
    /// <param name="values">The values, which receive the products.</param>
    /// <param name="coverage">The 8-bit coverage.</param>
    internal static void MultiplyScalar(Span<byte> values, byte coverage)
    {
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = Div255.Multiply(values[i], coverage);
        }
    }

    /// <summary>Multiplies every channel of pixels by the value that a mask has for the pixel: d = div255(d × mask).</summary>
    /// <param name="destination">The pixels, 4 bytes each.</param>
    /// <param name="mask">The mask, one byte per pixel; at least as many as <paramref name="destination"/> has pixels (the shorter length counts).</param>
    internal static void MultiplyMaskScalar(Span<byte> destination, ReadOnlySpan<byte> mask)
    {
        int count = Math.Min(destination.Length / 4, mask.Length);
        for (int i = 0; i < count; i++)
        {
            Span<byte> pixel = destination.Slice(i * 4, 4);
            byte value = mask[i];
            pixel[0] = Div255.Multiply(pixel[0], value);
            pixel[1] = Div255.Multiply(pixel[1], value);
            pixel[2] = Div255.Multiply(pixel[2], value);
            pixel[3] = Div255.Multiply(pixel[3], value);
        }
    }

    /// <summary>Packs a pixel into the 32-bit word whose bytes in memory are red, green, blue, alpha, whatever the byte order of the machine.</summary>
    /// <param name="red">The red.</param>
    /// <param name="green">The green.</param>
    /// <param name="blue">The blue.</param>
    /// <param name="alpha">The alpha.</param>
    /// <returns>The word to store with a native-endian 32-bit write.</returns>
    internal static uint Pack(byte red, byte green, byte blue, byte alpha)
    {
        return BitConverter.IsLittleEndian
            ? red | ((uint)green << 8) | ((uint)blue << 16) | ((uint)alpha << 24)
            : ((uint)red << 24) | ((uint)green << 16) | ((uint)blue << 8) | alpha;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte Saturate(int value)
    {
        return value > 255 ? (byte)255 : (byte)value;
    }
}
