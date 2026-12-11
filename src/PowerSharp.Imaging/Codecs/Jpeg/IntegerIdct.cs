// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.Intrinsics;
using PowerSharp.Imaging.Processing.Simd;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// The 8 × 8 inverse DCT of the JPEG decoder (ITU-T T.81 A.3.3; FR-IMG-258) in 32-bit integer arithmetic: exact, so that every runtime
/// identifier and every vector width gives the same samples, and accurate to IEEE 1180-1990.
/// </summary>
/// <remarks>
/// <para>
/// <b>Transform.</b> The two-dimensional IDCT of T.81 A.3.3 is separable: with the matrix <c>M[x][u] = ½ C(u) cos((2x + 1)uπ ÷ 16)</c>
/// (<c>C(0) = 1 ÷ √2</c>, otherwise 1) the samples are <c>f = M F Mᵀ</c>, where <c>F</c> holds the dequantized coefficients with the
/// vertical frequency as the row. The first pass computes <c>G = M F</c> with the entries of <c>M</c> rounded to multiples of 2⁻¹⁶ and
/// rounds <c>G</c> to multiples of 2⁻⁵; the second computes <c>G Mᵀ</c> with the entries rounded to multiples of 2⁻¹⁴ and rounds the
/// result to an integer, ties upwards. The rounded entries are the integer tables below; they are literals, not computed with
/// <see cref="Math.Cos(double)"/>, whose last bit may differ between platforms.
/// </para>
/// <para>
/// <b>Range.</b> Inputs are clamped to ±8,192 and the first-pass results to ±1,024 (−32,768 to 32,767 in units of 2⁻⁵), so no sum
/// overflows 32 bits: the largest is 8,192 × 173,136 + 2¹⁰ in the first pass and 32,768 × 43,284 + 2¹⁸ + 2²⁶ in the second, both
/// below 2³¹. Neither clamp changes a block of 8-bit samples, or of the 9-bit samples of the IEEE 1180 test: their dequantized
/// coefficients stay within about ±2,048 and their first-pass values within ±1,024 (the largest row sum of <c>|M|</c> is 2.643, and
/// 2.643 × 300 is below 1,024). They only keep damaged data from overflowing. Precision 12 (FR-IMG-264) needs wider first-pass values.
/// </para>
/// <para>
/// <b>Paths.</b> <see cref="TransformScalar"/>, <see cref="TransformVector128"/>, <see cref="TransformVector256"/> and <see cref="TransformVector512"/> perform the same
/// integer operations on the same values (a lane of a vector is one column of the block; a 512-bit vector holds two rows), so they agree bit for bit;
/// <see cref="Transform(ReadOnlySpan{int}, Span{int})"/> picks the widest that the hardware accelerates (<see cref="SimdLevels.Best"/>), and the overloads that take a
/// <see cref="SimdLevel"/> force one (TR-IMG-018). Every path skips coefficient rows and first-pass values that are
/// zero, which adds nothing to any sum. A block whose only non-zero coefficient is the DC coefficient gives 64 equal samples,
/// <see cref="TransformDcOnly"/>, computed with the same operations.
/// </para>
/// </remarks>
internal static class IntegerIdct
{
    /// <summary>The number of coefficients and samples of a block.</summary>
    internal const int BlockLength = 64;

    /// <summary>The largest magnitude of a coefficient that the transform takes; larger values are clamped.</summary>
    internal const int InputLimit = 8192;

    private const int Size = 8;
    private const int Pass1Shift = 11;
    private const int Pass1Rounding = 1 << (Pass1Shift - 1);
    private const int IntermediateMin = -32768;
    private const int IntermediateMax = 32767;
    private const int Pass2Shift = 19;
    private const int Pass2Rounding = 1 << (Pass2Shift - 1);
    private const int SampleOffset = 128;
    private const int SampleBias = Pass2Rounding + (SampleOffset << Pass2Shift);
    private const int MaxSample = 255;

    /// <summary>
    /// The first-pass matrix: entry <c>y × 8 + v</c> is <c>M[y][v]</c> × 2¹⁶ rounded to the nearest integer (vertical frequency
    /// <c>v</c>, output row <c>y</c>). Every row has the absolute sum 173,136.
    /// </summary>
    internal static ReadOnlySpan<int> Pass1Matrix =>
    [
        23170, 32138, 30274, 27246, 23170, 18205, 12540, 6393,
        23170, 27246, 12540, -6393, -23170, -32138, -30274, -18205,
        23170, 18205, -12540, -32138, -23170, 6393, 30274, 27246,
        23170, 6393, -30274, -18205, 23170, 27246, -12540, -32138,
        23170, -6393, -30274, 18205, 23170, -27246, -12540, 32138,
        23170, -18205, -12540, 32138, -23170, -6393, 30274, -27246,
        23170, -27246, 12540, 6393, -23170, 32138, -30274, 18205,
        23170, -32138, 30274, -27246, 23170, -18205, 12540, -6393,
    ];

