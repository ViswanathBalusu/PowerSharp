// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;

namespace PowerSharp.Rendering.Raster.Coverage;

/// <summary>
/// One straight edge of a path in 24.8 fixed point (<see cref="FixedPoint"/>), ready for the cell walk of T25.01.03. The edge runs from
/// (<see cref="X0"/>, <see cref="Y0"/>) to (<see cref="X1"/>, <see cref="Y1"/>); it is never horizontal, because a horizontal edge has no
/// coverage.
/// </summary>
/// <param name="X0">The x of the start point in 1/256 pixel units.</param>
/// <param name="Y0">The y of the start point in 1/256 pixel units.</param>
/// <param name="X1">The x of the end point in 1/256 pixel units.</param>
/// <param name="Y1">The y of the end point in 1/256 pixel units.</param>
internal readonly record struct FixedEdge(int X0, int Y0, int X1, int Y1);

/// <summary>
/// The fixed-point edges of one path after clipping, in a buffer rented from the memory budget of the render (spec 25 section 6.3,
/// FR-RAS-041, T25.01.02). Like <see cref="EdgeList"/> it is reused from path to path: <see cref="Clear"/> keeps the buffer, so that no
/// managed memory is allocated per path once it has grown to the largest one (NFR-RAS-003), and growth is charged to
/// <c>MemoryBudgetBytes</c> (PS0511 when it does not fit). A list belongs to one render on one thread.
/// </summary>
internal sealed class FixedEdgeList : IDisposable
{
    // The size of the first buffer: 256 edges, 4 KiB.
    private const int InitialCapacity = 256;

    private readonly ResourceBudget _budget;
    private RentedBuffer<FixedEdge>? _buffer;
    private int _count;

