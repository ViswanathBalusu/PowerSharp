// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// The forward DCT of the JPEG encoder (ITU-T T.81 annex A.3.3, FR-IMG-270, NFR-IMG-010): an 8 × 8 transform in integer arithmetic only, so
/// that the coefficients are the same on every platform, and the quantization of the coefficients to the zigzag sequence of the DQT
/// segment (annex A.3.4).
/// </summary>
/// <remarks>
/// <para>
/// The transform is the factorization of Loeffler, Ligtenberg and Moschytz (11 multiplications per 8-point transform) with constants of 13
/// fractional bits, applied to the rows and then to the columns. The two passes scale the output by 8: <see cref="Transform"/> returns
/// <c>8 × F(u, v)</c>, where <c>F</c> is the coefficient that T.81 defines, rounded to an integer. The error against the exact transform
/// is below one unit of <c>F</c>.
/// </para>
/// <para>
/// <see cref="Quantize"/> divides by <c>8 × Q(u, v)</c> and rounds half away from zero, which is the rounding of T.81 A.3.4 up to the
/// precision of the transform. The result is clamped to ±1,023 so that the Huffman symbols of a baseline frame (sizes up to 10) always
/// exist; no 8-bit input reaches that bound after the rounding of a quantizer of 1.
/// </para>
/// </remarks>
internal static class ForwardDct
{
    /// <summary>The number of coefficients of a block.</summary>
    internal const int BlockLength = 64;

    /// <summary>The largest magnitude of a quantized AC coefficient that the encoder writes (size category 10).</summary>
    internal const int MaxCoefficient = 1023;

    private const int ConstantBits = 13;
    private const int PassBits = 2;

    private const int Fix0298631336 = 2446;
    private const int Fix0390180644 = 3196;
    private const int Fix0541196100 = 4433;
    private const int Fix0765366865 = 6270;
    private const int Fix0899976223 = 7373;
    private const int Fix1175875602 = 9633;
    private const int Fix1501321110 = 12299;
    private const int Fix1847759065 = 15137;
    private const int Fix1961570560 = 16069;
    private const int Fix2053119869 = 16819;
    private const int Fix2562915447 = 20995;
    private const int Fix3072711026 = 25172;

    /// <summary>
    /// Transforms a block in place.
    /// </summary>
    /// <param name="block">The 64 level-shifted samples (−128 to 127) in natural order, row by row; it receives <c>8 × F(u, v)</c> in natural order.</param>
    /// <exception cref="ArgumentException"><paramref name="block"/> does not hold 64 values.</exception>
    internal static void Transform(Span<int> block)
    {
        if (block.Length != BlockLength)
        {
            throw new ArgumentException("A block has 64 values.", nameof(block));
        }

        // Pass 1: the rows. The output has PassBits extra fractional bits.
        for (int row = 0; row < 8; row++)
        {
            Span<int> r = block.Slice(row * 8, 8);
            int tmp0 = r[0] + r[7];
            int tmp7 = r[0] - r[7];
            int tmp1 = r[1] + r[6];
            int tmp6 = r[1] - r[6];
            int tmp2 = r[2] + r[5];
            int tmp5 = r[2] - r[5];
            int tmp3 = r[3] + r[4];
            int tmp4 = r[3] - r[4];

            int tmp10 = tmp0 + tmp3;
            int tmp13 = tmp0 - tmp3;
            int tmp11 = tmp1 + tmp2;
            int tmp12 = tmp1 - tmp2;

            r[0] = (tmp10 + tmp11) << PassBits;
            r[4] = (tmp10 - tmp11) << PassBits;

            int z1 = (tmp12 + tmp13) * Fix0541196100;
            r[2] = Descale(z1 + (tmp13 * Fix0765366865), ConstantBits - PassBits);
            r[6] = Descale(z1 - (tmp12 * Fix1847759065), ConstantBits - PassBits);

            Odd(tmp4, tmp5, tmp6, tmp7, ConstantBits - PassBits, out int o7, out int o5, out int o3, out int o1);
            r[7] = o7;
            r[5] = o5;
            r[3] = o3;
            r[1] = o1;
        }

        // Pass 2: the columns. The output is 8 times the coefficient of T.81.
        for (int column = 0; column < 8; column++)
        {
            int tmp0 = block[column] + block[56 + column];
            int tmp7 = block[column] - block[56 + column];
            int tmp1 = block[8 + column] + block[48 + column];
            int tmp6 = block[8 + column] - block[48 + column];
            int tmp2 = block[16 + column] + block[40 + column];
            int tmp5 = block[16 + column] - block[40 + column];
            int tmp3 = block[24 + column] + block[32 + column];
            int tmp4 = block[24 + column] - block[32 + column];

            int tmp10 = tmp0 + tmp3;
            int tmp13 = tmp0 - tmp3;
            int tmp11 = tmp1 + tmp2;
            int tmp12 = tmp1 - tmp2;

            block[column] = Descale(tmp10 + tmp11, PassBits);
            block[32 + column] = Descale(tmp10 - tmp11, PassBits);

            int z1 = (tmp12 + tmp13) * Fix0541196100;
            block[16 + column] = Descale(z1 + (tmp13 * Fix0765366865), ConstantBits + PassBits);
            block[48 + column] = Descale(z1 - (tmp12 * Fix1847759065), ConstantBits + PassBits);

            Odd(tmp4, tmp5, tmp6, tmp7, ConstantBits + PassBits, out int o7, out int o5, out int o3, out int o1);
            block[56 + column] = o7;
            block[40 + column] = o5;
            block[24 + column] = o3;
            block[8 + column] = o1;
        }
    }