    /// <summary>
    /// The second-pass matrix, transposed: entry <c>u × 8 + x</c> is <c>M[x][u]</c> × 2¹⁴ rounded to the nearest integer (horizontal
    /// frequency <c>u</c>, output column <c>x</c>). For every <c>x</c> the absolute values over <c>u</c> add up to 43,284.
    /// </summary>
    internal static ReadOnlySpan<int> Pass2Matrix =>
    [
        5793, 5793, 5793, 5793, 5793, 5793, 5793, 5793,
        8035, 6811, 4551, 1598, -1598, -4551, -6811, -8035,
        7568, 3135, -3135, -7568, -7568, -3135, 3135, 7568,
        6811, -1598, -8035, -4551, 4551, 8035, 1598, -6811,
        5793, -5793, -5793, 5793, 5793, -5793, -5793, 5793,
        4551, -8035, 1598, 6811, -6811, -1598, 8035, -4551,
        3135, -7568, 7568, -3135, -3135, 7568, -7568, 3135,
        1598, -4551, 6811, -8035, 8035, -6811, 4551, -1598,
    ];

    /// <summary>
    /// Computes the samples of a block, level-shifted by 128 and clamped to 0 to 255 (T.81 A.3.1), with the widest accelerated path.
    /// </summary>
    /// <param name="coefficients">The 64 dequantized coefficients in natural order (row × 8 + column, the row is the vertical frequency).</param>
    /// <param name="destination">The 64 samples in natural order.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void TransformToSamples(ReadOnlySpan<int> coefficients, Span<byte> destination)
    {
        TransformToSamples(coefficients, destination, SimdLevels.Best);
    }

    /// <summary>Computes the samples of a block like <see cref="TransformToSamples(ReadOnlySpan{int}, Span{byte})"/> with the paths of one <see cref="SimdLevel"/>.</summary>
    /// <param name="coefficients">The 64 dequantized coefficients in natural order.</param>
    /// <param name="destination">The 64 samples in natural order.</param>
    /// <param name="level">The widest vector width to use.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void TransformToSamples(ReadOnlySpan<int> coefficients, Span<byte> destination, SimdLevel level)
    {
        if (destination.Length < BlockLength)
        {
            throw new ArgumentException("The destination holds fewer than 64 samples.", nameof(destination));
        }

        Span<int> values = stackalloc int[BlockLength];
        Transform(coefficients, values, SampleBias, level);
        for (int i = 0; i < BlockLength; i++)
        {
            destination[i] = (byte)Math.Clamp(values[i], 0, MaxSample);
        }
    }

    /// <summary>
    /// Computes the level-shifted, clamped sample of a block whose only non-zero coefficient is <paramref name="dc"/>: the value of each
    /// of its 64 samples, identical to what <see cref="TransformToSamples(ReadOnlySpan{int}, Span{byte})"/> gives for that block.
    /// </summary>
    /// <param name="dc">The dequantized DC coefficient.</param>
    /// <returns>The sample, 0 to 255.</returns>
    internal static byte TransformDcOnly(int dc)
    {
        int first = Math.Clamp(dc, -InputLimit, InputLimit) * Pass1Matrix[0];
        int intermediate = Math.Clamp((first + Pass1Rounding) >> Pass1Shift, IntermediateMin, IntermediateMax);
        int second = (intermediate * Pass2Matrix[0]) + SampleBias;
        return (byte)Math.Clamp(second >> Pass2Shift, 0, MaxSample);
    }

    /// <summary>
    /// Computes the inverse DCT without the level shift and without clamping the result, with the widest accelerated path: the signed
    /// values that IEEE 1180-1990 measures.
    /// </summary>
    /// <param name="coefficients">The 64 coefficients in natural order.</param>
    /// <param name="output">The 64 values in natural order.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void Transform(ReadOnlySpan<int> coefficients, Span<int> output)
    {
        Transform(coefficients, output, Pass2Rounding);
    }

