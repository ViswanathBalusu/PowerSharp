// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Diffing;

/// <summary>
/// The Hungarian method for the assignment problem (Kuhn 1955, Munkres 1957) in its shortest-augmenting-path form with potentials: it finds
/// a one-to-one assignment of rows to columns with the largest total weight. Diff matching (spec 40 section 6, FR-ENH-002) runs it over the
/// similarity matrix of the elements that no ID matched.
/// </summary>
/// <remarks>
/// <para>
/// Every row of the smaller side is assigned; when the matrix has more rows than columns it is solved transposed. Weights are integers, so
/// the result is exact and does not depend on floating-point rounding; the caller scales similarity scores to integers.
/// </para>
/// <para>
/// The result is deterministic: rows are added in index order, columns are scanned in index order, and of the columns with the smallest
/// reduced cost the search takes an unassigned one when there is one, otherwise the lowest index. Taking an unassigned column on a tie keeps
/// optimality (any column of least reduced cost may be taken next) and makes a matrix of equal weights, such as many identical slides, cost
/// O(r·c) instead of the general bound.
/// </para>
/// <para>
/// Complexity: O(r²·c) time and O(c) extra memory for r = min(rows, columns) and c = max(rows, columns).
/// </para>
/// </remarks>
internal static class HungarianAssignment
{
    /// <summary>The largest magnitude of a weight; sums of r weights and potentials stay far from overflow.</summary>
    internal const long MaxWeight = 1L << 40;

    private const long Infinity = long.MaxValue / 4;

    /// <summary>Finds the assignment of rows to columns with the largest total weight.</summary>
    /// <param name="weights">The weights, row after row: the weight of row <i>i</i> and column <i>j</i> is at <i>i</i> · <paramref name="columns"/> + <i>j</i>.</param>
    /// <param name="rows">The number of rows.</param>
    /// <param name="columns">The number of columns.</param>
    /// <returns>
    /// For each row, the column assigned to it, or -1 when the row has none (only when there are more rows than columns). No column is
    /// assigned twice.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A count is negative, the number of weights is not <paramref name="rows"/> · <paramref name="columns"/>, or a weight is larger in
    /// magnitude than <see cref="MaxWeight"/>.
    /// </exception>
    internal static int[] Maximize(ReadOnlySpan<long> weights, int rows, int columns)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(columns);
        ArgumentOutOfRangeException.ThrowIfNotEqual((long)weights.Length, (long)rows * columns, nameof(weights));
        foreach (long weight in weights)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(Math.Abs(weight), MaxWeight, nameof(weights));
        }

        int[] result = new int[rows];
        result.AsSpan().Fill(-1);
        if (rows == 0 || columns == 0)
        {
            return result;
        }

        if (rows <= columns)
        {
            int[] columnOfRow = Solve(weights, rows, columns, transposed: false);
            columnOfRow.CopyTo(result, 0);
            return result;
        }

        // More rows than columns: assign every column to a row instead.
        int[] rowOfColumn = Solve(weights, columns, rows, transposed: true);
        for (int column = 0; column < columns; column++)
        {
            result[rowOfColumn[column]] = column;
        }

        return result;
    }

    // Minimizes the cost -weight over an n x m problem with n <= m; returns the column (0-based) of each of the n rows. When transposed, row i
    // and column j of the problem are column i and row j of the weights.
    private static int[] Solve(ReadOnlySpan<long> weights, int n, int m, bool transposed)
    {
        int stride = transposed ? n : m;

        // 1-based as in the classic formulation: column 0 is the virtual start of each augmenting path.
        long[] rowPotential = new long[n + 1];
        long[] columnPotential = new long[m + 1];
        int[] rowOfColumn = new int[m + 1];
        int[] previous = new int[m + 1];
        long[] minimum = new long[m + 1];
        bool[] visited = new bool[m + 1];

        for (int row = 1; row <= n; row++)
        {
            rowOfColumn[0] = row;
            int column0 = 0;
            minimum.AsSpan().Fill(Infinity);
            visited.AsSpan().Clear();
            do
            {
                visited[column0] = true;
                int row0 = rowOfColumn[column0];
                long delta = Infinity;
                int column1 = 0;
                for (int column = 1; column <= m; column++)
                {
                    if (visited[column])
                    {
                        continue;
                    }

                    long weight = transposed ? weights[((column - 1) * stride) + row0 - 1] : weights[((row0 - 1) * stride) + column - 1];
                    long reduced = -weight - rowPotential[row0] - columnPotential[column];
                    if (reduced < minimum[column])
                    {
                        minimum[column] = reduced;
                        previous[column] = column0;
                    }

                    if (minimum[column] < delta
                        || (minimum[column] == delta && rowOfColumn[column] == 0 && rowOfColumn[column1] != 0))
                    {
                        delta = minimum[column];
                        column1 = column;
                    }
                }

                for (int column = 0; column <= m; column++)
                {
                    if (visited[column])
                    {
                        rowPotential[rowOfColumn[column]] += delta;
                        columnPotential[column] -= delta;
                    }
                    else
                    {
                        minimum[column] -= delta;
                    }
                }

                column0 = column1;
            }
            while (rowOfColumn[column0] != 0);

            // Flip the augmenting path back to its start.
            do
            {
                int column1 = previous[column0];
                rowOfColumn[column0] = rowOfColumn[column1];
                column0 = column1;
            }
            while (column0 != 0);
        }

        int[] columnOfRow = new int[n];
        for (int column = 1; column <= m; column++)
        {
            if (rowOfColumn[column] != 0)
            {
                columnOfRow[rowOfColumn[column] - 1] = column - 1;
            }
        }

        return columnOfRow;
    }
}
