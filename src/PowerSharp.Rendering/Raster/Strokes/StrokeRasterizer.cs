// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Paints;

namespace PowerSharp.Rendering.Raster.Strokes;

/// <summary>
/// Draws a <c>StrokePath</c> command: turns the stroke into an outline with the shared S03.03 stroker in user space
/// and fills the outline, mapped to device space, with the non-zero rule through the fill pipeline of S25.01 (spec 25 section 4.6,
/// FR-RAS-110 to FR-RAS-114, RR-RAS-005, RR-RAS-006, T25.02.01 to T25.02.04).
/// </summary>
/// <remarks>
/// <para>
/// <b>Outline.</b> <see cref="Stroker.Stroke(Path, StrokeStyle, Matrix3x2, float, IBufferWriter{Vector2}, IBufferWriter{FlatSubpath})"/> offsets
/// the flattened centreline by half the width on both sides in the user space of the path, with the joins, caps and the miter-to-bevel
/// fallback of the style: a miter join whose 1 ÷ sin(θ ÷ 2) exceeds the miter limit is a bevel (FR-RAS-114). The tolerance is
/// <see cref="StrokeTolerance"/>, 0.1 ÷ s_max, so that the outline is as accurate in device pixels under any scale. The outline points
/// are then mapped by the current transform exactly like the points of a filled path
/// (<see cref="PowerSharp.Rendering.Raster.Geometry.DeviceFlattener"/>), so that a non-uniform transform gives the elliptical pen of PDF and SVG.
/// </para>
/// <para>
/// <b>Dashes.</b> A dashed style is split into dashes by the <see cref="Dasher"/> inside the same call, along the centreline flattened
/// at the stroke tolerance, in user space so that dash lengths are in points (FR-RAS-113, T25.02.04). Every subpath restarts the pattern
/// at the dash offset taken modulo the pattern length, negative offsets counted back from the end of the pattern. Every dash end is
/// capped with the style's cap when <see cref="StrokeStyle.CapsOnDashes"/> is set, and otherwise only the ends that the dasher marks
/// as original subpath ends; a dash that crosses a corner keeps the corner as a join.
/// </para>
/// <para>
/// <b>Hairlines.</b> A stroke of width 0 is drawn by the <see cref="HairlineRasterizer"/>: a band one device pixel wide built in device
/// space, with flat caps and miter joins, dashed in user space first (FR-RAS-111, RR-RAS-006, T25.02.02).
/// </para>
/// <para>
/// <b>Thin strokes.</b> A stroke whose device width, width × √|det M|, is above 0 and below one pixel is outlined one device pixel wide
/// with the caps, joins and dashes of its style and in its full color
/// (<see cref="ThinStrokePolicy"/>, FR-RAS-112, T25.02.03).
/// </para>
/// <para>
/// <b>Fill.</b> The outline is made of closed polygons that all wind the same way, so the non-zero rule fills their union however the
/// path overlaps itself. The paint, the clip, the antialias flag and the compositing are those of a fill (<see cref="FillRenderer"/>).
/// The paint source comes from the <see cref="ShaderFactory"/> with the current transform, so a paint kind without a shader yet draws
/// nothing; the thin-stroke factor is multiplied into it, then the opacity of a flattened layer. A transform with s_max = 0 or without
/// a finite inverse draws nothing, silently, like a path without area, and so does a hairline under such a transform.
/// </para>
/// <para>
/// <b>Cache.</b> Within a page the user-space outline of a stroke is kept by path, stroke style and the exact 2 × 2 part of the transform
/// (<see cref="StrokeOutlineCache"/>, FR-RAS-115, T25.02.05), so that the same path stroked again under a translation skips the stroker
/// and the dasher and is only mapped and filled; the cached points are those that the stroker wrote, so the pixels do not depend on whether
/// the cache is used. Hairlines and thin strokes bypass it. The cache is dropped with the rasterizer when the page ends.
/// </para>
/// <para>
/// <b>Long dashed paths.</b> Of a subpath with more than <see cref="Dasher.MinDashesToClip"/> dashes only those are outlined that can reach the
/// pixels of the draw (FR-RAS-381, T25.15.05). The pattern still runs over the whole path, so the phase and the pixels are the same; an
/// outline that misses dashes is not cached.
/// </para>
/// <para>
/// <b>Allocation.</b> The outline buffers are rented from the memory budget and kept from stroke to stroke, and the one-pixel style of
/// the last thin stroke is kept for the next, so a page allocates no managed memory per stroke once the buffers have grown to the
/// largest outline (NFR-RAS-003); a cache entry is two rented arrays. A renderer belongs to one render on one thread.
/// </para>
/// </remarks>
internal sealed class StrokeRasterizer : IDisposable
{
    // The size of the first outline buffers: 1,024 points, 8 KiB; 64 contours.
    private const int InitialPoints = 1024;
    private const int InitialContours = 64;

