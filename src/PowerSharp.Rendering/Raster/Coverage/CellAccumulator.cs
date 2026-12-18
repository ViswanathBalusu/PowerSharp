// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Raster.Execution;

namespace PowerSharp.Rendering.Raster.Coverage;

/// <summary>
/// Walks the fixed-point edges of a path through the cells (pixels) they cross and accumulates each cell's <c>cover</c> and
/// <c>area</c> (spec 25 section 6.3 step 3, FR-RAS-041, RR-RAS-002, T25.01.03).
/// </summary>
/// <remarks>
/// <para>
/// <b>Pieces.</b> An edge is split where it crosses a row boundary (y a multiple of 256) and, inside a row, where it crosses a column
/// boundary (x a multiple of 256), so that every piece lies in one cell. A piece with signed height dy (1/256 pixel units, positive
/// downward) that enters its cell at x_entry and leaves it at x_exit (both measured from the left side of the cell, 0 to 256) adds dy to
/// the cell's cover and dy × (x_entry + x_exit) to its area. The row sweep then gives the cell's pixel the signed coverage
/// (C × 512 − area) ÷ 131,072, where C is the running cover of the row, which is the exact area of the pixel right of the edges.
/// </para>
/// <para>
/// <b>Which cell.</b> A piece belongs to the cell that contains it: a non-vertical piece to the column of its smaller x, a vertical piece
/// to the column of its x, and a piece on a column boundary k × 256 therefore to column k with x = 0 (its whole height covers that pixel),
/// never to column k − 1 with x = 256 (which would cover nothing in k − 1). In the same way a piece belongs to the row of its smaller y.
/// So a vertical edge at x = <c>Right</c> × 256, where the edge clipper leaves the pieces that end on the right side of the clip, falls into
/// column <c>Right</c> and is dropped, as the clipper requires; a vertical edge at <c>Left</c> × 256, where the clipper puts the parts left
/// of the clip, adds its full height to column <c>Left</c>.
/// </para>
/// <para>
/// <b>Exact arithmetic.</b> The positions of the walk are 64-bit integers, so the full 24.8 range of <see cref="int"/> (including the
/// saturated ±2^31 of a coordinate at ±2^23 pixels) never overflows; cells and their sums are <see cref="int"/>. The x where an edge
/// crosses a row boundary is computed once from the edge's end points, x0 + dx × (y − y0) ÷ dy rounded to the nearest 1/256 pixel (halves
/// up), and shared by the two rows it joins; the y where it crosses a column boundary is computed the same way and kept between the y of
/// the row piece's ends. The pieces of a row therefore add up exactly to the edge's height in that row, the cover of every row of a
/// closed path inside the box sums to 0, and every RID computes the same bits (RR-RAS-011). The products dx × (y − y0) need 64 bits; an
/// edge whose extent exceeds 2^31 units in x and y (only possible with coordinates beyond the 32,768-pixel surface limit) uses 128-bit
/// products.
/// </para>
/// <para>
/// <b>Fast paths.</b> Horizontal edges and pieces contribute nothing and are skipped. A vertical edge adds one piece per row without any
/// division. Rows outside the buffer's box are never visited; inside a row the walk stops at column <c>Right</c>, and pieces left of
/// column <c>Left</c> are summed into one cover contribution to column <c>Left</c>, so the work per edge is bounded by the box.
/// </para>
/// <para>The accumulator has no state; the buffer belongs to the caller and to one render on one thread.</para>
/// </remarks>
internal static class CellAccumulator
{
    /// <summary>
    /// Resets <paramref name="cells"/> to the rows of the edges inside <paramref name="clip"/> and accumulates every edge into it.
    /// </summary>
    /// <param name="edges">The fixed-point edges of the path, as the edge clipper leaves them.</param>
    /// <param name="clip">The pixels the path may change; column <c>Right</c> and row <c>Bottom</c> are outside.</param>
    /// <param name="cells">Receives the cells; it is reset first.</param>
    /// <exception cref="ArgumentNullException"><paramref name="cells"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The cells do not fit in the memory budget.</exception>
    internal static void Accumulate(ReadOnlySpan<FixedEdge> edges, in HandlerGuards.PixelBox clip, CellBuffer cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        long minY = long.MaxValue;
        long maxY = long.MinValue;
        foreach (FixedEdge edge in edges)
        {
            if (edge.Y0 == edge.Y1)
            {
                continue;
            }

            minY = Math.Min(minY, Math.Min(edge.Y0, edge.Y1));
            maxY = Math.Max(maxY, Math.Max(edge.Y0, edge.Y1));
        }

        int left = clip.Left;
        int right = Math.Max(clip.Left, clip.Right);
        if (minY > maxY || clip.Bottom <= clip.Top)
        {
            cells.Reset(left, clip.Top, right, clip.Top);
            return;
        }

        // The rows that the edges touch: from the row of the smallest y to the row of the largest y, which is not touched when that y is
        // on a row boundary.
        long firstRow = Math.Max(minY >> FixedPoint.FractionBits, clip.Top);
        long endRow = Math.Min(((maxY - 1) >> FixedPoint.FractionBits) + 1, clip.Bottom);
        if (firstRow >= endRow)
        {
            cells.Reset(left, clip.Top, right, clip.Top);
            return;
        }

        cells.Reset(left, (int)firstRow, right, (int)endRow);
        if (left == right)
        {
            return;
        }

        foreach (FixedEdge edge in edges)
        {
            AddEdge(edge, cells);
        }
    }

