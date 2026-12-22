// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Raster.Execution;

namespace PowerSharp.Rendering.Raster.Surfaces;

/// <summary>A rectangle of whole device pixels, <c>[Left, Right) × [Top, Bottom)</c>, in the device space of the page (spec 25 section 4.2, FR-RAS-023).</summary>
/// <param name="Left">The first column.</param>
/// <param name="Top">The first row.</param>
/// <param name="Right">The column after the last.</param>
/// <param name="Bottom">The row after the last.</param>
internal readonly record struct LayerRect(int Left, int Top, int Right, int Bottom)
{
    /// <summary>Gets a value that tells whether the rectangle has no pixel.</summary>
    internal bool IsEmpty => Right <= Left || Bottom <= Top;

    /// <summary>Gets the width in pixels, or 0 for an empty rectangle.</summary>
    internal int Width => IsEmpty ? 0 : checked(Right - Left);

    /// <summary>Gets the height in pixels, or 0 for an empty rectangle.</summary>
    internal int Height => IsEmpty ? 0 : checked(Bottom - Top);

    /// <summary>Gets the number of pixels, computed in 64 bits.</summary>
    internal long Area => IsEmpty ? 0L : checked((long)Width * Height);

    /// <summary>Gives the pixels that two rectangles share; the empty default when they share none.</summary>
    /// <param name="other">The other rectangle.</param>
    internal LayerRect Intersect(LayerRect other)
    {
        var shared = new LayerRect(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));
        return shared.IsEmpty ? default : shared;
    }

    /// <summary>Moves the rectangle by whole pixels.</summary>
    /// <param name="x">The columns to add.</param>
    /// <param name="y">The rows to add.</param>
    internal LayerRect Offset(int x, int y)
    {
        return IsEmpty ? default : new LayerRect(checked(Left + x), checked(Top + y), checked(Right + x), checked(Bottom + y));
    }

    /// <summary>Gets the rectangle of a page surface, whose origin is the origin of device space.</summary>
    /// <param name="surface">The page surface.</param>
    /// <returns>The rectangle <c>[0, width) × [0, height)</c>.</returns>
    internal static LayerRect OfPage(Surface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        return new LayerRect(0, 0, surface.Width, surface.Height);
    }
}

/// <summary>Where the content of a layer is drawn.</summary>
internal enum LayerPlacement
{
    /// <summary>The layer has no pixel inside the clip and its parent: its content is skipped, the scope stays balanced (FR-RAS-207).</summary>
    Empty,

    /// <summary>The layer has a surface of its own, which covers <see cref="LayerAllocation.Bounds"/>.</summary>
    Surface,

    /// <summary>
    /// A limit was reached (PS2502): the content is drawn directly into the parent with <see cref="LayerAllocation.Opacity"/> multiplied
    /// into each drawing command, and without effects, soft mask or blend mode.
    /// </summary>
    Direct,
}

/// <summary>Why a layer was drawn directly into its parent.</summary>
internal enum LayerFlattenReason
{
    /// <summary>The layer was not flattened.</summary>
    None,

    /// <summary>The layers were nested deeper than <c>MaxRasterLayerDepth</c>.</summary>
    Depth,

    /// <summary>The layer would have brought the live layer pixels above <c>MaxRasterLayerPixels</c>.</summary>
    Pixels,
}

/// <summary>
/// The surface decision for one layer: its device rectangle and either its surface or the instruction to draw directly into the parent.
/// Disposing it returns the surface and releases its pixels from the live count of its allocator; only the first call has an effect.
/// </summary>
internal sealed class LayerAllocation : IDisposable
{
    private readonly LayerSurfaceAllocator _owner;
    private readonly long _pixels;
    private bool _disposed;

    internal LayerAllocation(
        LayerSurfaceAllocator owner,
        LayerPlacement placement,
        LayerRect bounds,
        Surface? surface,
        float opacity,
        LayerFlattenReason reason)
    {
        _owner = owner;
        Placement = placement;
        Bounds = bounds;
        Surface = surface;
        Opacity = opacity;
        Reason = reason;
        _pixels = surface is null ? 0L : surface.Window.Area;
    }