    /// <summary>Computes the inverse DCT like <see cref="Transform(ReadOnlySpan{int}, Span{int})"/> with scalar arithmetic.</summary>
    /// <param name="coefficients">The 64 coefficients in natural order.</param>
    /// <param name="output">The 64 values in natural order.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void TransformScalar(ReadOnlySpan<int> coefficients, Span<int> output)
    {
        CheckLengths(coefficients, output);
        Scalar(coefficients, output, Pass2Rounding);
    }

    /// <summary>
    /// Computes the inverse DCT like <see cref="Transform(ReadOnlySpan{int}, Span{int})"/> with 128-bit vectors (two per row). Without
    /// hardware support the vectors are emulated, with the same result.
    /// </summary>
    /// <param name="coefficients">The 64 coefficients in natural order.</param>
    /// <param name="output">The 64 values in natural order.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void TransformVector128(ReadOnlySpan<int> coefficients, Span<int> output)
    {
        CheckLengths(coefficients, output);
        Vectors128(coefficients, output, Pass2Rounding);
    }

    /// <summary>
    /// Computes the inverse DCT like <see cref="Transform(ReadOnlySpan{int}, Span{int})"/> with 256-bit vectors (one per row). Without
    /// hardware support the vectors are emulated, with the same result.
    /// </summary>
    /// <param name="coefficients">The 64 coefficients in natural order.</param>
    /// <param name="output">The 64 values in natural order.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void TransformVector256(ReadOnlySpan<int> coefficients, Span<int> output)
    {
        CheckLengths(coefficients, output);
        Vectors256(coefficients, output, Pass2Rounding);
    }

    /// <summary>
    /// Computes the inverse DCT like <see cref="Transform(ReadOnlySpan{int}, Span{int})"/> with 512-bit vectors (two rows per vector).
    /// Without hardware support the vectors are emulated, with the same result.
    /// </summary>
    /// <param name="coefficients">The 64 coefficients in natural order.</param>
    /// <param name="output">The 64 values in natural order.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void TransformVector512(ReadOnlySpan<int> coefficients, Span<int> output)
    {
        CheckLengths(coefficients, output);
        Vectors512(coefficients, output, Pass2Rounding);
    }

    /// <summary>Computes the inverse DCT like <see cref="Transform(ReadOnlySpan{int}, Span{int})"/> with the paths of one <see cref="SimdLevel"/>.</summary>
    /// <param name="coefficients">The 64 coefficients in natural order.</param>
    /// <param name="output">The 64 values in natural order.</param>
    /// <param name="level">The widest vector width to use.</param>
    /// <exception cref="ArgumentException">A span has fewer than 64 elements.</exception>
    internal static void Transform(ReadOnlySpan<int> coefficients, Span<int> output, SimdLevel level)
    {
        Transform(coefficients, output, Pass2Rounding, level);
    }
    private static void Transform(ReadOnlySpan<int> coefficients, Span<int> output, int bias)
    {
        Transform(coefficients, output, bias, SimdLevels.Best);
    }

    private static void Transform(ReadOnlySpan<int> coefficients, Span<int> output, int bias, SimdLevel level)
    {
        CheckLengths(coefficients, output);
        switch (level)
        {
            case SimdLevel.Vector512:
                Vectors512(coefficients, output, bias);
                break;
            case SimdLevel.Vector256:
                Vectors256(coefficients, output, bias);
                break;
            case SimdLevel.Vector128:
                Vectors128(coefficients, output, bias);
                break;
            default:
                Scalar(coefficients, output, bias);
                break;
        }
    }

    private static void CheckLengths(ReadOnlySpan<int> coefficients, ReadOnlySpan<int> output)
    {
        if (coefficients.Length < BlockLength || output.Length < BlockLength)
        {
            throw new ArgumentException("The inverse DCT needs 64 coefficients and room for 64 values.", nameof(coefficients));
        }
    }