    /// <summary>Walks one edge through the cells of the buffer's box and adds its pieces; the buffer is not reset.</summary>
    /// <param name="edge">The edge.</param>
    /// <param name="cells">The cells.</param>
    /// <exception cref="ArgumentNullException"><paramref name="cells"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The cells do not fit in the memory budget.</exception>
    internal static void AddEdge(FixedEdge edge, CellBuffer cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        if (edge.Y0 == edge.Y1 || cells.Left >= cells.Right)
        {
            return;
        }

        // Walk downward; an upward edge is walked from its lower end and its contributions are negated, which is exact because
        // dy × (x_entry + x_exit) is symmetric in the two ends.
        Walk walk = edge.Y0 < edge.Y1
            ? new Walk(edge.X0, edge.Y0, edge.X1, edge.Y1, 1, cells)
            : new Walk(edge.X1, edge.Y1, edge.X0, edge.Y0, -1, cells);

        long firstRow = Math.Max(walk.Y0 >> FixedPoint.FractionBits, cells.Top);
        long lastRow = Math.Min((walk.Y1 - 1) >> FixedPoint.FractionBits, cells.Bottom - 1L);
        if (firstRow > lastRow)
        {
            return;
        }

        if (walk.Dx == 0)
        {
            walk.Vertical(firstRow, lastRow);
            return;
        }

        long yEntry = Math.Max(walk.Y0, firstRow << FixedPoint.FractionBits);
        long xEntry = walk.XAt(yEntry);
        for (long row = firstRow; row <= lastRow; row++)
        {
            long yExit = Math.Min(walk.Y1, (row + 1) << FixedPoint.FractionBits);
            long xExit = walk.XAt(yExit);
            walk.Row((int)row, xEntry, yEntry, xExit, yExit);
            xEntry = xExit;
            yEntry = yExit;
        }
    }

    // The quotient n ÷ d rounded to the nearest integer, halves up (toward +∞); d is positive.
    private static long RoundDiv(long n, long d)
    {
        long q = Math.DivRem(n, d, out long r);
        if (r < 0)
        {
            q--;
            r += d;
        }

        // 0 ≤ r < d ≤ 2^32, so 2r cannot overflow.
        return 2 * r >= d ? q + 1 : q;
    }

    // The same with a 128-bit numerator, for edges whose products exceed 64 bits; the quotient fits in 64 bits.
    private static long RoundDiv(Int128 n, long d)
    {
        (Int128 q, Int128 r) = Int128.DivRem(n, d);
        if (r < 0)
        {
            q--;
            r += d;
        }

        return (long)(2 * r >= d ? q + 1 : q);
    }

    // The state of one edge's walk, oriented downward: Y0 < Y1.
    private readonly ref struct Walk
    {
        private readonly int _sign;
        private readonly bool _wide;
        private readonly CellBuffer _cells;

        internal Walk(long x0, long y0, long x1, long y1, int sign, CellBuffer cells)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
            Dx = x1 - x0;
            Dy = y1 - y0;
            _sign = sign;
            _cells = cells;

            // |dx| and dy are below 2^32; their products with a coordinate difference fit in 64 bits when both are below 2^31.
            _wide = Math.Abs(Dx) > int.MaxValue || Dy > int.MaxValue;
        }

        internal long X0 { get; }

        internal long Y0 { get; }

        internal long X1 { get; }

        internal long Y1 { get; }

        internal long Dx { get; }

        internal long Dy { get; }

        // The x of the edge at height y (Y0 ≤ y ≤ Y1), rounded to the nearest unit; the ends are exact.
        internal long XAt(long y)
        {
            if (y == Y0)
            {
                return X0;
            }

            if (y == Y1)
            {
                return X1;
            }

            long offset = y - Y0;
            return X0 + (_wide ? RoundDiv((Int128)Dx * offset, Dy) : RoundDiv(Dx * offset, Dy));
        }