    /// <summary>
    /// Quantizes the transformed block and writes it in zigzag order.
    /// </summary>
    /// <param name="transformed">The output of <see cref="Transform"/>, <c>8 × F</c> in natural order.</param>
    /// <param name="quantization">The 64 quantizer values in zigzag order, 1 or more.</param>
    /// <param name="zigzag">Receives the 64 quantized coefficients in zigzag order.</param>
    internal static void Quantize(ReadOnlySpan<int> transformed, ReadOnlySpan<ushort> quantization, Span<short> zigzag)
    {
        ReadOnlySpan<byte> order = JpegZigzag.ToNatural;
        for (int k = 0; k < BlockLength; k++)
        {
            int value = transformed[order[k]];
            int divisor = quantization[k] * 8;
            int half = divisor >> 1;
            int quotient = value >= 0 ? (value + half) / divisor : -((-value + half) / divisor);
            zigzag[k] = (short)quotient;
        }

        // The DC coefficient keeps its full range (the DC table covers sizes up to 11); the AC coefficients are bounded to size 10.
        for (int k = 1; k < BlockLength; k++)
        {
            zigzag[k] = (short)Math.Clamp((int)zigzag[k], -MaxCoefficient, MaxCoefficient);
        }
    }

    // The four odd outputs of one 8-point transform from the differences of the mirrored inputs.
    private static void Odd(int tmp4, int tmp5, int tmp6, int tmp7, int shift, out int out7, out int out5, out int out3, out int out1)
    {
        int z1 = tmp4 + tmp7;
        int z2 = tmp5 + tmp6;
        int z3 = tmp4 + tmp6;
        int z4 = tmp5 + tmp7;
        int z5 = (z3 + z4) * Fix1175875602;

        tmp4 *= Fix0298631336;
        tmp5 *= Fix2053119869;
        tmp6 *= Fix3072711026;
        tmp7 *= Fix1501321110;
        z1 *= -Fix0899976223;
        z2 *= -Fix2562915447;
        z3 *= -Fix1961570560;
        z4 *= -Fix0390180644;

        z3 += z5;
        z4 += z5;

        out7 = Descale(tmp4 + z1 + z3, shift);
        out5 = Descale(tmp5 + z2 + z4, shift);
        out3 = Descale(tmp6 + z2 + z3, shift);
        out1 = Descale(tmp7 + z1 + z4, shift);
    }

    // x / 2^n rounded to the nearest integer, halves up.
    private static int Descale(int x, int n)
    {
        return (x + (1 << (n - 1))) >> n;
    }
}