    /// <summary>Gets where the content of the layer is drawn.</summary>
    internal LayerPlacement Placement { get; }

    /// <summary>
    /// Gets the device rectangle of the layer: the bounds hint (or the clip) intersected with the clip and the parent, rounded outward.
    /// For <see cref="LayerPlacement.Surface"/> it is the area that <see cref="Surface"/> covers, with its pixel (0, 0) at
    /// (<see cref="LayerRect.Left"/>, <see cref="LayerRect.Top"/>); for <see cref="LayerPlacement.Direct"/> it is the area the content can reach.
    /// </summary>
    internal LayerRect Bounds { get; }

    /// <summary>Gets the surface of the layer, or <see langword="null"/> unless <see cref="Placement"/> is <see cref="LayerPlacement.Surface"/>.</summary>
    internal Surface? Surface { get; }

    /// <summary>Gets the opacity of the layer, which a <see cref="LayerPlacement.Direct"/> layer multiplies into each drawing command of its content.</summary>
    internal float Opacity { get; }

    /// <summary>Gets why the layer is drawn directly, or <see cref="LayerFlattenReason.None"/>.</summary>
    internal LayerFlattenReason Reason { get; }

    /// <summary>Returns the surface, if the layer has one, and releases its pixels from the live count.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Surface?.Dispose();
        _owner.Release(_pixels);
    }
}

/// <summary>
/// Sizes and rents the surfaces of layers (spec 25 section 4.2 and 6.6, FR-RAS-023, FR-RAS-380, FR-RAS-382): a layer surface covers the
/// layer's bounds hint in device space, intersected with the clip and the parent and rounded outward to whole pixels, and a layer that
/// would exceed <c>MaxRasterLayerDepth</c> or <c>MaxRasterLayerPixels</c> is drawn directly into its parent with <c>PS2502</c>.
/// </summary>
/// <remarks>
/// <para>
/// One allocator belongs to one render and one thread: it counts the pixels of the layer surfaces that are live, which is what
/// <c>MaxRasterLayerPixels</c> limits. The contexts that draw the pattern tiles of a page share the allocator of the page, so the layers
/// of the page and those in its tiles count together. A layer in a surface that keeps a part of its pixels only
/// (<see cref="Surface.Window"/>) keeps the same part, and only the pixels that are kept count. The layer handler calls <see cref="Allocate"/> from its <c>PushLayer</c> hook, after the executor
/// pushed the layer state (so <see cref="RasterState.LayerDepth"/> counts the new layer), and disposes the returned
/// <see cref="LayerAllocation"/> when the layer is composited, whatever the outcome of the render.
/// </para>
/// <para>
/// The bounds hint is in the space of the <c>PushLayer</c> command, so it is transformed with the current transform of the state, in
/// double precision; without a hint the layer covers the clip bounds. The result is cut down by the clip bounds and the parent
/// rectangle while it is still a <see cref="double"/>, and only then rounded outward (the floor of the minimum, the ceiling of the
/// maximum) with checked conversions, so that extreme hints cannot overflow and the rectangle is always inside the parent. A layer
/// whose bounds are empty needs no surface (<see cref="LayerPlacement.Empty"/>).
/// </para>
/// <para>
/// The limits are checked in this order: depth first, then the live pixels. A layer that exceeds either needs no allocation, so the
/// allocator never throws for them; the memory budget is a different limit and surfaces as a
/// <see cref="ResourceLimitExceededException"/> from the pool, as for every surface.
/// </para>
/// </remarks>
internal sealed class LayerSurfaceAllocator
{
    private long _livePixels;

    /// <summary>Gets the number of pixels of the layer surfaces that are live: allocated and not yet disposed.</summary>
    internal long LivePixels => _livePixels;

