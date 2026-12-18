// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet.Functions;

namespace PowerSharp.Spreadsheet.Calculation;

/// <summary>
/// The counter-based generator of <c>RAND</c> and <c>RANDBETWEEN</c> (spec 16 section 6.12.6, FR-CHM-324) for one evaluation of one formula cell.
/// A number depends only on the seed, the cell's worksheet index w, row r and column c, and the call position k, so results do not depend on
/// evaluation order, on incremental versus full recalculation, or on threads.
/// </summary>
/// <remarks>
/// With 64-bit unsigned wrapping arithmetic, <c>h = SplitMix64(seed xor w)</c>, then <c>h = SplitMix64(h xor r)</c>, <c>h = SplitMix64(h xor c)</c>
/// and <c>h = SplitMix64(h xor k)</c>, and the number is <c>(h &gt;&gt; 11) × 2^-53</c>, in [0, 1). w, r and c are the zero-based indices of the
/// model (the first worksheet, row and column are 0); k is the 0-based count of draws made before the call in the formula's evaluation order.
/// The first three steps depend only on the cell and are computed once.
/// </remarks>
internal sealed class CounterRandom : IFormulaRandomSource
{
    private const ulong Golden = 0x9E3779B97F4A7C15UL;
    private const double Unit = 1d / (1UL << 53);

    private readonly ulong _cell;
    private ulong _position;

    /// <summary>Initializes the generator of one formula cell; the first draw has position 0.</summary>
    /// <param name="seed">The seed (<c>RecalculationOptions.RandomSeed</c>).</param>
    /// <param name="worksheet">The zero-based worksheet index w.</param>
    /// <param name="row">The zero-based row r.</param>
    /// <param name="column">The zero-based column c.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is negative.</exception>
    internal CounterRandom(ulong seed, int worksheet, int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(worksheet);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ulong h = SplitMix64(seed ^ (ulong)worksheet);
        h = SplitMix64(h ^ (ulong)row);
        _cell = SplitMix64(h ^ (ulong)column);
    }

    /// <summary>Gets the number of draws made so far, which is the position k of the next one.</summary>
    internal ulong Position => _position;

    /// <summary>The SplitMix64 finalizer of spec 16 section 6.12.6, with 64-bit unsigned wrapping arithmetic.</summary>
    /// <param name="x">The input.</param>
    /// <returns>The mixed value.</returns>
    internal static ulong SplitMix64(ulong x)
    {
        unchecked
        {
            ulong z = x + Golden;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>Computes the number of one call directly from its key.</summary>
    /// <param name="seed">The seed.</param>
    /// <param name="worksheet">The zero-based worksheet index.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="position">The call position k.</param>
    /// <returns>A number in [0, 1).</returns>
    internal static double Draw(ulong seed, int worksheet, int row, int column, ulong position)
    {
        return ToUnit(SplitMix64(new CounterRandom(seed, worksheet, row, column)._cell ^ position));
    }

    /// <inheritdoc/>
    public double Next()
    {
        return ToUnit(SplitMix64(_cell ^ _position++));
    }

    private static double ToUnit(ulong h)
    {
        return (h >> 11) * Unit;
    }
}
