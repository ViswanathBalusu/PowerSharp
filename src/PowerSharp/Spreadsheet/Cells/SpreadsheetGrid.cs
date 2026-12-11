// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>The size of the grid of a worksheet: columns A to XFD and rows 1 to 1,048,576 (spec 16 FR-CHM-301, FR-CHM-901).</summary>
internal static class SpreadsheetGrid
{
    /// <summary>The number of rows: 1,048,576. Zero-based rows run from 0 to <c>MaxRows - 1</c>.</summary>
    internal const int MaxRows = 1_048_576;

    /// <summary>The number of columns: 16,384. Zero-based columns run from 0 to <c>MaxColumns - 1</c>.</summary>
    internal const int MaxColumns = 16_384;

    /// <summary>Checks a zero-based row.</summary>
    /// <param name="row">The row.</param>
    /// <param name="parameterName">The name of the parameter that holds it.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is outside the grid.</exception>
    internal static void CheckRow(int row, string parameterName)
    {
        if ((uint)row >= MaxRows)
        {
            throw new ArgumentOutOfRangeException(parameterName, row, "The zero-based row must be from 0 to 1,048,575.");
        }
    }

    /// <summary>Checks a zero-based column.</summary>
    /// <param name="column">The column.</param>
    /// <param name="parameterName">The name of the parameter that holds it.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside the grid.</exception>
    internal static void CheckColumn(int column, string parameterName)
    {
        if ((uint)column >= MaxColumns)
        {
            throw new ArgumentOutOfRangeException(parameterName, column, "The zero-based column must be from 0 to 16,383.");
        }
    }
}
