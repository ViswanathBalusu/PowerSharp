// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>What the components of a JPEG frame hold (FR-IMG-255).</summary>
internal enum JpegColorTransform
{
    /// <summary>One component: gray samples.</summary>
    Gray,

    /// <summary>Three components: red, green and blue samples as they are.</summary>
    Rgb,

    /// <summary>Three components: luma, blue-difference and red-difference chroma (JFIF, T.871).</summary>
    YCbCr,

    /// <summary>Four components: cyan, magenta, yellow and key; inverted when the stream has an Adobe APP14 segment.</summary>
    Cmyk,

    /// <summary>Four components: YCbCr of the inverted cyan, magenta and yellow, and key (Adobe transform 2).</summary>
    Ycck,
}

/// <summary>
/// Chooses the colour transform of a JPEG frame and converts rows of upsampled component samples to pixels (FR-IMG-255..257, spec 14
/// sections 6.4.6 and 6.4.7).
/// </summary>
/// <remarks>
/// <para>
/// <b>Choice (FR-IMG-255).</b> One component is gray. With three components the Adobe APP14 transform decides (0 = RGB, 1 = YCbCr),
/// else a JFIF APP0 segment (YCbCr), else the component identifiers <c>R</c>, <c>G</c>, <c>B</c> (RGB), else YCbCr. With four components
/// the Adobe transform decides (0 = CMYK, 2 = YCCK), else the frame is CMYK. An Adobe transform that does not fit the component count
/// (2 with three components, 1 or another value with four) is read as YCbCr for three and YCCK for four components, as the reference
/// decoders do, and is reported by the caller. A JFIF segment decides only for three components: JFIF has no four-component form.
/// </para>
/// <para>
/// <b>YCbCr (FR-IMG-256).</b> The full-range BT.601 inverse of T.871 in 16-bit fixed point with arithmetic shifts, as spec 14 section
/// 6.4.6 states it; the products of the table of each chroma sample are exact, so the result does not depend on the order of operations.
/// </para>
/// <para>
/// <b>CMYK and YCCK (FR-IMG-257).</b> The decoder converts the inks (<c>Cmyk32</c>) through the profile of the file when it can. Else the naive
/// conversion of section 6.4.7 applies: <c>R = round(C × K ÷ 255)</c> on the stored values when the stream has an Adobe segment (Adobe
/// writes inverted values), <c>R = round((255 − C)(255 − K) ÷ 255)</c> otherwise, with the rounding of an integer quotient plus one half.
/// YCCK first converts <c>(Y, Cb, Cr)</c> with the YCbCr formulas to <c>(R', G', B')</c> and takes <c>C = 255 − R'</c>, <c>M = 255 − G'</c>,
/// <c>Y = 255 − B'</c> with the stored <c>K</c>, which is then an Adobe-inverted CMYK.
/// </para>
/// </remarks>
internal static class JpegColorConverter
{
    private const int CrToRed = 91_881;
    private const int CbToGreen = -22_554;
    private const int CrToGreen = -46_802;
    private const int CbToBlue = 116_130;
    private const int Half = 32_768;
    private const int Offset = 128;

    // The terms of 6.4.6 for every chroma value. Green is the sum of two products that are shifted together, so its tables are not shifted.
    private static readonly int[] s_redOfCr = BuildTable(CrToRed, Half, shift: true);
    private static readonly int[] s_blueOfCb = BuildTable(CbToBlue, Half, shift: true);
    private static readonly int[] s_greenOfCb = BuildTable(CbToGreen, Half, shift: false);
    private static readonly int[] s_greenOfCr = BuildTable(CrToGreen, 0, shift: false);