    /// <summary>Decides where the content of a layer is drawn and rents its surface when it has one.</summary>
    /// <param name="context">The context of the render; its state must already hold the layer that is being opened.</param>
    /// <param name="layer">The parameters of the layer.</param>
    /// <param name="parent">The device rectangle of the surface that the layer composites onto: <see cref="LayerRect.OfPage"/> for a top-level layer, the bounds of the layer around it otherwise.</param>
    /// <param name="parentWindow">The part of the parent whose pixels are kept, or <see langword="null"/> for all of it.</param>
    /// <returns>The allocation; dispose it when the layer closes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The surface does not fit in <c>MemoryBudgetBytes</c> (PS0511).</exception>
    internal LayerAllocation Allocate(RenderContext context, LayerParams layer, LayerRect parent, LayerRect? parentWindow = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        RasterState state = context.State;
        LayerRect bounds = DeviceBounds(context, layer.Bounds, parent);
        LayerRect window = parentWindow ?? parent;
        if (window != parent && layer.Effects is { IsEmpty: false } effects)
        {
            // The effects bring pixels from around the kept ones into them.
            window = Effects.EffectReach.Grow(context, window, effects).Intersect(parent);
        }

        LayerRect kept = bounds.Intersect(window);
        if (kept.IsEmpty)
        {
            return new LayerAllocation(this, LayerPlacement.Empty, default, null, layer.Opacity, LayerFlattenReason.None);
        }

        RasterLimits limits = context.Limits;
        int depth = state.LayerDepth;
        if (depth > limits.MaxRasterLayerDepth)
        {
            ReportFlattened(context, nameof(RasterLimits.MaxRasterLayerDepth), limits.MaxRasterLayerDepth, depth, "depth");
            return new LayerAllocation(this, LayerPlacement.Direct, bounds, null, layer.Opacity, LayerFlattenReason.Depth);
        }

        long wouldBeLive = checked(_livePixels + kept.Area);
        if (wouldBeLive > limits.MaxRasterLayerPixels)
        {
            ReportFlattened(context, nameof(RasterLimits.MaxRasterLayerPixels), limits.MaxRasterLayerPixels, wouldBeLive, "pixels");
            return new LayerAllocation(this, LayerPlacement.Direct, bounds, null, layer.Opacity, LayerFlattenReason.Pixels);
        }

        Surface surface = context.Surfaces.Rent(bounds.Width, bounds.Height, kept.Offset(-bounds.Left, -bounds.Top));
        _livePixels = wouldBeLive;
        return new LayerAllocation(this, LayerPlacement.Surface, bounds, surface, layer.Opacity, LayerFlattenReason.None);
    }

    /// <summary>
    /// Gives the device rectangle of a layer: the bounds hint transformed with the current transform (the clip bounds without a hint),
    /// intersected with the clip bounds and the parent and rounded outward to whole pixels. Reports <c>PS2503</c> and returns an empty
    /// rectangle when the transform or the hint cannot be placed on the surface.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="hint">The bounds hint of the layer in the space of its command, or <see langword="null"/>.</param>
    /// <param name="parent">The device rectangle of the parent surface.</param>
    /// <returns>The rectangle; empty (<see cref="LayerRect.IsEmpty"/>) when the layer has no pixel.</returns>
    internal static LayerRect DeviceBounds(RenderContext context, RectangleF? hint, LayerRect parent)
    {
        ArgumentNullException.ThrowIfNull(context);
        RectangleF clip = context.State.ClipBounds;
        if (clip.IsEmpty || parent.IsEmpty || !clip.IsFinite)
        {
            return default;
        }

        double clipLeft = clip.X;
        double clipTop = clip.Y;
        double clipRight = clipLeft + clip.Width;
        double clipBottom = clipTop + clip.Height;
        double left = clipLeft;
        double top = clipTop;
        double right = clipRight;
        double bottom = clipBottom;
        if (hint is { } rect)
        {
            Matrix3x2 transform = context.State.Transform;
            if (!IsFinite(transform))
            {
                HandlerGuards.ReportNonFinite(context, Opcode.PushLayer, "transform");
                return default;
            }

            if (!rect.IsFinite)
            {
                HandlerGuards.ReportNonFinite(context, Opcode.PushLayer, "bounds");
                return default;
            }

            (double minX, double minY, double maxX, double maxY) = TransformedEdges(rect, transform);
            if (!double.IsFinite(minX) || !double.IsFinite(minY) || !double.IsFinite(maxX) || !double.IsFinite(maxY))
            {
                HandlerGuards.ReportNonFinite(context, Opcode.PushLayer, "device bounds");
                return default;
            }

            left = Math.Max(minX, clipLeft);
            top = Math.Max(minY, clipTop);
            right = Math.Min(maxX, clipRight);
            bottom = Math.Min(maxY, clipBottom);
        }

        left = Math.Max(left, parent.Left);
        top = Math.Max(top, parent.Top);
        right = Math.Min(right, parent.Right);
        bottom = Math.Min(bottom, parent.Bottom);
        if (!(right > left) || !(bottom > top))
        {
            return default;
        }

        // The numbers are inside the parent now, so the conversions cannot fail; they are checked all the same (FR-RAS-382). The ceiling
        // of a maximum that is inside the parent never exceeds the parent's edge, which is a whole number.
        var rounded = new LayerRect(
            checked((int)Math.Floor(left)),
            checked((int)Math.Floor(top)),
            checked((int)Math.Ceiling(right)),
            checked((int)Math.Ceiling(bottom)));
        return rounded.IsEmpty ? default : rounded;
    }

