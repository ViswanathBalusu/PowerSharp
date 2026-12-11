// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// The zigzag order of the 64 coefficients of a block (ITU-T T.81 figure A.6): entropy-coded data and DQT segments list the values in this
/// order, and the IDCT wants them in natural (row-major) order.
/// </summary>
internal static class JpegZigzag
{
    /// <summary>The number of coefficients of a block.</summary>
    internal const int BlockLength = 64;

    /// <summary>
    /// Gets, for each position of the zigzag sequence, the index in natural order (row × 8 + column) of the coefficient at that position:
    /// <c>ToNatural[k]</c> is where the k-th coded coefficient goes.
    /// </summary>
    internal static ReadOnlySpan<byte> ToNatural =>
    [
        0, 1, 8, 16, 9, 2, 3, 10,
        17, 24, 32, 25, 18, 11, 4, 5,
        12, 19, 26, 33, 40, 48, 41, 34,
        27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36,
        29, 22, 15, 23, 30, 37, 44, 51,
        58, 59, 52, 45, 38, 31, 39, 46,
        53, 60, 61, 54, 47, 55, 62, 63,
    ];
}

/// <summary>
/// One quantization table of a JPEG stream (ITU-T T.81 B.2.4.1, FR-IMG-250): 64 values of 8 or 16 bits. A DQT segment lists them in
/// zigzag order; the table keeps that order and the natural order that dequantization wants. The object is immutable, so a scan that
/// holds it keeps the values that were in effect when the scan began, even if a later DQT segment redefines the slot.
/// </summary>
internal sealed class QuantizationTable
{
    private readonly ushort[] _zigzag;
    private readonly ushort[] _natural;

    /// <summary>Creates the table from the values in the order of the DQT segment.</summary>
    /// <param name="precisionBits">The precision of the stored values: 8 or 16.</param>
    /// <param name="zigzagValues">The 64 values in zigzag order.</param>
    /// <exception cref="ArgumentOutOfRangeException">The precision is not 8 or 16, or there are not 64 values.</exception>
    internal QuantizationTable(int precisionBits, ReadOnlySpan<ushort> zigzagValues)
    {
        if (precisionBits is not (8 or 16))
        {
            throw new ArgumentOutOfRangeException(nameof(precisionBits), precisionBits, "The precision of a quantization table is 8 or 16 bits.");
        }

        ArgumentOutOfRangeException.ThrowIfNotEqual(zigzagValues.Length, JpegZigzag.BlockLength);
        PrecisionBits = precisionBits;
        _zigzag = zigzagValues.ToArray();
        _natural = new ushort[JpegZigzag.BlockLength];
        ReadOnlySpan<byte> order = JpegZigzag.ToNatural;
        for (int k = 0; k < JpegZigzag.BlockLength; k++)
        {
            _natural[order[k]] = zigzagValues[k];
        }
    }

    /// <summary>Gets the precision in which the table was stored: 8 or 16 bits. The values are 1 to 255 or 1 to 65,535 in the respective case, and the table keeps a zero that the file stores.</summary>
    internal int PrecisionBits { get; }

    /// <summary>Gets the 64 values in zigzag order, as the DQT segment lists them.</summary>
    internal ReadOnlySpan<ushort> Zigzag => _zigzag;

    /// <summary>Gets the 64 values in natural order: the value that multiplies the coefficient at row × 8 + column.</summary>
    internal ReadOnlySpan<ushort> Natural => _natural;
}
