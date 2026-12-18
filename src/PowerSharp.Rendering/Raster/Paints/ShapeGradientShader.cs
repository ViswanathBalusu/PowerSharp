// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Raster.Common;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// The shader of a <see cref="ShapeGradientPaint"/> (spec 25 section 4.7 and section 6.5, FR-RAS-134, T25.03.06): t is the distance to a
/// focus rectangle divided by the sum of that distance and the distance to the boundary of a shape, both measured at device resolution.
/// </summary>
/// <remarks>
/// <para>
/// <b>Inside mask.</b> The boundary path, which is in paint space, is mapped to the device by the paint transform times the current
/// transform (<see cref="PaintSpaceMapper"/>) and rasterized with the non-zero rule and antialiasing over its device bounds rounded outward
/// plus a border of one pixel on every side. A pixel is inside when its coverage is at least 128; every pixel of the border, and every
/// pixel outside the bounds, is outside. The mask is rasterized at full resolution even where the clip or the page cut the fill, because
/// the distances depend on the whole shape.
/// </para>
/// <para>
/// <b>Distances.</b> d_boundary is the exact Euclidean distance from the centre of an inside pixel to the centre of the nearest outside
/// pixel, from the squared distances of <see cref="EuclideanDistanceTransform"/> (seeded with the outside pixels) and one square root; it is
/// 0 for an outside pixel. d_focus is the distance in device space from the pixel centre to the focus rectangle mapped to the device (a
/// parallelogram under a rotation or skew; a segment or a point when the rectangle has no width or height), and 0 inside it.
/// </para>
/// <para>
/// <b>Parameter.</b> t = d_focus ÷ (d_focus + d_boundary), and t = 0 when both are 0 (spec 25 section 6.5). So t is 1 on and outside the
/// boundary except inside the focus, 0 inside the focus, and in between it grows from the focus to the boundary. The colour is entry
/// round(t × 1023) of the <see cref="GradientLut"/> of the paint, with no dithering (FR-RAS-139). Every distance is computed in
/// <see cref="double"/> with correctly rounded square roots and no fused multiply-add, so the result is the same on every platform.
/// </para>
/// <para>
/// <b>Memory.</b> The table indices of the pixels of the mask box are computed once, when the shader is created, into a map of 16-bit
/// indices that is rented from the buffer pool of the budget and kept by the <see cref="ShapeGradientCache"/> of the context until the page
/// ends; the squared distances and the rasterizer buffers are rented for the time of the build only. A box whose side is above
/// <see cref="RasterLimits.MaxRenderDimension"/> or whose pixels are more than <see cref="RasterLimits.MaxRasterLayerPixels"/> is not built:
/// the paint draws nothing and <c>PS2502</c> reports the size.
/// </para>
/// </remarks>
internal static class ShapeGradientShader
{
    /// <summary>Creates the source that draws a shape gradient, building its map when the page has none for this paint and transform yet.</summary>
    /// <param name="context">The context of the render, with the page whose path resources hold the boundary.</param>
    /// <param name="paint">The shape gradient.</param>
    /// <param name="transform">The current transform of the render state.</param>
    /// <param name="source">The source when the method returns <see langword="true"/>; the default source otherwise.</param>
    /// <returns>
    /// <see langword="false"/> when the command must draw nothing: the paint space is singular or not finite (FR-DLS-037), the boundary path
    /// is missing, its device bounds are not finite (<c>PS2503</c>) or too large (<c>PS2502</c>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The map does not fit in the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled while the map was built.</exception>
    internal static bool TryCreate(RenderContext context, ShapeGradientPaint paint, Matrix3x2 transform, out SpanSource source)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(paint);
        source = default;
        if (!PaintSpaceMapper.TryCreate(paint, transform, out PaintSpaceMapper mapper)
            || context.Page is not { } page
            || !page.Resources.Paths.TryGet(paint.Boundary, out Path? boundary)
            || !context.ShapeGradients.TryGetMap(context, paint, boundary, mapper.PaintToDevice, out ShapeGradientMap? map))
        {
            return false;
        }

