// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formatting;

/// <summary>The 8 × 8 cells of a preset pattern (spec 10 section 6.8, FR-FMT-041). A cell is 1/96 inch wide on the page.</summary>
/// <remarks>A mask holds the rows from top to bottom, one byte each, the first in the highest byte; the left cell of a row is its highest bit.</remarks>
/// <param name="Foreground">The cells in the foreground color.</param>
/// <param name="Edge">
/// The cells beside the lines of <c>dnDiag</c>, <c>upDiag</c> and <c>diagCross</c>, which PowerPoint smooths: they have <see cref="EdgeCoverage"/> of the
/// foreground color, and the cells of the line <see cref="SmoothLineCoverage"/>. 0 for every other pattern.
/// </param>
public readonly record struct PatternMask(ulong Foreground, ulong Edge)
{
    /// <summary>The number of rows and of columns.</summary>
    /// <remarks>Part of the mapping of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    public const int Size = 8;

    /// <summary>The share of the foreground color in the line cells of a smoothed pattern.</summary>
    /// <remarks>Part of the mapping of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    public const float SmoothLineCoverage = 234 / 255f;

    /// <summary>The share of the foreground color in the edge cells.</summary>
    /// <remarks>Part of the mapping of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    public const float EdgeCoverage = 64 / 255f;

    internal PatternMask(ulong foreground)
        : this(foreground, 0)
    {
    }

    /// <summary>Gets how much of the foreground color a cell has, from 0 for the background to 1.</summary>
    /// <param name="column">The column, from 0 at the left to 7.</param>
    /// <param name="row">The row, from 0 at the top to 7.</param>
    /// <returns>The share.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> or <paramref name="row"/> is not between 0 and 7.</exception>
    /// <remarks>Part of the mapping of ST_PresetPatternVal (ECMA-376 Part 1).</remarks>
    public float GetCoverage(int column, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Size);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Size);
        ulong cell = 1UL << ((Size * (Size - 1 - row)) + (Size - 1 - column));
        return (Foreground & cell) != 0 ? (Edge == 0 ? 1 : SmoothLineCoverage)
            : (Edge & cell) != 0 ? EdgeCoverage
            : 0;
    }
}
