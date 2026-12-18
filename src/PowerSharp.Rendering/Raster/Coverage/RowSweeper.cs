// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Coverage;

/// <summary>A run of pixels of one row with the same 8-bit coverage (spec 25 section 6.3, FR-RAS-042, T25.01.04).</summary>
/// <param name="X">The first column of the run.</param>
/// <param name="Length">The number of pixels, at least 1.</param>
/// <param name="Coverage">The 8-bit coverage of every pixel of the run, from 1 to 255.</param>
internal readonly record struct CoverageSpan(int X, int Length, byte Coverage);

/// <summary>
/// The spans of one row, in increasing x, in a buffer rented from the memory budget of the render (spec 25 section 6.3 steps 4 to 6,
/// T25.01.04).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Add"/> keeps the list canonical: a run of zero coverage is not stored (a gap is zero coverage, and the compositor skips
/// such runs anyway, FR-RAS-046), and a run that starts where the last one ends with the same coverage extends it, so that neighbouring
/// runs are never equal. Runs must be added in increasing x without overlap.
/// </para>
/// <para>
/// <see cref="Clear"/> empties the list and keeps its buffer, so that sweeping row after row allocates no managed memory once the buffer
/// has grown to the largest row (NFR-RAS-003). The buffer counts against <c>MemoryBudgetBytes</c>, doubles when it is full and fails
/// with PS0511 when the budget cannot hold it; <see cref="Dispose"/> returns it. A list belongs to one render on one thread.
/// </para>
/// </remarks>
internal sealed class SpanList : IDisposable
{
    // The size of the first buffer: 256 spans, 3 KiB.
    private const int InitialCapacity = 256;

    private readonly ResourceBudget _budget;
    private RentedBuffer<CoverageSpan>? _buffer;
    private int _count;

    /// <summary>Initializes an empty list.</summary>
    /// <param name="budget">The budget whose buffer pool the span buffer is rented from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    internal SpanList(ResourceBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _budget = budget;
    }

    /// <summary>Gets the number of spans.</summary>
    internal int Count => _count;

    /// <summary>Gets the spans in increasing x.</summary>
    internal ReadOnlySpan<CoverageSpan> Spans => _buffer is null ? default : _buffer.Array.AsSpan(0, _count);

    /// <summary>Removes every span; the buffer stays rented.</summary>
    internal void Clear()
    {
        _count = 0;
    }

    /// <summary>
    /// Appends a run, extending the last span when the run starts where it ends and has the same coverage. A run of zero coverage or of
    /// no length is ignored.
    /// </summary>
    /// <param name="x">The first column; at least the end of the last span.</param>
    /// <param name="length">The number of pixels.</param>
    /// <param name="coverage">The 8-bit coverage.</param>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffer cannot grow within <c>MemoryBudgetBytes</c> (PS0511 is reported first).</exception>
    internal void Add(int x, int length, byte coverage)
    {
        if (coverage == 0 || length <= 0)
        {
            return;
        }

        if (_count > 0)
        {
            ref CoverageSpan last = ref _buffer!.Array[_count - 1];
            if (last.Coverage == coverage && last.X + last.Length == x)
            {
                last = new CoverageSpan(last.X, last.Length + length, coverage);
                return;
            }
        }

        CoverageSpan[] array = _buffer is not null && _count < _buffer.Length ? _buffer.Array : Grow();
        array[_count++] = new CoverageSpan(x, length, coverage);
    }

    /// <summary>Returns the buffer to the pool. Later calls do nothing; adding a span afterwards rents a new buffer.</summary>
    public void Dispose()
    {
        _buffer?.Dispose();
        _buffer = null;
        _count = 0;
    }

    private CoverageSpan[] Grow()
    {
        int capacity = _buffer is null ? InitialCapacity : _buffer.Length;
        long wanted = _buffer is null ? capacity : 2L * capacity;
        if (wanted > Array.MaxLength)
        {
            // No array can hold the spans, so the budget cannot either, whatever it is configured to.
            long configured = Math.Min(_budget.Limits.MemoryBudgetBytes, Array.MaxLength);
            _budget.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, configured, wanted);
        }

        RentedBuffer<CoverageSpan> bigger = _budget.Buffers.Rent<CoverageSpan>((int)wanted);
        if (_buffer is not null)
        {
            Array.Copy(_buffer.Array, bigger.Array, _count);
            _buffer.Dispose();
        }

        _buffer = bigger;
        return bigger.Array;
    }
}