        source = SpanSource.FromShader(new Shader(map!));
        return true;
    }

    // Reads the colour of each pixel from the table entry that the map gives it.
    private sealed class Shader(ShapeGradientMap map) : ISpanShader
    {
        public bool IsOpaque => map.Lut.IsOpaque;

        public void Shade(int x, int y, Span<byte> destination)
        {
            ReadOnlySpan<byte> entries = map.Lut.Entries;
            int count = destination.Length / 4;
            for (int i = 0; i < count; i++)
            {
                int index = map.IndexAt(x + i, y);
                entries.Slice(index * 4, 4).CopyTo(destination.Slice(i * 4, 4));
            }
        }
    }
}

/// <summary>
/// The gradient-table indices of a shape gradient over the device box of its boundary (T25.03.06): one 16-bit index per pixel, from
/// t = d_focus ÷ (d_focus + d_boundary), and the focus geometry that gives the index of a pixel outside the box.
/// </summary>
internal sealed class ShapeGradientMap : IDisposable
{
    // Offsets of the box beyond this many pixels from the origin are refused, so that pixel arithmetic in int never overflows.
    private const double MaxOffset = 1 << 30;

    private readonly RentedBuffer<ushort>? _indices;
    private readonly FocusGeometry _focus;

    private ShapeGradientMap(GradientLut lut, FocusGeometry focus, int left, int top, int width, int height, RentedBuffer<ushort>? indices)
    {
        Lut = lut;
        _focus = focus;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        _indices = indices;
    }

    /// <summary>Gets the colour table of the paint.</summary>
    internal GradientLut Lut { get; }

    /// <summary>Gets the first device column of the box.</summary>
    internal int Left { get; }

    /// <summary>Gets the first device row of the box.</summary>
    internal int Top { get; }

    /// <summary>Gets the width of the box in pixels; 0 for a boundary without geometry.</summary>
    internal int Width { get; }

    /// <summary>Gets the height of the box in pixels; 0 for a boundary without geometry.</summary>
    internal int Height { get; }

    /// <summary>Gets the bytes of the index map.</summary>
    internal long Bytes => (long)Width * Height * sizeof(ushort);

    /// <summary>Gets the table index of a device pixel: from the map inside the box; 0 inside the focus and the last index elsewhere outside it.</summary>
    /// <param name="x">The device column.</param>
    /// <param name="y">The device row.</param>
    /// <returns>The index, 0 to <see cref="GradientLut.LastIndex"/>.</returns>
    internal int IndexAt(int x, int y)
    {
        long column = (long)x - Left;
        long row = (long)y - Top;
        if (_indices is not null && column >= 0 && column < Width && row >= 0 && row < Height)
        {
            return _indices.Array[(row * Width) + column];
        }

        // Outside the box every pixel is outside the shape: d_boundary = 0, so t is 1, or 0 when d_focus is 0 as well.
        return _focus.Distance(x + 0.5, y + 0.5) > 0.0 ? GradientLut.LastIndex : 0;
    }

    /// <summary>Builds the map of a shape gradient under a matrix from paint space to the device.</summary>
    /// <param name="context">The context of the render: its budget, limits, diagnostics and cancellation.</param>
    /// <param name="paint">The paint.</param>
    /// <param name="boundary">The boundary path of the paint, in paint space.</param>
    /// <param name="paintToDevice">The paint transform times the current transform; finite and invertible.</param>
    /// <returns>The map, or <see langword="null"/> when the paint draws nothing (reported).</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static ShapeGradientMap? Build(RenderContext context, ShapeGradientPaint paint, Path boundary, Matrix3x2 paintToDevice)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(boundary);
        var focus = FocusGeometry.Create(paint.Focus, paintToDevice);
        if (!focus.IsFinite)
        {
            Report(context, paint, DiagnosticDescriptors.NonFiniteGeometrySkipped, [new("reason", "focus device bounds")]);
            return null;
        }