    /// <summary>Releases the pixels of a layer surface from the live count; called by <see cref="LayerAllocation.Dispose"/>.</summary>
    internal void Release(long pixels)
    {
        if (pixels > 0)
        {
            _livePixels = Math.Max(0L, _livePixels - pixels);
        }
    }

    private static void ReportFlattened(RenderContext context, string limit, long configured, long observed, string what)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.RasterLayerLimitReached;
        DiagnosticsReporter reporter = context.Diagnostics;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        int pageIndex = context.Page?.Info.Index ?? -1;
        reporter.Report(
            descriptor,
            context.Location,
            [
                new KeyValuePair<string, string>("limit", limit),
                new KeyValuePair<string, string>("configured", MessageText.Invariant(configured)),
                new KeyValuePair<string, string>("observed", MessageText.Invariant(observed)),
                new KeyValuePair<string, string>("command", MessageText.Invariant(context.CommandIndex)),
                new KeyValuePair<string, string>("action", "layer drawn into its parent"),
            ],
            deduplicationKey: string.Concat(MessageText.Invariant(pageIndex), "|PushLayer|", what),
            elementRef: context.State.ElementRef);
    }

    private static bool IsFinite(Matrix3x2 m)
    {
        return float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M21)
            && float.IsFinite(m.M22) && float.IsFinite(m.M31) && float.IsFinite(m.M32);
    }

    // The bounding box of a rectangle under a matrix in the row-vector convention, in double precision (a float product can leave the float range).
    private static (double MinX, double MinY, double MaxX, double MaxY) TransformedEdges(RectangleF rect, Matrix3x2 m)
    {
        double left = rect.X;
        double top = rect.Y;
        double right = left + rect.Width;
        double bottom = top + rect.Height;
        double a = m.M11;
        double b = m.M12;
        double c = m.M21;
        double d = m.M22;
        double e = m.M31;
        double f = m.M32;

        double x0 = (left * a) + (top * c) + e;
        double y0 = (left * b) + (top * d) + f;
        double x1 = (right * a) + (top * c) + e;
        double y1 = (right * b) + (top * d) + f;
        double x2 = (right * a) + (bottom * c) + e;
        double y2 = (right * b) + (bottom * d) + f;
        double x3 = (left * a) + (bottom * c) + e;
        double y3 = (left * b) + (bottom * d) + f;
        return (
            Math.Min(Math.Min(x0, x1), Math.Min(x2, x3)),
            Math.Min(Math.Min(y0, y1), Math.Min(y2, y3)),
            Math.Max(Math.Max(x0, x1), Math.Max(x2, x3)),
            Math.Max(Math.Max(y0, y1), Math.Max(y2, y3)));
    }
}