    private readonly OutlineBuffer<Vector2> _points;
    private readonly OutlineBuffer<FlatSubpath> _contours;
    private readonly HairlineRasterizer _hairlines;
    private readonly StrokeOutlineCache _cache;

    // The page whose IDs the cache is keyed by.
    private DisplayList? _cachePage;

    // The style of the last thin stroke and its one-pixel copy.
    private StrokeStyle? _thinSource;
    private StrokeStyle? _thinStyle;

    /// <summary>Initializes a rasterizer whose outline buffers are rented from a budget.</summary>
    /// <param name="budget">The resource budget of the render.</param>
    /// <param name="outlineCacheBytes">
    /// The most bytes of stroke outline that the rasterizer keeps for the page (<see cref="StrokeOutlineCache"/>, FR-RAS-115); 0 disables
    /// the cache.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="outlineCacheBytes"/> is negative.</exception>
    internal StrokeRasterizer(ResourceBudget budget, long outlineCacheBytes = StrokeOutlineCache.DefaultCapacityBytes)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _points = new OutlineBuffer<Vector2>(budget, InitialPoints);
        _contours = new OutlineBuffer<FlatSubpath>(budget, InitialContours);
        _hairlines = new HairlineRasterizer(budget);
        _cache = new StrokeOutlineCache(budget, outlineCacheBytes);
    }

    /// <summary>Gets the cache of the stroke outlines of the page.</summary>
    internal StrokeOutlineCache OutlineCache => _cache;

    /// <summary>
    /// Strokes the path of a command into <see cref="RasterState.Target"/> of the context. Does nothing for a paint that the <see cref="ShaderFactory"/>
    /// has no source for, for a transform that cannot place a stroke and for a command that the guards refuse.
    /// </summary>
    /// <param name="context">The context of the render, with the current state.</param>
    /// <param name="command">The command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    internal void Stroke(RenderContext context, StrokePathView command)
    {
        ArgumentNullException.ThrowIfNull(context);
        DisplayList? page = context.Page;
        if (page is null
            || !page.Resources.Paints.TryGet(command.Paint, out Paint? paint)
            || !page.Resources.Paths.TryGet(command.Path, out Path? path)
            || !page.Resources.Strokes.TryGet(command.Stroke, out StrokeStyle? style))
        {
            return;
        }

        Matrix3x2 transform = context.State.Transform;
        if (!StrokeTolerance.TryFor(transform, out float tolerance))
        {
            return;
        }

        RectangleF area = path.Bounds;
        float outset = style.Width / 2;
        area = area.Inflate(outset, outset);
        if (!ShaderFactory.TryCreate(context, paint, transform, out SpanSource source, box: area))
        {
            return;
        }

        StrokeStyle outlineStyle = style;
        if (!style.IsHairline && ThinStrokePolicy.IsThin(style.Width, transform, out float thinWidth, out byte alphaFactor))
        {
            if (alphaFactor == 0)
            {
                return;
            }

            source = ThinStrokePolicy.Scale(in source, alphaFactor, context.Simd.Kernels);
            outlineStyle = ThinStyle(style, thinWidth);
        }

        source = context.Layers.ApplyDirectOpacity(in source, context.Simd.Kernels);
        if (source.IsTransparent
            || !HandlerGuards.TryGetStrokeBox(context, command, out HandlerGuards.PixelBox box))
        {
            return;
        }

        // Hairlines are built in device space and thin strokes take a style of their own, so only the outlines of the other strokes, which
        // are in user space under the style of the command, are kept (FR-RAS-115). Whether a stroke is thin depends on the 2 x 2 part of
        // the transform, which is part of the key, so a cached outline is never one of a thin stroke.
        bool cacheable = _cache.IsEnabled && !style.IsHairline && ReferenceEquals(outlineStyle, style);
        var key = default(StrokeOutlineCache.Key);
        ReadOnlySpan<Vector2> points = default;
        ReadOnlySpan<FlatSubpath> contours = default;
        bool hit = false;
        if (cacheable)
        {
            if (!ReferenceEquals(_cachePage, page))
            {
                // The IDs are those of one display list; the cache is normally cleared when its page ends, and this keeps it so if it is not.
                _cache.Clear();
                _cachePage = page;
            }

            key = StrokeOutlineCache.Key.For(command.Path, command.Stroke, in transform);
            hit = _cache.TryGet(key, out points, out contours);
        }

        Matrix3x2 outlineTransform = transform;
        if (!hit)
        {
            _points.Clear();
            _contours.Clear();
            bool leftOut = false;
            try
            {
                if (style.IsHairline)
                {
                    // The hairline outline is built in device space.
                    _hairlines.Outline(path, style, in transform, tolerance, _points, _contours, context.OutlinesEveryDash ? null : box);
                    outlineTransform = Matrix3x2.Identity;
                }
                else
                {
                    leftOut = Stroker.StrokeWithin(path, outlineStyle, tolerance, style.IsDashed && !context.OutlinesEveryDash ? ClipFor(box, 0.0, in transform) : null, _points, _contours);
                }
            }
            catch (ArgumentException)
            {
                // The transform was checked above, so the one reason left is an outline beyond the range of a float.
                HandlerGuards.ReportNonFinite(context, Opcode.StrokePath, "outline");
                return;
            }

            if (_contours.Count == 0)
            {
                return;
            }

            points = _points.WrittenSpan;
            contours = _contours.WrittenSpan;
            if (cacheable && !leftOut)
            {
                // An outline without the dashes outside this clip does not hold for another place of the page.
                _cache.Add(key, points, contours);
            }
        }

        context.Fills.FillOutline(context, Opcode.StrokePath, points, contours, in outlineTransform, box, FillRule.NonZero, in source);
    }

    /// <summary>Returns the buffers to the budget.</summary>
    public void Dispose()
    {
        _cache.Dispose();
        _cachePage = null;
        _hairlines.Dispose();
        _contours.Dispose();
        _points.Dispose();
    }

    /// <summary>
    /// Gets the rectangle in user space outside which dashes cannot reach the pixels of a box (FR-RAS-381), without the reach of a stroke that is outlined in user space.
    /// </summary>
    /// <param name="box">The pixels that are drawn.</param>
    /// <param name="deviceReach">How far, in pixels, an outline that is built in device space reaches from its centreline.</param>
    /// <param name="transform">The transform from user space to device space.</param>
    /// <returns>The rectangle, or <see langword="null"/> when the transform has no finite inverse.</returns>
    internal static DashClip? ClipFor(HandlerGuards.PixelBox box, double deviceReach, in Matrix3x2 transform)
    {
        // Two more pixels for the rounding of the coordinates to the grid of the coverage.
        DashClip device = new DashClip(box.Left, box.Top, box.Right, box.Bottom).Grow(deviceReach + 2.0);
        return DashClip.TryFromDevice(device, in transform, out DashClip clip) ? clip : null;
    }

    // The style of a thin stroke with the width of one device pixel and everything else of its own style; kept for the next thin stroke
    // with the same style and width.
    private StrokeStyle ThinStyle(StrokeStyle style, float width)
    {
        StrokeStyle? cached = _thinStyle;
        if (cached is null
            || !ReferenceEquals(_thinSource, style)
            || BitConverter.SingleToInt32Bits(cached.Width) != BitConverter.SingleToInt32Bits(width))
        {
            cached = new StrokeStyle(width, style.Cap, style.Join, style.MiterLimit, style.DashArray, style.DashOffset, style.CapsOnDashes);
            _thinSource = style;
            _thinStyle = cached;
        }

        return cached;
    }
}
