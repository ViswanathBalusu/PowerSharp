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
using PowerSharp.Rendering.Raster.Surfaces;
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
    /// <param name="area">The pixels that will be shaded, or <see langword="null"/> for those of the surface that is being drawn.</param>
    /// <returns>
    /// <see langword="false"/> when the command must draw nothing: the paint space is singular or not finite (FR-DLS-037), the boundary path
    /// is missing, its device bounds are not finite (<c>PS2503</c>) or too large (<c>PS2502</c>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The map does not fit in the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled while the map was built.</exception>
    internal static bool TryCreate(RenderContext context, ShapeGradientPaint paint, Matrix3x2 transform, out SpanSource source, LayerRect? area = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(paint);
        source = default;
        if (!PaintSpaceMapper.TryCreate(paint, transform, out PaintSpaceMapper mapper)
            || context.Page is not { } page
            || !page.Resources.Paths.TryGet(paint.Boundary, out Path? boundary)
            || !context.ShapeGradients.TryGetMap(context, paint, boundary, mapper.PaintToDevice, out ShapeGradientMap? map, area))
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
    private readonly Window _window;

    private ShapeGradientMap(GradientLut lut, FocusGeometry focus, int left, int top, int width, int height, Window window, RentedBuffer<ushort>? indices)
    {
        _window = window;
        Lut = lut;
        _focus = focus;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        _indices = indices;
    }

    // The part of the box, in box coordinates, that lies in an area of device pixels.
    private readonly record struct Window(int Left, int Top, int Right, int Bottom)
    {
        internal int Width => Right - Left;

        internal int Height => Bottom - Top;

        internal bool IsEmpty => Width <= 0 || Height <= 0;

        internal static Window Of(int boxLeft, int boxTop, int width, int height, LayerRect area)
        {
            var window = new Window(
                (int)Math.Clamp((long)area.Left - boxLeft, 0, width),
                (int)Math.Clamp((long)area.Top - boxTop, 0, height),
                (int)Math.Clamp((long)area.Right - boxLeft, 0, width),
                (int)Math.Clamp((long)area.Bottom - boxTop, 0, height));
            return window.IsEmpty ? default : window;
        }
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
    internal long Bytes => (long)_window.Width * _window.Height * sizeof(ushort);

    /// <summary>Gets a value that tells whether the map holds every pixel of its box that is in an area of device pixels.</summary>
    /// <param name="area">The area.</param>
    internal bool Covers(LayerRect area)
    {
        var needed = Window.Of(Left, Top, Width, Height, area);
        return needed.IsEmpty || (needed.Left >= _window.Left && needed.Top >= _window.Top && needed.Right <= _window.Right && needed.Bottom <= _window.Bottom);
    }

    /// <summary>Gets the table index of a device pixel: from the map inside the box; 0 inside the focus and the last index elsewhere outside it. A pixel inside the box must be in the area that the map was built for.</summary>
    /// <param name="x">The device column.</param>
    /// <param name="y">The device row.</param>
    /// <returns>The index, 0 to <see cref="GradientLut.LastIndex"/>.</returns>
    internal int IndexAt(int x, int y)
    {
        long column = (long)x - Left;
        long row = (long)y - Top;
        if (_indices is not null && column >= _window.Left && column < _window.Right && row >= _window.Top && row < _window.Bottom)
        {
            return _indices.Array[((row - _window.Top) * _window.Width) + column - _window.Left];
        }

        // Outside the box every pixel is outside the shape: d_boundary = 0, so t is 1, or 0 when d_focus is 0 as well.
        return _focus.Distance(x + 0.5, y + 0.5) > 0.0 ? GradientLut.LastIndex : 0;
    }

    /// <summary>Builds the map of a shape gradient under a matrix from paint space to the device.</summary>
    /// <param name="context">The context of the render: its budget, limits, diagnostics and cancellation.</param>
    /// <param name="paint">The paint.</param>
    /// <param name="boundary">The boundary path of the paint, in paint space.</param>
    /// <param name="paintToDevice">The paint transform times the current transform; finite and invertible.</param>
    /// <param name="area">The pixels that will be read, or <see langword="null"/> for those of the surface that is being drawn.</param>
    /// <returns>The map, or <see langword="null"/> when the paint draws nothing (reported).</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static ShapeGradientMap? Build(RenderContext context, ShapeGradientPaint paint, Path boundary, Matrix3x2 paintToDevice, LayerRect? area = null)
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
            return new ShapeGradientMap(lut, focus, 0, 0, 0, 0, default, null);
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

        // Distances are exact over the whole box, but only the pixels that will be read are kept.
        var window = Window.Of(boxLeft, boxTop, width, height, area ?? SurfaceArea(context));
        ResourceBudget budget = context.Budget;
        using var cells = new CellBuffer(budget);
        if (!AccumulateBoundary(context, paint, boundary, paintToDevice, boxLeft, boxTop, width, height, cells))
        {
            return null;
        }

        RentedBuffer<ushort>? indices = window.IsEmpty ? null : BuildIndices(context, cells, focus, boxLeft, boxTop, width, height, window);
        return new ShapeGradientMap(lut, focus, boxLeft, boxTop, width, height, window, indices);
    }

    // The pixels of the surface that is being drawn.
    internal static LayerRect SurfaceArea(RenderContext context)
    {
        Surface surface = context.State.Target;
        return new LayerRect(0, 0, surface.Width, surface.Height);
    }

    // The table indices of the pixels of the window. A first transform runs along the rows: the squared distance to the nearest
    // outside pixel of the row, which follows from the runs of inside pixels alone. The second runs down the columns of the window.
    // No row farther from the window than the largest row distance inside it can be nearer, so only that band of rows takes part.
    private static RentedBuffer<ushort> BuildIndices(
        RenderContext context,
        CellBuffer cells,
        FocusGeometry focus,
        int boxLeft,
        int boxTop,
        int width,
        int height,
        Window window)
    {
        ResourceBudget budget = context.Budget;
        using var spans = new SpanList(budget);
        using RentedBuffer<long> lines = budget.Buffers.Rent<long>(window.Width);
        Span<long> line = lines.Span[..window.Width];
        long largest = 0;
        for (int y = window.Top; y < window.Bottom; y++)
        {
            CheckCancellation(context, y - window.Top);
            RowDistances(cells, spans, y, width, window.Left, line);
            foreach (long distance in line)
            {
                largest = Math.Max(largest, distance);
            }
        }

        int reach = largest == EuclideanDistanceTransform.Infinity ? height : (int)Math.Min(height, Math.Ceiling(Math.Sqrt(largest)));
        int bandTop = Math.Max(0, window.Top - reach);
        int band = (int)Math.Min(height, (long)window.Bottom + reach) - bandTop;

        using RentedBuffer<long> squared = budget.Buffers.Rent<long>(checked(window.Width * band));
        Span<long> grid = squared.Span;
        for (int row = 0; row < band; row++)
        {
            CheckCancellation(context, row);
            RowDistances(cells, spans, bandTop + row, width, window.Left, grid.Slice(row * window.Width, window.Width));
        }

        TransformColumns(context, grid, window.Width, band);

        RentedBuffer<ushort> indices = budget.Buffers.Rent<ushort>(checked(window.Width * window.Height));
        bool done = false;
        try
        {
            Span<ushort> map = indices.Span;
            for (int row = 0; row < window.Height; row++)
            {
                CheckCancellation(context, row);
                double centreY = boxTop + window.Top + row + 0.5;
                int start = row * window.Width;
                int from = (window.Top + row - bandTop) * window.Width;
                for (int column = 0; column < window.Width; column++)
                {
                    long distanceSquared = grid[from + column];
                    double toBoundary = distanceSquared == EuclideanDistanceTransform.Infinity ? double.PositiveInfinity : Math.Sqrt(distanceSquared);
                    double toFocus = focus.Distance(boxLeft + window.Left + column + 0.5, centreY);
                    map[start + column] = (ushort)IndexOf(toFocus, toBoundary);
                }
            }

            done = true;
            return indices;
        }
        finally
        {
            if (!done)
            {
                indices.Dispose();
            }
        }
    }

    private static void CheckCancellation(RenderContext context, int line)
    {
        if (line % SpanCompositor.CancellationCheckRows == 0)
        {
            context.ThrowIfCancellationRequested();
        }
    }

    // The squared distance along row y from each pixel, from column left of the box on, to the nearest pixel of the row that is not
    // inside: 0 for such a pixel itself. A pixel is inside when its coverage is at least 128.
    private static void RowDistances(CellBuffer cells, SpanList spans, int y, int width, int left, Span<long> distances)
    {
        distances.Clear();
        if (y < cells.Top || y >= cells.Bottom)
        {
            return;
        }

        RowSweeper.SweepRow(cells, y, FillRule.NonZero, spans);
        int runStart = 0;
        int runEnd = 0;
        foreach (CoverageSpan span in spans.Spans)
        {
            if (span.Coverage < 128)
            {
                continue;
            }

            int start = Math.Max(span.X, 0);
            int end = (int)Math.Min((long)span.X + span.Length, width);
            if (end <= start)
            {
                continue;
            }

            if (start > runEnd)
            {
                RunDistances(runStart, runEnd, width, left, distances);
                runStart = start;
            }

            runEnd = end;
        }

        RunDistances(runStart, runEnd, width, left, distances);
    }

    // The distances within the run [start, end) of inside pixels; an end of the run that is the end of the box has no pixel beyond it.
    private static void RunDistances(int start, int end, int width, int left, Span<long> distances)
    {
        int to = Math.Min(end, left + distances.Length);
        for (int x = Math.Max(start, left); x < to; x++)
        {
            long before = start > 0 ? x - start + 1 : long.MaxValue;
            long after = end < width ? end - x : long.MaxValue;
            long nearest = Math.Min(before, after);
            distances[x - left] = nearest == long.MaxValue ? EuclideanDistanceTransform.Infinity : nearest * nearest;
        }
    }

    // The column pass of the distance transform. A column equal to the one before it has the same result.
    private static void TransformColumns(RenderContext context, Span<long> grid, int width, int height)
    {
        ResourceBudget budget = context.Budget;
        using RentedBuffer<int> roots = budget.Buffers.Rent<int>(height);
        using RentedBuffer<double> bounds = budget.Buffers.Rent<double>(height + 1);
        using RentedBuffer<long> buffers = budget.Buffers.Rent<long>(checked(height * 3));
        Span<long> column = buffers.Span[..height];
        Span<long> previous = buffers.Span.Slice(height, height);
        Span<long> result = buffers.Span.Slice(height * 2, height);
        for (int x = 0; x < width; x++)
        {
            CheckCancellation(context, x);
            for (int y = 0; y < height; y++)
            {
                column[y] = grid[(y * width) + x];
            }

            if (x == 0 || !column.SequenceEqual(previous))
            {
                EuclideanDistanceTransform.Transform1D(column, result, roots.Span, bounds.Span);
                column.CopyTo(previous);
            }

            for (int y = 0; y < height; y++)
            {
                grid[(y * width) + x] = result[y];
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

    // The coverage cells of the boundary over the box. False when the flattened boundary has a coordinate that is not finite (reported).
    private static bool AccumulateBoundary(
        RenderContext context,
        ShapeGradientPaint paint,
        Path boundary,
        Matrix3x2 paintToDevice,
        int left,
        int top,
        int width,
        int height,
        CellBuffer cells)
    {
        ResourceBudget budget = context.Budget;
        using var edges = new EdgeList(budget);
        using var fixedEdges = new FixedEdgeList(budget);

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
    /// <param name="area">The pixels that will be shaded, or <see langword="null"/> for those of the surface that is being drawn.</param>
    /// <returns><see langword="false"/> when the paint draws nothing (reported).</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The map does not fit in the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled while the map was built.</exception>
    internal bool TryGetMap(RenderContext context, ShapeGradientPaint paint, Path boundary, Matrix3x2 paintToDevice, out ShapeGradientMap? map, LayerRect? area = null)
    {
        var key = new MapKey(paint, paintToDevice);
        LayerRect read = area ?? ShapeGradientMap.SurfaceArea(context);
        if (_maps.TryGetValue(key, out map))
        {
            if (map.Covers(read))
            {
                Hits++;
                return true;
            }

            // The map was built for other pixels, such as those of a smaller surface: build it again.
            _ = _maps.Remove(key);
            _cachedBytes -= map.Bytes;
            map.Dispose();
        }

        if (_cachedBytes >= MaxCachedBytes)
        {
            Clear();
        }

        map = ShapeGradientMap.Build(context, paint, boundary, paintToDevice, read);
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