        // The y of the edge at x (between X0 and X1), rounded to the nearest unit and kept in [low, high].
        internal long YAt(long x, long low, long high)
        {
            long offset = x - X0;
            long dx = Dx;
            if (dx < 0)
            {
                dx = -dx;
                offset = -offset;
            }

            long y = Y0 + (_wide ? RoundDiv((Int128)Dy * offset, dx) : RoundDiv(Dy * offset, dx));
            return Math.Clamp(y, low, high);
        }

        // A vertical edge: one piece per row in the same column at the same x, without divisions.
        internal void Vertical(long firstRow, long lastRow)
        {
            long column = X0 >> FixedPoint.FractionBits;
            if (column >= _cells.Right)
            {
                return;
            }

            int twiceX = column < _cells.Left ? 0 : 2 * (int)(X0 - (column << FixedPoint.FractionBits));
            int cell = (int)Math.Max(column, _cells.Left);
            for (long row = firstRow; row <= lastRow; row++)
            {
                long top = Math.Max(Y0, row << FixedPoint.FractionBits);
                long bottom = Math.Min(Y1, (row + 1) << FixedPoint.FractionBits);
                int dy = (int)(bottom - top);
                _cells.Add(cell, (int)row, _sign * dy, _sign * dy * twiceX);
            }
        }

        // The part of the edge in one row, from (xa, ya) to (xb, yb) with ya < yb, split at the column boundaries it crosses.
        internal void Row(int row, long xa, long ya, long xb, long yb)
        {
            long left = _cells.Left;
            long right = _cells.Right;
            long leftSide = left << FixedPoint.FractionBits;
            if (xa == xb)
            {
                long column = xa >> FixedPoint.FractionBits;
                Piece(row, column, xa - (column << FixedPoint.FractionBits), xa - (column << FixedPoint.FractionBits), yb - ya);
                return;
            }

            long x = xa;
            long y = ya;
            if (xa < xb)
            {
                long column = xa >> FixedPoint.FractionBits;
                if (column < left)
                {
                    // Everything left of the box adds its height to column Left; jump to the left side.
                    if (xb <= leftSide)
                    {
                        LeftOfBox(row, yb - ya);
                        return;
                    }

                    long yLeft = YAt(leftSide, ya, yb);
                    LeftOfBox(row, yLeft - ya);
                    column = left;
                    x = leftSide;
                    y = yLeft;
                }

                while (column < right)
                {
                    long cellLeft = column << FixedPoint.FractionBits;
                    long boundary = cellLeft + FixedPoint.One;
                    if (xb <= boundary)
                    {
                        Piece(row, column, x - cellLeft, xb - cellLeft, yb - y);
                        return;
                    }

                    long yNext = YAt(boundary, y, yb);
                    Piece(row, column, x - cellLeft, FixedPoint.One, yNext - y);
                    column++;
                    x = boundary;
                    y = yNext;
                }

                return;
            }

            // Leftward: a start on a boundary k × 256 lies on the right side of column k − 1.
            long current = (xa - 1) >> FixedPoint.FractionBits;
            if (current >= right)
            {
                // Skip what is right of the box: resume at its right side.
                long rightSide = right << FixedPoint.FractionBits;
                if (xb >= rightSide)
                {
                    return;
                }

                y = YAt(rightSide, ya, yb);
                x = rightSide;
                current = right - 1;
            }

            while (current >= left)
            {
                long cellLeft = current << FixedPoint.FractionBits;
                if (xb >= cellLeft)
                {
                    Piece(row, current, x - cellLeft, xb - cellLeft, yb - y);
                    return;
                }

                long yNext = YAt(cellLeft, y, yb);
                Piece(row, current, x - cellLeft, 0, yNext - y);
                current--;
                x = cellLeft;
                y = yNext;
            }

            // The rest is left of the box: its height goes to column Left.
            LeftOfBox(row, yb - y);
        }

        // One piece in one cell; entry and exit are within the cell (0 to 256), dy ≥ 0. A cell right of the box is dropped, a cell left of
        // it becomes cover for column Left.
        private void Piece(int row, long column, long entry, long exit, long dy)
        {
            if (dy == 0 || column >= _cells.Right)
            {
                return;
            }

            if (column < _cells.Left)
            {
                LeftOfBox(row, dy);
                return;
            }

            int height = _sign * (int)dy;
            _cells.Add((int)column, row, height, height * (int)(entry + exit));
        }

        // The height dy ≥ 0 of pieces left of the box: it covers every pixel of the row in the box, so it is cover with no area in column Left.
        private void LeftOfBox(int row, long dy)
        {
            if (dy != 0)
            {
                _cells.Add(_cells.Left, row, _sign * (int)dy, 0);
            }
        }
    }
}