    private static void Scalar(ReadOnlySpan<int> coefficients, Span<int> output, int bias)
    {
        ReadOnlySpan<int> pass1 = Pass1Matrix;
        ReadOnlySpan<int> pass2 = Pass2Matrix;
        Span<int> input = stackalloc int[BlockLength];
        Span<int> intermediate = stackalloc int[BlockLength];
        int rows = 0;
        for (int i = 0; i < BlockLength; i++)
        {
            int value = Math.Clamp(coefficients[i], -InputLimit, InputLimit);
            input[i] = value;
            if (value != 0)
            {
                rows |= 1 << (i / Size);
            }
        }

        // First pass, G = M F: every column u of the output row y takes the coefficient rows v that are not all zero.
        for (int y = 0; y < Size; y++)
        {
            for (int u = 0; u < Size; u++)
            {
                int sum = Pass1Rounding;
                for (int v = 0; v < Size; v++)
                {
                    if ((rows & (1 << v)) != 0)
                    {
                        sum += input[(v * Size) + u] * pass1[(y * Size) + v];
                    }
                }

                intermediate[(y * Size) + u] = Math.Clamp(sum >> Pass1Shift, IntermediateMin, IntermediateMax);
            }
        }

        // Second pass, G Mᵀ.
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                int sum = bias;
                for (int u = 0; u < Size; u++)
                {
                    int g = intermediate[(y * Size) + u];
                    if (g != 0)
                    {
                        sum += g * pass2[(u * Size) + x];
                    }
                }

                output[(y * Size) + x] = sum >> Pass2Shift;
            }
        }
    }

    private static void Vectors128(ReadOnlySpan<int> coefficients, Span<int> output, int bias)
    {
        const int Half = 4;
        ReadOnlySpan<int> pass1 = Pass1Matrix;
        ReadOnlySpan<int> pass2 = Pass2Matrix;
        Span<Vector128<int>> low = stackalloc Vector128<int>[Size];
        Span<Vector128<int>> high = stackalloc Vector128<int>[Size];
        Span<int> intermediate = stackalloc int[BlockLength];
        var inputMin = Vector128.Create(-InputLimit);
        var inputMax = Vector128.Create(InputLimit);
        int rows = 0;
        for (int v = 0; v < Size; v++)
        {
            low[v] = Vector128.Min(Vector128.Max(Vector128.Create(coefficients.Slice(v * Size, Half)), inputMin), inputMax);
            high[v] = Vector128.Min(Vector128.Max(Vector128.Create(coefficients.Slice((v * Size) + Half, Half)), inputMin), inputMax);
            if ((low[v] | high[v]) != Vector128<int>.Zero)
            {
                rows |= 1 << v;
            }
        }

        var rounding = Vector128.Create(Pass1Rounding);
        var intermediateMin = Vector128.Create(IntermediateMin);
        var intermediateMax = Vector128.Create(IntermediateMax);
        for (int y = 0; y < Size; y++)
        {
            Vector128<int> sumLow = rounding;
            Vector128<int> sumHigh = rounding;
            for (int v = 0; v < Size; v++)
            {
                if ((rows & (1 << v)) != 0)
                {
                    var factor = Vector128.Create(pass1[(y * Size) + v]);
                    sumLow += low[v] * factor;
                    sumHigh += high[v] * factor;
                }
            }

            Vector128.Min(Vector128.Max(Vector128.ShiftRightArithmetic(sumLow, Pass1Shift), intermediateMin), intermediateMax)
                .CopyTo(intermediate.Slice(y * Size, Half));
            Vector128.Min(Vector128.Max(Vector128.ShiftRightArithmetic(sumHigh, Pass1Shift), intermediateMin), intermediateMax)
                .CopyTo(intermediate.Slice((y * Size) + Half, Half));
        }

        for (int u = 0; u < Size; u++)
        {
            low[u] = Vector128.Create(pass2.Slice(u * Size, Half));
            high[u] = Vector128.Create(pass2.Slice((u * Size) + Half, Half));
        }

        var start = Vector128.Create(bias);
        for (int y = 0; y < Size; y++)
        {
            Vector128<int> sumLow = start;
            Vector128<int> sumHigh = start;
            for (int u = 0; u < Size; u++)
            {
                int g = intermediate[(y * Size) + u];
                if (g != 0)
                {
                    var factor = Vector128.Create(g);
                    sumLow += factor * low[u];
                    sumHigh += factor * high[u];
                }
            }

            Vector128.ShiftRightArithmetic(sumLow, Pass2Shift).CopyTo(output.Slice(y * Size, Half));
            Vector128.ShiftRightArithmetic(sumHigh, Pass2Shift).CopyTo(output.Slice((y * Size) + Half, Half));
        }
    }

    private static void Vectors256(ReadOnlySpan<int> coefficients, Span<int> output, int bias)
    {
        ReadOnlySpan<int> pass1 = Pass1Matrix;
        ReadOnlySpan<int> pass2 = Pass2Matrix;
        Span<Vector256<int>> rowsOf = stackalloc Vector256<int>[Size];
        Span<int> intermediate = stackalloc int[BlockLength];
        var inputMin = Vector256.Create(-InputLimit);
        var inputMax = Vector256.Create(InputLimit);
        int rows = 0;
        for (int v = 0; v < Size; v++)
        {
            rowsOf[v] = Vector256.Min(Vector256.Max(Vector256.Create(coefficients.Slice(v * Size, Size)), inputMin), inputMax);
            if (rowsOf[v] != Vector256<int>.Zero)
            {
                rows |= 1 << v;
            }
        }

        var rounding = Vector256.Create(Pass1Rounding);
        var intermediateMin = Vector256.Create(IntermediateMin);
        var intermediateMax = Vector256.Create(IntermediateMax);
        for (int y = 0; y < Size; y++)
        {
            Vector256<int> sum = rounding;
            for (int v = 0; v < Size; v++)
            {
                if ((rows & (1 << v)) != 0)
                {
                    sum += rowsOf[v] * Vector256.Create(pass1[(y * Size) + v]);
                }
            }

            Vector256.Min(Vector256.Max(Vector256.ShiftRightArithmetic(sum, Pass1Shift), intermediateMin), intermediateMax)
                .CopyTo(intermediate.Slice(y * Size, Size));
        }

        for (int u = 0; u < Size; u++)
        {
            rowsOf[u] = Vector256.Create(pass2.Slice(u * Size, Size));
        }

        var start = Vector256.Create(bias);
        for (int y = 0; y < Size; y++)
        {
            Vector256<int> sum = start;
            for (int u = 0; u < Size; u++)
            {
                int g = intermediate[(y * Size) + u];
                if (g != 0)
                {
                    sum += Vector256.Create(g) * rowsOf[u];
                }
            }

            Vector256.ShiftRightArithmetic(sum, Pass2Shift).CopyTo(output.Slice(y * Size, Size));
        }
    }

    private static void Vectors512(ReadOnlySpan<int> coefficients, Span<int> output, int bias)
    {
        ReadOnlySpan<int> pass1 = Pass1Matrix;
        ReadOnlySpan<int> pass2 = Pass2Matrix;
        Span<Vector512<int>> rowsOf = stackalloc Vector512<int>[Size];
        Span<int> intermediate = stackalloc int[BlockLength];
        var inputMin = Vector256.Create(-InputLimit);
        var inputMax = Vector256.Create(InputLimit);
        int rows = 0;
        for (int v = 0; v < Size; v++)
        {
            var row = Vector256.Min(Vector256.Max(Vector256.Create(coefficients.Slice(v * Size, Size)), inputMin), inputMax);
            rowsOf[v] = Vector512.Create(row, row);
            if (row != Vector256<int>.Zero)
            {
                rows |= 1 << v;
            }
        }

        // Each vector holds the output rows y and y + 1: the first half is for y, the second for y + 1.
        var rounding = Vector512.Create(Pass1Rounding);
        var intermediateMin = Vector512.Create(IntermediateMin);
        var intermediateMax = Vector512.Create(IntermediateMax);
        for (int y = 0; y < Size; y += 2)
        {
            Vector512<int> sum = rounding;
            for (int v = 0; v < Size; v++)
            {
                if ((rows & (1 << v)) != 0)
                {
                    sum += rowsOf[v] * Vector512.Create(Vector256.Create(pass1[(y * Size) + v]), Vector256.Create(pass1[((y + 1) * Size) + v]));
                }
            }

            Vector512.Min(Vector512.Max(Vector512.ShiftRightArithmetic(sum, Pass1Shift), intermediateMin), intermediateMax)
                .CopyTo(intermediate.Slice(y * Size, 2 * Size));
        }

        for (int u = 0; u < Size; u++)
        {
            var row = Vector256.Create(pass2.Slice(u * Size, Size));
            rowsOf[u] = Vector512.Create(row, row);
        }

        var start = Vector512.Create(bias);
        for (int y = 0; y < Size; y += 2)
        {
            Vector512<int> sum = start;
            for (int u = 0; u < Size; u++)
            {
                int g0 = intermediate[(y * Size) + u];
                int g1 = intermediate[((y + 1) * Size) + u];
                if ((g0 | g1) != 0)
                {
                    sum += Vector512.Create(Vector256.Create(g0), Vector256.Create(g1)) * rowsOf[u];
                }
            }

            Vector512.ShiftRightArithmetic(sum, Pass2Shift).CopyTo(output.Slice(y * Size, 2 * Size));
        }
    }
}