/// <summary>
/// The row sweep of the coverage walk: turns the cells of a row into spans of 8-bit coverage under a fill rule (spec 25 section 6.3
/// steps 4 to 6, FR-RAS-042, FR-RAS-045, RR-RAS-002, T25.01.04).
/// </summary>
/// <remarks>
/// <para>
/// <b>The sweep.</b> The row's cells are visited from left to right with a running cover C, the sum of the <c>Cover</c> of the cells
/// visited so far including the current one. The pixel of a cell has the signed numerator n = C × 512 − area (coverage n ÷ 131,072);
/// the pixels between a cell and the next one lie wholly right of the edges so far and have n = C × 512. The numerator is folded by the
/// fill rule and rounded to 8 bits by <see cref="FillRuleResolver"/>, and equal neighbouring runs merge in the <see cref="SpanList"/>.
/// </para>
/// <para>
/// <b>The end of the row.</b> The pixels after the row's last cell, up to column <see cref="CellBuffer.Right"/> of the box, are filled
/// with the running cover that is left, not with zero: for a closed path inside the box it is 0 and they stay empty, but when parts of
/// the path to the right of the box were dropped (the cell buffer drops what lies at or right of its <c>Right</c>), the cover that they
/// would have cancelled is still in the sum and the pixels are inside the path. Pixels before the first cell have no cover and are empty.
/// </para>
/// <para>
/// <b>Arithmetic.</b> C and n are <see cref="int"/> sums with wrap-around, like the cells themselves; they are exact while
/// C × 512 − area fits in an <see cref="int"/>, which holds for winding numbers up to 16,383 per pixel (<see cref="CellBuffer"/>). The
/// result is identical on every platform (RR-RAS-011). A path of zero area has no cells with net cover and yields no spans, so it draws
/// nothing (FR-RAS-045).
/// </para>
/// </remarks>
internal static class RowSweeper
{
    /// <summary>
    /// Replaces the contents of <paramref name="spans"/> with the spans of one row of <paramref name="cells"/>. A row outside the box of
    /// the buffer yields no spans.
    /// </summary>
    /// <param name="cells">The cells of the path.</param>
    /// <param name="row">The row, from <see cref="CellBuffer.Top"/> up to but excluding <see cref="CellBuffer.Bottom"/>.</param>
    /// <param name="rule">The fill rule.</param>
    /// <param name="spans">Receives the spans; it is cleared first.</param>
    /// <exception cref="ArgumentNullException"><paramref name="cells"/> or <paramref name="spans"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rule"/> is not <see cref="FillRule.NonZero"/> or <see cref="FillRule.EvenOdd"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The spans do not fit in the memory budget.</exception>
    internal static void SweepRow(CellBuffer cells, int row, FillRule rule, SpanList spans)
    {
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(spans);
        if (rule is not (FillRule.NonZero or FillRule.EvenOdd))
        {
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "The fill rule is not NonZero or EvenOdd.");
        }

        spans.Clear();
        int cover = 0;
        int next = cells.Left;
        foreach (Cell cell in cells.GetRow(row))
        {
            // The pixels between the previous cell and this one.
            if (cell.Column > next && cover != 0)
            {
                spans.Add(next, cell.Column - next, FillRuleResolver.Resolve(rule, unchecked(cover * 512)));
            }

            cover = unchecked(cover + cell.Cover);
            spans.Add(cell.Column, 1, FillRuleResolver.Resolve(rule, unchecked(cover * 512 - cell.Area)));
            next = cell.Column + 1;
        }

        if (next < cells.Right && cover != 0)
        {
            spans.Add(next, cells.Right - next, FillRuleResolver.Resolve(rule, unchecked(cover * 512)));
        }
    }
}
