// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Geometry;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// DCT scaling of the JPEG decoder (FR-IMG-259): the choice of the scale for a <see cref="DecodeOptions.TargetSize"/> and the reduced
/// inverse DCTs that turn an 8 × 8 block of coefficients into 4 × 4, 2 × 2 or 1 × 1 samples, so that an image that is drawn small is
/// never decoded at its full size.
/// </summary>
/// <remarks>
/// <para>
/// <b>Scales.</b> A scale is a shift <c>s</c> from 0 to 3: the image is decoded at 1/1, 1/2, 1/4 or 1/8 of its size, each 8 × 8 block
/// giving <c>n × n</c> samples with <c>n = 8 ÷ 2ˢ</c>. The size of a scaled image or component is the stated size divided by <c>2ˢ</c>,
/// rounded up (<see cref="ScaledSize"/>). <see cref="ChooseShift"/> takes the largest shift whose scaled size is at least the target in both
/// dimensions, so the decoded image is never smaller than the target unless the source is.
/// </para>
/// <para>
/// <b>Reduced transforms.</b> The samples of the <c>n × n</c> block are the inverse DCT of order <c>n</c> of the lowest
/// <c>n × n</c> coefficients, scaled so that the mean of the block is kept: with the 1-D matrix <c>Mₙ[x][u] = ½ C(u) cos((2x + 1)uπ ÷ 2n)</c>
/// (<c>C(0) = 1 ÷ √2</c>, otherwise 1; for <c>n = 8</c> it is the matrix of <see cref="IntegerIdct"/>) the samples are <c>Mₙ F Mₙᵀ</c>, where <c>F</c> holds
/// the dequantized coefficients <c>F[v][u]</c> with <c>u, v &lt; n</c>. This is the low-pass filter and decimation of the 8 × 8 block to
/// <c>n × n</c> that a box filter approximates; for <c>n = 1</c> it is the DC coefficient divided by 8.
/// </para>
/// <para>
/// <b>Arithmetic.</b> The two passes are those of <see cref="IntegerIdct"/>: the entries of <c>Mₙ</c> rounded to multiples of 2⁻¹⁶ in the first
/// pass and 2⁻¹⁴ in the second, the first-pass results kept in units of 2⁻⁵ and clamped to ±1,024, the result level-shifted by 128, rounded
/// (ties up) and clamped to 0 to 255, all in 32-bit integers, so that every runtime identifier gives the same samples. The entries are
/// literals, not computed with <see cref="Math.Cos(double)"/>. No sum overflows: the largest absolute row sum of the entries is 89,154 ÷ 2¹⁶
/// (<c>n = 4</c>), which with an input limited to ±8,192 is far below 2³¹, and likewise in the second pass.
/// </para>
/// </remarks>
internal static class ScaledIdct
{
    /// <summary>The largest scale shift: 1/8.</summary>
    internal const int MaxShift = 3;

    private const int BlockSize = 8;
    private const int Pass1Shift = 11;
    private const int Pass1Rounding = 1 << (Pass1Shift - 1);
    private const int IntermediateMin = -32768;
    private const int IntermediateMax = 32767;
    private const int Pass2Shift = 19;
    private const int SampleBias = (1 << (Pass2Shift - 1)) + (128 << Pass2Shift);
    private const int MaxSample = 255;

    // Entry y × 4 + v is M₄[y][v] × 2¹⁶ rounded (output row y, vertical frequency v).
    private static ReadOnlySpan<int> Pass1Order4 =>
    [
        23170, 30274, 23170, 12540,
        23170, 12540, -23170, -30274,
        23170, -12540, -23170, 30274,
        23170, -30274, 23170, -12540,
    ];

    // Entry u × 4 + x is M₄[x][u] × 2¹⁴ rounded (horizontal frequency u, output column x).
    private static ReadOnlySpan<int> Pass2Order4 =>
    [
        5793, 5793, 5793, 5793,
        7568, 3135, -3135, -7568,
        5793, -5793, -5793, 5793,
        3135, -7568, 7568, -3135,
    ];

    private static ReadOnlySpan<int> Pass1Order2 => [23170, 23170, 23170, -23170];

    private static ReadOnlySpan<int> Pass2Order2 => [5793, 5793, 5793, -5793];

    /// <summary>
    /// Gets the scale shift for a target size: the largest shift from 0 to <see cref="MaxShift"/> for which the image, divided by
    /// <c>2ˢ</c> and rounded up, is still at least the target in both dimensions; 0 when there is no target or when halving the image would
    /// bring a dimension below the target (FR-IMG-259).
    /// </summary>
    /// <param name="width">The width of the image in pixels; at least 1.</param>
    /// <param name="height">The height of the image in pixels; at least 1.</param>
    /// <param name="target">The target size, or <see langword="null"/> for the full size.</param>
    /// <returns>The shift, 0 to 3.</returns>
    internal static int ChooseShift(int width, int height, Size2I? target)
    {
        if (target is not { } size || size.IsEmpty)
        {
            return 0;
        }

        int shift = 0;
        while (shift < MaxShift && ScaledSize(width, shift + 1) >= size.Width && ScaledSize(height, shift + 1) >= size.Height)
        {
            shift++;
        }

        return shift;
    }