        var lut = GradientLut.Create(paint.Stops, paint.Space, paint.AlphaInterpolation);
        if (boundary.IsEmpty)
        {
            // No shape: every pixel is outside it.
            return new ShapeGradientMap(lut, focus, 0, 0, 0, 0, null);
        }

        (double minX, double minY, double maxX, double maxY) = DeviceBounds(boundary.Bounds, paintToDevice);
        if (!double.IsFinite(minX) || !double.IsFinite(minY) || !double.IsFinite(maxX) || !double.IsFinite(maxY))
        {
            Report(context, paint, DiagnosticDescriptors.NonFiniteGeometrySkipped, [new("reason", "boundary device bounds")]);
            return null;
        }

        // The device bounds rounded outward, plus a border of one outside pixel on every side.
        double left = Math.Floor(minX) - 1.0;
        double top = Math.Floor(minY) - 1.0;
        double right = Math.Ceiling(maxX) + 1.0;
        double bottom = Math.Ceiling(maxY) + 1.0;
        if (!FitsLimits(context, paint, left, top, right, bottom))
        {
            return null;
        }

        int boxLeft = (int)left;
        int boxTop = (int)top;
        int width = (int)(right - left);
        int height = (int)(bottom - top);
        int pixels = checked(width * height);
        ResourceBudget budget = context.Budget;
        using RentedBuffer<long> squared = budget.Buffers.Rent<long>(pixels);
        Span<long> grid = squared.Span;
        if (!RasterizeInside(context, paint, boundary, paintToDevice, boxLeft, boxTop, width, height, grid))
        {
            return null;
        }

        EuclideanDistanceTransform.Transform(grid, width, height, budget, context.ThrowIfCancellationRequested);

