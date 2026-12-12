// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Geometry;

/// <summary>
/// One straight edge of a flattened path in device space: pixel (i, j) covers [i, i + 1) x [j, j + 1) (spec 25 section 6.1, RR-RAS-001).
/// The edge runs from (<see cref="X0"/>, <see cref="Y0"/>) to (<see cref="X1"/>, <see cref="Y1"/>); its direction is the winding
/// direction that the coverage walk of T25.01.03 uses.
/// </summary>
/// <param name="X0">The x of the start point.</param>
/// <param name="Y0">The y of the start point.</param>
/// <param name="X1">The x of the end point.</param>
/// <param name="Y1">The y of the end point.</param>
internal readonly record struct DeviceEdge(float X0, float Y0, float X1, float Y1);

/// <summary>
/// The device-space edges of one flattened path with their bounds, in a buffer rented from the memory budget of the render
/// (spec 25 section 6.2, FR-RAS-040, T25.01.01).
/// </summary>
/// <remarks>
/// <para>
/// A list is meant to be reused: <see cref="Clear"/> empties it and keeps its buffer, so that flattening path after path allocates no
/// managed memory once the buffer has grown to the largest path (NFR-RAS-003). The buffer comes from the
/// <see cref="BudgetedBufferPool"/> of the <see cref="ResourceBudget"/> and counts against <c>MemoryBudgetBytes</c>; it doubles when it
/// is full, and a growth that the budget cannot hold fails with PS0511 like a surface does. <see cref="Dispose"/> returns the buffer.
/// </para>
/// <para>
/// <see cref="Bounds"/> is the box of the finite end points of the edges. An edge with a NaN or infinite coordinate is kept, so that
/// the rasterizer can skip the whole path with <c>PS2503</c> (FR-RAS-044, T25.01.02), and sets <see cref="HasNonFinite"/>; it does not
/// widen the bounds, which would otherwise turn NaN.
/// </para>
/// <para>A list belongs to one render on one thread.</para>
/// </remarks>
internal sealed class EdgeList : IDisposable
{
    // The size of the first buffer: 256 edges, 4 KiB.
    private const int InitialCapacity = 256;

    private readonly ResourceBudget _budget;
    private RentedBuffer<DeviceEdge>? _buffer;
    private int _count;
    private float _minX;
    private float _minY;
    private float _maxX;
    private float _maxY;
    private bool _hasNonFinite;

    /// <summary>Initializes an empty list.</summary>
    /// <param name="budget">The budget whose buffer pool the edge buffer is rented from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    internal EdgeList(ResourceBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _budget = budget;
        ResetBounds();
    }

    /// <summary>Gets the number of edges.</summary>
    internal int Count => _count;

    /// <summary>Gets the edges in the order of the path: the subpaths in drawing order, each with its closing edge last.</summary>
    internal ReadOnlySpan<DeviceEdge> Edges => _buffer is null ? default : _buffer.Array.AsSpan(0, _count);

    /// <summary>Gets a value that tells whether any edge has a NaN or infinite coordinate.</summary>
    internal bool HasNonFinite => _hasNonFinite;

    /// <summary>Gets a value that tells whether the list has no edge with finite end points, so that <see cref="Bounds"/> is empty.</summary>
    internal bool HasBounds => _minX <= _maxX;

    /// <summary>
    /// Gets the smallest rectangle that contains the finite end points of all edges, or the empty rectangle at the origin when there is
    /// none. A rectangle of zero width or height is a valid result: a vertical or horizontal path has no area but has bounds.
    /// </summary>
    internal RectangleF Bounds => HasBounds ? new RectangleF(_minX, _minY, _maxX - _minX, _maxY - _minY) : default;

    /// <summary>Removes every edge and resets the bounds; the buffer stays rented for the next path.</summary>
    internal void Clear()
    {
        _count = 0;
        _hasNonFinite = false;
        ResetBounds();
    }

    /// <summary>Appends an edge.</summary>
    /// <param name="x0">The x of the start point.</param>
    /// <param name="y0">The y of the start point.</param>
    /// <param name="x1">The x of the end point.</param>
    /// <param name="y1">The y of the end point.</param>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffer cannot grow within <c>MemoryBudgetBytes</c> (PS0511 is reported first).</exception>
    /// <exception cref="ObjectDisposedException">The list was disposed.</exception>
    internal void Add(float x0, float y0, float x1, float y1)
    {
        DeviceEdge[] array = _buffer is not null && _count < _buffer.Length ? _buffer.Array : Grow();
        array[_count++] = new DeviceEdge(x0, y0, x1, y1);

        if (float.IsFinite(x0) && float.IsFinite(y0) && float.IsFinite(x1) && float.IsFinite(y1))
        {
            Include(x0, y0);
            Include(x1, y1);
        }
        else
        {
            _hasNonFinite = true;
        }
    }

    /// <summary>Returns the buffer to the pool. Later calls do nothing; adding an edge afterwards rents a new buffer.</summary>
    public void Dispose()
    {
        _buffer?.Dispose();
        _buffer = null;
        Clear();
    }

    private void Include(float x, float y)
    {
        if (x < _minX)
        {
            _minX = x;
        }

        if (x > _maxX)
        {
            _maxX = x;
        }

        if (y < _minY)
        {
            _minY = y;
        }

        if (y > _maxY)
        {
            _maxY = y;
        }
    }

    private void ResetBounds()
    {
        _minX = float.PositiveInfinity;
        _minY = float.PositiveInfinity;
        _maxX = float.NegativeInfinity;
        _maxY = float.NegativeInfinity;
    }

    private DeviceEdge[] Grow()
    {
        int capacity = _buffer is null ? InitialCapacity : _buffer.Length;
        long wanted = _buffer is null ? capacity : 2L * capacity;
        if (wanted > Array.MaxLength)
        {
            // No array can hold the edges, so the budget cannot either, whatever it is configured to.
            long configured = Math.Min(_budget.Limits.MemoryBudgetBytes, Array.MaxLength);
            _budget.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, configured, wanted);
        }

        RentedBuffer<DeviceEdge> bigger = _budget.Buffers.Rent<DeviceEdge>((int)wanted);
        if (_buffer is not null)
        {
            Array.Copy(_buffer.Array, bigger.Array, _count);
            _buffer.Dispose();
        }

        _buffer = bigger;
        return bigger.Array;
    }
}