    /// <summary>Gets a length divided by <c>2ˢ</c> and rounded up: the size of an image or component at a scale.</summary>
    /// <param name="value">The length at full size, 0 or more.</param>
    /// <param name="shift">The scale shift, 0 to 3.</param>
    /// <returns>The scaled length.</returns>
    internal static int ScaledSize(int value, int shift)
    {
        return (int)(((long)value + (1L << shift) - 1) >> shift);
    }

    /// <summary>Gets the side of the block of samples that an 8 × 8 block of coefficients gives at a scale: 8, 4, 2 or 1.</summary>
    /// <param name="shift">The scale shift, 0 to 3.</param>
    /// <returns>The side in samples.</returns>
    internal static int BlockSide(int shift)
    {
        return BlockSize >> shift;
    }

    /// <summary>
    /// Computes the samples of a block at a scale: the 8 × 8 inverse DCT (shift 0) or the reduced transform of the lowest coefficients to
    /// 4 × 4, 2 × 2 or one sample, level-shifted by 128 and clamped to 0 to 255.
    /// </summary>
    /// <param name="coefficients">The 64 dequantized coefficients in natural order (row × 8 + column, the row is the vertical frequency).</param>
    /// <param name="destination">Receives <c>n × n</c> samples row by row, <c>n = BlockSide(shift)</c>.</param>
    /// <param name="shift">The scale shift, 0 to 3.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="shift"/> is outside 0 to 3.</exception>
    /// <exception cref="ArgumentException"><paramref name="coefficients"/> has fewer than 64 elements or <paramref name="destination"/> has fewer than <c>n × n</c>.</exception>
    internal static void Transform(ReadOnlySpan<int> coefficients, Span<byte> destination, int shift)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(shift);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(shift, MaxShift);
        int side = BlockSize >> shift;
        if (coefficients.Length < IntegerIdct.BlockLength || destination.Length < side * side)
        {
            throw new ArgumentException("The transform needs 64 coefficients and room for the samples of the block.", nameof(coefficients));
        }

        switch (shift)
        {
            case 0:
                IntegerIdct.TransformToSamples(coefficients, destination);
                break;
            case MaxShift:
                destination[0] = IntegerIdct.TransformDcOnly(coefficients[0]);
                break;
            case 1:
                Reduced(coefficients, destination, 4, Pass1Order4, Pass2Order4);
                break;
            default:
                Reduced(coefficients, destination, 2, Pass1Order2, Pass2Order2);
                break;
        }
    }

    /// <summary>Gets the matrix of the first pass at a scale, for <see cref="Jpeg12BitPath"/>: output row × vertical frequency, × 2¹⁶.</summary>
    /// <param name="shift">The scale, 0 to 3.</param>
    /// <returns>The entries, <c>BlockSide(shift)</c> squared.</returns>
    internal static ReadOnlySpan<int> GetPass1(int shift)
    {
        return shift switch
        {
            0 => IntegerIdct.Pass1Matrix,
            1 => Pass1Order4,
            2 => Pass1Order2,
            _ => IntegerIdct.Pass1Matrix[..1],
        };
    }

    /// <summary>Gets the matrix of the second pass at a scale: horizontal frequency × output column, × 2¹⁴.</summary>
    /// <param name="shift">The scale, 0 to 3.</param>
    /// <returns>The entries, <c>BlockSide(shift)</c> squared.</returns>
    internal static ReadOnlySpan<int> GetPass2(int shift)
    {
        return shift switch
        {
            0 => IntegerIdct.Pass2Matrix,
            1 => Pass2Order4,
            2 => Pass2Order2,
            _ => IntegerIdct.Pass2Matrix[..1],
        };
    }

    // Mₙ F Mₙᵀ over the lowest side × side coefficients, in the two passes and the arithmetic of IntegerIdct.
    private static void Reduced(ReadOnlySpan<int> coefficients, Span<byte> destination, int side, ReadOnlySpan<int> pass1, ReadOnlySpan<int> pass2)
    {
        Span<int> intermediate = stackalloc int[16];
        for (int y = 0; y < side; y++)
        {
            for (int u = 0; u < side; u++)
            {
                int sum = Pass1Rounding;
                for (int v = 0; v < side; v++)
                {
                    int coefficient = Math.Clamp(coefficients[(v * BlockSize) + u], -IntegerIdct.InputLimit, IntegerIdct.InputLimit);
                    sum += coefficient * pass1[(y * side) + v];
                }

                intermediate[(y * side) + u] = Math.Clamp(sum >> Pass1Shift, IntermediateMin, IntermediateMax);
            }
        }

        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int sum = SampleBias;
                for (int u = 0; u < side; u++)
                {
                    sum += intermediate[(y * side) + u] * pass2[(u * side) + x];
                }

                destination[(y * side) + x] = (byte)Math.Clamp(sum >> Pass2Shift, 0, MaxSample);
            }
        }
    }
}