        RentedBuffer<ushort> indices = budget.Buffers.Rent<ushort>(pixels);
        bool done = false;
        try
        {
            Span<ushort> map = indices.Span;
            for (int row = 0; row < height; row++)
            {
                if (row % SpanCompositor.CancellationCheckRows == 0)
                {
                    context.ThrowIfCancellationRequested();
                }

                double centreY = boxTop + row + 0.5;
                int start = row * width;
                for (int column = 0; column < width; column++)
                {
                    long distanceSquared = grid[start + column];
                    double toBoundary = distanceSquared == EuclideanDistanceTransform.Infinity ? double.PositiveInfinity : Math.Sqrt(distanceSquared);
                    double toFocus = focus.Distance(boxLeft + column + 0.5, centreY);
                    map[start + column] = (ushort)IndexOf(toFocus, toBoundary);
                }
            }

            var result = new ShapeGradientMap(lut, focus, boxLeft, boxTop, width, height, indices);
            done = true;
            return result;
        }
        finally
        {
            if (!done)
            {
                indices.Dispose();
            }
        }
    }

    /// <summary>The table index of t = d_focus ÷ (d_focus + d_boundary), or of 0 when both distances are 0.</summary>
    /// <param name="toFocus">d_focus, at least 0.</param>
    /// <param name="toBoundary">d_boundary, at least 0; infinite when the grid had no outside pixel.</param>
    /// <returns>The index, 0 to <see cref="GradientLut.LastIndex"/>.</returns>
    internal static int IndexOf(double toFocus, double toBoundary)
    {
        double sum = toFocus + toBoundary;
        return sum > 0.0 ? GradientLut.IndexOf((float)(toFocus / sum)) : 0;
    }

    /// <summary>Returns the index map to the pool. Only the first call has an effect.</summary>
    public void Dispose()
    {
        _indices?.Dispose();
    }

    // Writes Infinity (no seed) for the inside pixels of the boundary, coverage at least 128 under the non-zero rule, and 0 (a seed) for
    // every other pixel of the box. False when the flattened boundary has a coordinate that is not finite (reported).
    private static bool RasterizeInside(
        RenderContext context,
        ShapeGradientPaint paint,
        Path boundary,
        Matrix3x2 paintToDevice,
        int left,
        int top,
        int width,
        int height,
        Span<long> grid)
    {
        grid.Clear();
        ResourceBudget budget = context.Budget;
        using var edges = new EdgeList(budget);
        using var fixedEdges = new FixedEdgeList(budget);
        using var cells = new CellBuffer(budget);
        using var spans = new SpanList(budget);

        // The mask is rasterized in its own coordinates, with the box at the origin, so that a shape far from the page origin stays in
        // the range of the fixed-point coordinates. The translation is applied to the matrix in double precision.
        Matrix3x2 local = paintToDevice;
        local.M31 = (float)(paintToDevice.M31 - (double)left);
        local.M32 = (float)(paintToDevice.M32 - (double)top);
        new DeviceFlattener().Flatten(boundary, local, edges);
        var box = new HandlerGuards.PixelBox(0, 0, width, height);
        if (!EdgeClipper.Clip(edges, in box, fixedEdges))
        {
            Report(context, paint, DiagnosticDescriptors.NonFiniteGeometrySkipped, [new("reason", "boundary device coordinates")]);
            return false;
        }

        CellAccumulator.Accumulate(fixedEdges.Edges, in box, cells);
        int sinceCheck = 0;
        for (int y = cells.Top; y < cells.Bottom; y++)
        {
            if (sinceCheck == 0)
            {
                context.ThrowIfCancellationRequested();
            }

            sinceCheck = (sinceCheck + 1) % SpanCompositor.CancellationCheckRows;
            RowSweeper.SweepRow(cells, y, FillRule.NonZero, spans);
            Span<long> row = grid.Slice(y * width, width);
            foreach (CoverageSpan span in spans.Spans)
            {
                if (span.Coverage >= 128)
                {
                    int start = Math.Max(span.X, 0);
                    int end = (int)Math.Min((long)span.X + span.Length, width);
                    if (end > start)
                    {
                        row[start..end].Fill(EuclideanDistanceTransform.Infinity);
                    }
                }
            }
        }

        return true;
    }

    private static bool FitsLimits(RenderContext context, ShapeGradientPaint paint, double left, double top, double right, double bottom)
    {
        RasterLimits limits = context.Limits;
        double width = right - left;
        double height = bottom - top;
        if (Math.Abs(left) > MaxOffset || Math.Abs(top) > MaxOffset || Math.Abs(right) > MaxOffset || Math.Abs(bottom) > MaxOffset)
        {
            Report(context, paint, DiagnosticDescriptors.RasterLayerLimitReached, [new("limit", "device offset"), new("configured", MessageText.Invariant((long)MaxOffset)), new("observed", Format(Math.Max(Math.Max(Math.Abs(left), Math.Abs(top)), Math.Max(Math.Abs(right), Math.Abs(bottom)))))]);
            return false;
        }

        if (width > limits.MaxRenderDimension || height > limits.MaxRenderDimension)
        {
            Report(context, paint, DiagnosticDescriptors.RasterLayerLimitReached, [new("limit", nameof(RasterLimits.MaxRenderDimension)), new("configured", MessageText.Invariant(limits.MaxRenderDimension)), new("observed", Format(Math.Max(width, height)))]);
            return false;
        }

        long pixels = (long)width * (long)height;
        if (pixels > limits.MaxRasterLayerPixels)
        {
            Report(context, paint, DiagnosticDescriptors.RasterLayerLimitReached, [new("limit", nameof(RasterLimits.MaxRasterLayerPixels)), new("configured", MessageText.Invariant(limits.MaxRasterLayerPixels)), new("observed", MessageText.Invariant(pixels))]);
            return false;
        }

        return true;
    }

    private static string Format(double value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static void Report(RenderContext context, ShapeGradientPaint paint, DiagnosticDescriptor descriptor, KeyValuePair<string, string>[] details)
    {
        DiagnosticsReporter reporter = context.Diagnostics;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        int pageIndex = context.Page?.Info.Index ?? -1;
        KeyValuePair<string, string>[] arguments =
        [
            .. details,
            new("command", MessageText.Invariant(context.CommandIndex)),
            new("action", "shape gradient skipped"),
        ];
        reporter.Report(
            descriptor,
            context.Location,
            arguments,
            deduplicationKey: string.Concat(MessageText.Invariant(pageIndex), "|ShapeGradient|", descriptor.Code.Value, "|", paint.GetHashCode().ToString("x8", CultureInfo.InvariantCulture)),
            elementRef: context.State.ElementRef);
    }

    // The bounding box of a rectangle under a matrix, in the row-vector convention, computed in double precision.
    private static (double MinX, double MinY, double MaxX, double MaxY) DeviceBounds(RectangleF rect, Matrix3x2 m)
    {
        double x0 = rect.X;
        double y0 = rect.Y;
        double x1 = x0 + rect.Width;
        double y1 = y0 + rect.Height;
        (double ax, double ay) = Map(m, x0, y0);
        (double bx, double by) = Map(m, x1, y0);
        (double cx, double cy) = Map(m, x1, y1);
        (double dx, double dy) = Map(m, x0, y1);
        return (
            Math.Min(Math.Min(ax, bx), Math.Min(cx, dx)),
            Math.Min(Math.Min(ay, by), Math.Min(cy, dy)),
            Math.Max(Math.Max(ax, bx), Math.Max(cx, dx)),
            Math.Max(Math.Max(ay, by), Math.Max(cy, dy)));
    }

    private static (double X, double Y) Map(Matrix3x2 m, double x, double y)
    {
        return ((x * m.M11) + (y * m.M21) + m.M31, (x * m.M12) + (y * m.M22) + m.M32);
    }

    // The focus rectangle mapped to the device: the parallelogram origin + a × edgeA + b × edgeB with a and b in [0, 1].
    private readonly struct FocusGeometry
    {
        private readonly double _originX;
        private readonly double _originY;
        private readonly double _aX;
        private readonly double _aY;
        private readonly double _bX;
        private readonly double _bY;
        private readonly double _determinant;

        private FocusGeometry(double originX, double originY, double aX, double aY, double bX, double bY)
        {
            _originX = originX;
            _originY = originY;
            _aX = aX;
            _aY = aY;
            _bX = bX;
            _bY = bY;
            _determinant = (aX * bY) - (aY * bX);
        }

        internal bool IsFinite => double.IsFinite(_originX) && double.IsFinite(_originY) && double.IsFinite(_aX) && double.IsFinite(_aY)
            && double.IsFinite(_bX) && double.IsFinite(_bY) && double.IsFinite(_determinant);

        internal static FocusGeometry Create(RectangleF focus, Matrix3x2 m)
        {
            (double originX, double originY) = Map(m, focus.X, focus.Y);
            double width = focus.Width;
            double height = focus.Height;
            return new FocusGeometry(originX, originY, width * m.M11, width * m.M12, height * m.M21, height * m.M22);
        }

        // The distance from a device point to the parallelogram: 0 inside it, otherwise the distance to the nearest of its four sides. A
        // focus without area (a segment or a point) has no inside, and the distance to its sides is the distance to it.
        internal double Distance(double x, double y)
        {
            double rx = x - _originX;
            double ry = y - _originY;
            if (_determinant != 0.0)
            {
                double a = ((rx * _bY) - (ry * _bX)) / _determinant;
                double b = ((_aX * ry) - (_aY * rx)) / _determinant;
                if (a >= 0.0 && a <= 1.0 && b >= 0.0 && b <= 1.0)
                {
                    return 0.0;
                }
            }

            double best = SegmentSquared(rx, ry, 0.0, 0.0, _aX, _aY);
            best = Math.Min(best, SegmentSquared(rx, ry, 0.0, 0.0, _bX, _bY));
            best = Math.Min(best, SegmentSquared(rx, ry, _aX, _aY, _bX, _bY));
            best = Math.Min(best, SegmentSquared(rx, ry, _bX, _bY, _aX, _aY));
            return Math.Sqrt(best);
        }

        // The squared distance from a point to the segment from (sx, sy) to (sx + dx, sy + dy).
        private static double SegmentSquared(double px, double py, double sx, double sy, double dx, double dy)
        {
            double qx = px - sx;
            double qy = py - sy;
            double length = (dx * dx) + (dy * dy);
            double f = length > 0.0 ? Math.Clamp(((qx * dx) + (qy * dy)) / length, 0.0, 1.0) : 0.0;
            double ex = qx - (f * dx);
            double ey = qy - (f * dy);
            return (ex * ex) + (ey * ey);
        }
    }
}