    /// <summary>Initializes an empty list.</summary>
    /// <param name="budget">The budget whose buffer pool the edge buffer is rented from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    internal FixedEdgeList(ResourceBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _budget = budget;
    }

    /// <summary>Gets the number of edges.</summary>
    internal int Count => _count;

    /// <summary>Gets the edges in the order of the path they came from.</summary>
    internal ReadOnlySpan<FixedEdge> Edges => _buffer is null ? default : _buffer.Array.AsSpan(0, _count);

    /// <summary>Removes every edge; the buffer stays rented for the next path.</summary>
    internal void Clear()
    {
        _count = 0;
    }

    /// <summary>Appends an edge.</summary>
    /// <param name="edge">The edge.</param>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffer cannot grow within <c>MemoryBudgetBytes</c> (PS0511 is reported first).</exception>
    internal void Add(FixedEdge edge)
    {
        FixedEdge[] array = _buffer is not null && _count < _buffer.Length ? _buffer.Array : Grow();
        array[_count++] = edge;
    }

    /// <summary>Returns the buffer to the pool. Later calls do nothing; adding an edge afterwards rents a new buffer.</summary>
    public void Dispose()
    {
        _buffer?.Dispose();
        _buffer = null;
        _count = 0;
    }

    private FixedEdge[] Grow()
    {
        int capacity = _buffer is null ? InitialCapacity : _buffer.Length;
        long wanted = _buffer is null ? capacity : 2L * capacity;
        if (wanted > Array.MaxLength)
        {
            // No array can hold the edges, so the budget cannot either, whatever it is configured to.
            long configured = Math.Min(_budget.Limits.MemoryBudgetBytes, Array.MaxLength);
            _budget.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, configured, wanted);
        }

        RentedBuffer<FixedEdge> bigger = _budget.Buffers.Rent<FixedEdge>((int)wanted);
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
/// Turns the device-space edges of a path into the fixed-point edges that the cell walk consumes: guards the coordinates, clips the
/// edges to the clip bounds and converts them to 24.8 fixed point (spec 25 section 6.3 steps 1 and 2, FR-RAS-044, FR-RAS-045, T25.01.02).
/// </summary>
/// <remarks>
/// <para>
/// <b>Non-finite coordinates.</b> A path with a NaN or infinite device coordinate is skipped as a whole and
/// <see cref="TryClip"/> reports one <c>PS2503</c> warning that names the page and the command (FR-RAS-044). A partly drawn path would
/// have the wrong winding, so nothing is drawn.
/// </para>
/// <para>
/// <b>Clip box.</b> The clip is a box of whole pixels (<see cref="HandlerGuards.PixelBox"/>: <c>Right</c> and <c>Bottom</c> are
/// exclusive), intersected in <see cref="double"/> with [−2^23, 2^23]² (<see cref="FixedPoint.MaxCoordinate"/>). Every coordinate that is
/// converted lies inside that box, so a segment with a coordinate far beyond ±2^23 (a triangle with vertices at ±10^9 pixels) is clipped
/// in double precision before the conversion and never overflows the fixed-point range. An edge whose coordinates are all inside the box
/// is converted as it is. An edge that is not is cut where it crosses the box; the interpolated points are computed once and shared by the
/// two pieces they join, so the pieces add up to the vertical extent of the edge.
/// </para>
/// <para>
/// <b>What each part becomes.</b> The part of an edge above the top or below the bottom of the box cannot touch a row of the clip and is
/// dropped (step 2: vertical clipping). The part right of the box cannot touch a column of the clip and is dropped. The part left of the
/// box still decides the winding of every pixel to its right, so it is replaced by a vertical edge on the left side of the box with the
/// same vertical extent and direction: it adds its cover to the first column (step 2). Horizontal edges, and edges whose ends convert to
/// the same y, have no coverage and are not stored. A piece that ends on the right side of the box keeps that end at x = <c>Right</c> × 256;
/// the walk must treat the column <c>Right</c> as outside the clip.
/// </para>
/// <para>
/// <b>Zero area.</b> A path whose points are all collinear (a point, a line, a line walked forth and back) has no area and produces no
/// edges at all (FR-RAS-045). The test is exact up to the 1.5 ulp of the error-compensated cross product, so a path that is zero by
/// construction is recognized and a sliver of any real width is not. A path that lies completely above, below, left or right of the box
/// produces no edges either: its parts left of the box would cancel each other, because the edge list of a fill is closed.
/// </para>
/// <para>The clipper has no state; the output list belongs to the caller and to one render on one thread.</para>
/// </remarks>
internal static class EdgeClipper
{
    /// <summary>
    /// Clips the edges of a path for one drawing command; when the path has non-finite coordinates, reports <c>PS2503</c> for the page
    /// and command of <paramref name="context"/> and returns <see langword="false"/>.
    /// </summary>
    /// <param name="context">The context of the render; its page and command index go into the diagnostic.</param>
    /// <param name="opcode">The command that is being drawn.</param>
    /// <param name="edges">The device-space edges of the path, closed as the flattener leaves them.</param>
    /// <param name="clip">The pixels the path may change.</param>
    /// <param name="output">Receives the fixed-point edges; it is cleared first.</param>
    /// <returns><see langword="false"/> when the path was skipped because of non-finite coordinates, otherwise <see langword="true"/> (also when no edge is left).</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The output does not fit in the memory budget.</exception>
    internal static bool TryClip(RenderContext context, Opcode opcode, EdgeList edges, in HandlerGuards.PixelBox clip, FixedEdgeList output)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Clip(edges, in clip, output))
        {
            return true;
        }

        HandlerGuards.ReportNonFinite(context, opcode, "device coordinates");
        return false;
    }

    /// <summary>Clips the edges of a path to a box of whole pixels and converts them to 24.8 fixed point, without reporting.</summary>
    /// <param name="edges">The device-space edges of the path, closed as the flattener leaves them.</param>
    /// <param name="clip">The pixels the path may change.</param>
    /// <param name="output">Receives the fixed-point edges; it is cleared first.</param>
    /// <returns><see langword="false"/> when a coordinate is NaN or infinite (the output is empty), otherwise <see langword="true"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="edges"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The output does not fit in the memory budget.</exception>
    internal static bool Clip(EdgeList edges, in HandlerGuards.PixelBox clip, FixedEdgeList output)
    {
        ArgumentNullException.ThrowIfNull(edges);
        ArgumentNullException.ThrowIfNull(output);
        output.Clear();
        if (edges.HasNonFinite)
        {
            return false;
        }

        ReadOnlySpan<DeviceEdge> list = edges.Edges;
        if (list.IsEmpty)
        {
            return true;
        }

        double left = Math.Max(clip.Left, -FixedPoint.MaxCoordinate);
        double top = Math.Max(clip.Top, -FixedPoint.MaxCoordinate);
        double right = Math.Min(clip.Right, FixedPoint.MaxCoordinate);
        double bottom = Math.Min(clip.Bottom, FixedPoint.MaxCoordinate);
        if (!(left < right) || !(top < bottom) || IsOutside(list, left, top, right, bottom) || IsCollinear(list))
        {
            return true;
        }

        foreach (DeviceEdge edge in list)
        {
            ClipEdge(edge, left, top, right, bottom, output);
        }

        return true;
    }

    // True when the whole path lies on one side of the box: above, below, left (its parts cancel) or right.
    private static bool IsOutside(ReadOnlySpan<DeviceEdge> list, double left, double top, double right, double bottom)
    {
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        foreach (DeviceEdge e in list)
        {
            minX = Math.Min(minX, Math.Min(e.X0, e.X1));
            maxX = Math.Max(maxX, Math.Max(e.X0, e.X1));
            minY = Math.Min(minY, Math.Min(e.Y0, e.Y1));
            maxY = Math.Max(maxY, Math.Max(e.Y0, e.Y1));
        }

        return maxX <= left || minX >= right || maxY <= top || minY >= bottom;
    }

    // True when every end point of every edge lies on one line (or all coincide): the path has no area.
    private static bool IsCollinear(ReadOnlySpan<DeviceEdge> list)
    {
        double originX = list[0].X0;
        double originY = list[0].Y0;
        double directionX = 0;
        double directionY = 0;
        bool haveDirection = false;
        foreach (DeviceEdge e in list)
        {
            for (int end = 0; end < 2; end++)
            {
                double dx = (end == 0 ? e.X0 : e.X1) - originX;
                double dy = (end == 0 ? e.Y0 : e.Y1) - originY;
                if (!haveDirection)
                {
                    if (dx != 0 || dy != 0)
                    {
                        directionX = dx;
                        directionY = dy;
                        haveDirection = true;
                    }
                }
                else if (CrossProduct(directionX, directionY, dx, dy) != 0)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // a*d - b*c by Kahan's algorithm with fused multiply-adds: the result is zero exactly when the true value is zero.
    private static double CrossProduct(double a, double b, double c, double d)
    {
        double w = b * c;
        double error = Math.FusedMultiplyAdd(-b, c, w);
        double rest = Math.FusedMultiplyAdd(a, d, -w);
        return rest + error;
    }

    private static void ClipEdge(DeviceEdge edge, double left, double top, double right, double bottom, FixedEdgeList output)
    {
        double x0 = edge.X0;
        double y0 = edge.Y0;
        double x1 = edge.X1;
        double y1 = edge.Y1;
        if (y0 == y1)
        {
            return;
        }

        if (x0 >= left && x0 <= right && x1 >= left && x1 <= right && y0 >= top && y0 <= bottom && y1 >= top && y1 <= bottom)
        {
            Emit(x0, y0, x1, y1, output);
            return;
        }

        if (Math.Max(y0, y1) <= top || Math.Min(y0, y1) >= bottom)
        {
            return;
        }

        // Vertical clip: move each end that is outside [top, bottom] to the box boundary along the edge. The points are interpolated
        // from the original end points and kept between them, so rounding cannot reverse the edge.
        double dx = x1 - x0;
        double dy = y1 - y0;
        double minX = Math.Min(x0, x1);
        double maxX = Math.Max(x0, x1);
        double ax = x0;
        double ay = y0;
        double bx = x1;
        double by = y1;
        if (y0 < top || y0 > bottom)
        {
            ay = y0 < top ? top : bottom;
            ax = Math.Clamp(x0 + (dx * ((ay - y0) / dy)), minX, maxX);
        }

        if (y1 < top || y1 > bottom)
        {
            by = y1 < top ? top : bottom;
            bx = Math.Clamp(x0 + (dx * ((by - y0) / dy)), minX, maxX);
        }

        ClipHorizontally(ax, ay, bx, by, left, right, output);
    }

    // Splits a segment that lies in the rows of the box at the two vertical sides of the box; each piece lies left of, inside or right of it.
    private static void ClipHorizontally(double px, double py, double qx, double qy, double left, double right, FixedEdgeList output)
    {
        bool rightward = qx > px;
        double firstSide = rightward ? left : right;
        double secondSide = rightward ? right : left;
        double firstT = CrossingParameter(px, qx, firstSide);
        double secondT = CrossingParameter(px, qx, secondSide);

        double currentX = px;
        double currentY = py;
        if (firstT > 0)
        {
            double y = Between(py, qy, py + (firstT * (qy - py)));
            Piece(currentX, currentY, firstSide, y, left, right, output);
            currentX = firstSide;
            currentY = y;
        }

        if (secondT > 0)
        {
            double y = Between(py, qy, py + (secondT * (qy - py)));
            Piece(currentX, currentY, secondSide, y, left, right, output);
            currentX = secondSide;
            currentY = y;
        }

        Piece(currentX, currentY, qx, qy, left, right, output);
    }

    // The parameter in (0, 1) at which the segment from px to qx crosses the vertical line x = side, or -1 when it does not cross it there.
    private static double CrossingParameter(double px, double qx, double side)
    {
        if (px == qx)
        {
            return -1;
        }

        double t = (side - px) / (qx - px);
        return t > 0 && t < 1 ? t : -1;
    }

    private static double Between(double a, double b, double value)
    {
        return Math.Clamp(value, Math.Min(a, b), Math.Max(a, b));
    }

    // One piece that does not cross a side of the box: dropped on the right, a vertical edge at the left side on the left, itself inside.
    private static void Piece(double xa, double ya, double xb, double yb, double left, double right, FixedEdgeList output)
    {
        double middle = 0.5 * (xa + xb);
        if (middle >= right)
        {
            return;
        }

        if (middle < left)
        {
            Emit(left, ya, left, yb, output);
            return;
        }

        Emit(Math.Clamp(xa, left, right), ya, Math.Clamp(xb, left, right), yb, output);
    }

    private static void Emit(double x0, double y0, double x1, double y1, FixedEdgeList output)
    {
        int fy0 = FixedPoint.ToFixed(y0);
        int fy1 = FixedPoint.ToFixed(y1);
        if (fy0 == fy1)
        {
            // Horizontal after rounding: no cover and no area.
            return;
        }

        output.Add(new FixedEdge(FixedPoint.ToFixed(x0), fy0, FixedPoint.ToFixed(x1), fy1));
    }
}