    /// <summary>Chooses the colour transform of a frame from the Adobe and JFIF segments, the component identifiers and the component count.</summary>
    /// <param name="frame">The frame header.</param>
    /// <param name="metadata">The metadata of the stream.</param>
    /// <param name="assumed">
    /// What a container states for a stream without an Adobe segment (ISO 32000-2 table 13, <c>/ColorTransform</c>): <see langword="true"/> for
    /// YCbCr or YCCK, <see langword="false"/> for RGB or CMYK, <see langword="null"/> when it states nothing. An Adobe segment wins over it.
    /// </param>
    /// <param name="adobeTransformInvalid">
    /// <see langword="true"/> when the Adobe segment states a transform that does not fit the component count of the frame.
    /// </param>
    /// <returns>The transform.</returns>
    internal static JpegColorTransform Choose(JpegFrame frame, JpegMetadata metadata, bool? assumed, out bool adobeTransformInvalid)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(metadata);
        adobeTransformInvalid = false;
        ReadOnlySpan<JpegComponent> components = frame.Components;
        switch (components.Length)
        {
            case 1:
                return JpegColorTransform.Gray;
            case 3:
                if (metadata.HasAdobe)
                {
                    switch (metadata.AdobeTransform)
                    {
                        case 0:
                            return JpegColorTransform.Rgb;
                        case 1:
                            return JpegColorTransform.YCbCr;
                        default:
                            adobeTransformInvalid = true;
                            return JpegColorTransform.YCbCr;
                    }
                }

                if (assumed is { } threeTransformed)
                {
                    return threeTransformed ? JpegColorTransform.YCbCr : JpegColorTransform.Rgb;
                }

                if (metadata.HasJfif)
                {
                    return JpegColorTransform.YCbCr;
                }

                return components[0].Id == (byte)'R' && components[1].Id == (byte)'G' && components[2].Id == (byte)'B'
                    ? JpegColorTransform.Rgb
                    : JpegColorTransform.YCbCr;
            case 4:
                if (metadata.HasAdobe)
                {
                    switch (metadata.AdobeTransform)
                    {
                        case 0:
                            return JpegColorTransform.Cmyk;
                        case 2:
                            return JpegColorTransform.Ycck;
                        default:
                            adobeTransformInvalid = true;
                            return JpegColorTransform.Ycck;
                    }
                }

                return assumed == true ? JpegColorTransform.Ycck : JpegColorTransform.Cmyk;
            default:
                throw new ArgumentException("A JPEG frame has 1, 3 or 4 components.", nameof(frame));
        }
    }

    /// <summary>
    /// Converts one row of samples, one span per component, to pixels. The pixel format decides what is written: <see cref="PixelFormat.Gray8"/>
    /// (gray frames only), <see cref="PixelFormat.Rgb24"/>, <see cref="PixelFormat.Rgba32"/> (opaque) or <see cref="PixelFormat.Cmyk32"/>
    /// (four-component frames only, as ink amounts: 0 is no ink).
    /// </summary>
    /// <param name="transform">The colour transform of the frame.</param>
    /// <param name="adobe">Whether the stream has an Adobe APP14 segment: CMYK values are then stored inverted.</param>
    /// <param name="first">The samples of the first component of the row.</param>
    /// <param name="second">The second component; empty for gray frames.</param>
    /// <param name="third">The third component; empty for gray frames.</param>
    /// <param name="fourth">The fourth component; empty unless the frame has four.</param>
    /// <param name="format">The pixel format to write.</param>
    /// <param name="destination">Receives the pixels of the row; it holds at least <c>first.Length</c> pixels.</param>
    /// <exception cref="ArgumentException">The format cannot be written for the transform, or a component has fewer samples than the first.</exception>
    internal static void ConvertRow(
        JpegColorTransform transform,
        bool adobe,
        ReadOnlySpan<byte> first,
        ReadOnlySpan<byte> second,
        ReadOnlySpan<byte> third,
        ReadOnlySpan<byte> fourth,
        PixelFormat format,
        Span<byte> destination)
    {
        int width = first.Length;
        switch (transform)
        {
            case JpegColorTransform.Gray:
                ConvertGray(first, format, destination);
                return;
            case JpegColorTransform.Rgb:
                ConvertRgb(first, second[..width], third[..width], format, destination);
                return;
            case JpegColorTransform.YCbCr:
                ConvertYCbCr(first, second[..width], third[..width], format, destination);
                return;
            case JpegColorTransform.Cmyk:
                ConvertCmyk(first, second[..width], third[..width], fourth[..width], adobe, format, destination);
                return;
            case JpegColorTransform.Ycck:
                ConvertYcck(first, second[..width], third[..width], fourth[..width], format, destination);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(transform), transform, "The colour transform is not defined.");
        }
    }

    // 6.4.6: R = Y + ((91881 Cr' + 32768) >> 16), G = Y + ((-22554 Cb' - 46802 Cr' + 32768) >> 16), B = Y + ((116130 Cb' + 32768) >> 16).
    private static void YCbCrToRgb(int y, int cb, int cr, out int red, out int green, out int blue)
    {
        red = Clamp(y + s_redOfCr[cr]);
        green = Clamp(y + ((s_greenOfCb[cb] + s_greenOfCr[cr]) >> 16));
        blue = Clamp(y + s_blueOfCb[cb]);
    }

    private static int[] BuildTable(int factor, int rounding, bool shift)
    {
        int[] table = new int[256];
        for (int value = 0; value < table.Length; value++)
        {
            int product = (factor * (value - Offset)) + rounding;
            table[value] = shift ? product >> 16 : product;
        }

        return table;
    }

    private static int Clamp(int value)
    {
        return value < 0 ? 0 : (value > 255 ? 255 : value);
    }

    // The quotient of an integer product of two samples and 255, rounded to nearest (a tie cannot occur: 255 is odd).
    private static int Divide255(int product)
    {
        return (product + 127) / 255;
    }

    private static int PixelBytes(PixelFormat format, bool allowCmyk)
    {
        return format switch
        {
            PixelFormat.Rgb24 => 3,
            PixelFormat.Rgba32 => 4,
            PixelFormat.Cmyk32 when allowCmyk => 4,
            _ => throw new ArgumentException("The pixel format cannot be written for this colour transform.", nameof(format)),
        };
    }

    private static void ConvertGray(ReadOnlySpan<byte> gray, PixelFormat format, Span<byte> destination)
    {
        if (format == PixelFormat.Gray8)
        {
            gray.CopyTo(destination);
            return;
        }

        int step = PixelBytes(format, allowCmyk: false);
        for (int x = 0; x < gray.Length; x++)
        {
            byte value = gray[x];
            int at = x * step;
            destination[at] = value;
            destination[at + 1] = value;
            destination[at + 2] = value;
            if (step == 4)
            {
                destination[at + 3] = 255;
            }
        }
    }

    private static void ConvertRgb(ReadOnlySpan<byte> red, ReadOnlySpan<byte> green, ReadOnlySpan<byte> blue, PixelFormat format, Span<byte> destination)
    {
        int step = PixelBytes(format, allowCmyk: false);
        for (int x = 0; x < red.Length; x++)
        {
            int at = x * step;
            destination[at] = red[x];
            destination[at + 1] = green[x];
            destination[at + 2] = blue[x];
            if (step == 4)
            {
                destination[at + 3] = 255;
            }
        }
    }

    private static void ConvertYCbCr(ReadOnlySpan<byte> luma, ReadOnlySpan<byte> blueChroma, ReadOnlySpan<byte> redChroma, PixelFormat format, Span<byte> destination)
    {
        int step = PixelBytes(format, allowCmyk: false);
        for (int x = 0; x < luma.Length; x++)
        {
            YCbCrToRgb(luma[x], blueChroma[x], redChroma[x], out int red, out int green, out int blue);
            int at = x * step;
            destination[at] = (byte)red;
            destination[at + 1] = (byte)green;
            destination[at + 2] = (byte)blue;
            if (step == 4)
            {
                destination[at + 3] = 255;
            }
        }
    }

    // 6.4.7. With Adobe the stored values are inverted ink amounts (255 = no ink): R = C K / 255. Without, they are ink amounts.
    private static void ConvertCmyk(
        ReadOnlySpan<byte> cyan,
        ReadOnlySpan<byte> magenta,
        ReadOnlySpan<byte> yellow,
        ReadOnlySpan<byte> key,
        bool adobe,
        PixelFormat format,
        Span<byte> destination)
    {
        int step = PixelBytes(format, allowCmyk: true);
        for (int x = 0; x < cyan.Length; x++)
        {
            int at = x * step;
            int c = cyan[x];
            int m = magenta[x];
            int y = yellow[x];
            int k = key[x];
            if (format == PixelFormat.Cmyk32)
            {
                destination[at] = (byte)(adobe ? 255 - c : c);
                destination[at + 1] = (byte)(adobe ? 255 - m : m);
                destination[at + 2] = (byte)(adobe ? 255 - y : y);
                destination[at + 3] = (byte)(adobe ? 255 - k : k);
                continue;
            }

            if (!adobe)
            {
                c = 255 - c;
                m = 255 - m;
                y = 255 - y;
                k = 255 - k;
            }

            destination[at] = (byte)Divide255(c * k);
            destination[at + 1] = (byte)Divide255(m * k);
            destination[at + 2] = (byte)Divide255(y * k);
            if (step == 4)
            {
                destination[at + 3] = 255;
            }
        }
    }

    // 6.4.7: YCCK is (Y, Cb, Cr) of (R', G', B') with C = 255 - R', M = 255 - G', Y = 255 - B', and the stored K; the result is Adobe-inverted CMYK.
    private static void ConvertYcck(
        ReadOnlySpan<byte> luma,
        ReadOnlySpan<byte> blueChroma,
        ReadOnlySpan<byte> redChroma,
        ReadOnlySpan<byte> key,
        PixelFormat format,
        Span<byte> destination)
    {
        int step = PixelBytes(format, allowCmyk: true);
        for (int x = 0; x < luma.Length; x++)
        {
            YCbCrToRgb(luma[x], blueChroma[x], redChroma[x], out int red, out int green, out int blue);
            int at = x * step;
            int k = key[x];
            if (format == PixelFormat.Cmyk32)
            {
                // C = 255 - R' is the inverted value, so the ink amount is R' itself.
                destination[at] = (byte)red;
                destination[at + 1] = (byte)green;
                destination[at + 2] = (byte)blue;
                destination[at + 3] = (byte)(255 - k);
                continue;
            }

            destination[at] = (byte)Divide255((255 - red) * k);
            destination[at + 1] = (byte)Divide255((255 - green) * k);
            destination[at + 2] = (byte)Divide255((255 - blue) * k);
            if (step == 4)
            {
                destination[at + 3] = 255;
            }
        }
    }
}