/// <summary>
/// The maps of the shape gradients of one page (T25.03.06), keyed by the paint and the matrix from paint space to the device, so that a
/// paint that fills and strokes the same shape builds its map once. The index maps are rented from the buffer pool of the budget and
/// returned when the page ends (<see cref="Dispose"/>); once the maps that are kept reach <see cref="MaxCachedBytes"/>, they are returned
/// before another is built. A shader never outlives the command that created it, and building a map draws no other command, so no shader
/// holds a map that is returned this way. The cache belongs to one render on one thread.
/// </summary>
internal sealed class ShapeGradientCache : IDisposable
{
    /// <summary>The most bytes of index maps that one page keeps: 64 MiB.</summary>
    internal const long MaxCachedBytes = 64L * 1024 * 1024;

    private readonly Dictionary<MapKey, ShapeGradientMap> _maps = [];
    private long _cachedBytes;

    /// <summary>Gets the number of maps that were built.</summary>
    internal int Builds { get; private set; }

    /// <summary>Gets the number of requests that the cache served.</summary>
    internal int Hits { get; private set; }

    /// <summary>Gets the number of maps that are kept.</summary>
    internal int CachedCount => _maps.Count;

    /// <summary>Gets the map of a shape gradient under a matrix, building it when the page has none yet.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="paint">The paint.</param>
    /// <param name="boundary">The boundary path of the paint.</param>
    /// <param name="paintToDevice">The paint transform times the current transform.</param>
    /// <param name="map">The map when the method returns <see langword="true"/>; <see langword="null"/> otherwise.</param>
    /// <returns><see langword="false"/> when the paint draws nothing (reported).</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The map does not fit in the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled while the map was built.</exception>
    internal bool TryGetMap(RenderContext context, ShapeGradientPaint paint, Path boundary, Matrix3x2 paintToDevice, out ShapeGradientMap? map)
    {
        var key = new MapKey(paint, paintToDevice);
        if (_maps.TryGetValue(key, out map))
        {
            Hits++;
            return true;
        }

        if (_cachedBytes >= MaxCachedBytes)
        {
            Clear();
        }

        map = ShapeGradientMap.Build(context, paint, boundary, paintToDevice);
        if (map is null)
        {
            return false;
        }

        _maps.Add(key, map);
        _cachedBytes += map.Bytes;
        Builds++;
        return true;
    }

    /// <summary>Returns every map to the pool.</summary>
    public void Dispose()
    {
        Clear();
    }

    private void Clear()
    {
        foreach (ShapeGradientMap map in _maps.Values)
        {
            map.Dispose();
        }

        _maps.Clear();
        _cachedBytes = 0;
    }

    private readonly record struct MapKey(ShapeGradientPaint Paint, Matrix3x2 PaintToDevice);
}
