// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;
using PowerSharp.Rendering.Raster.Paints;

namespace PowerSharp.Rendering.Raster.Compositing;

/// <summary>
/// Draws a <c>FillPath</c> command with a solid paint end to end: flattens the path in device space, clips and converts its edges to
/// fixed point, accumulates the cells, sweeps each row under the fill rule and composites the spans with the
/// <see cref="SpanCompositor"/> (spec 25 sections 6.2 to 6.4, FR-RAS-040 to FR-RAS-046, T25.01.06).
/// </summary>
/// <remarks>
/// <para>
/// <b>Paint.</b> The <see cref="ShaderFactory"/> turns the paint of the command into the source of the compositor, once per command:
/// a <see cref="SolidPaint"/> becomes a constant premultiplied colour (<see cref="SolidShader"/>), so an opaque colour takes the fill fast
/// path and a transparent one draws nothing. A paint whose paint space cannot be inverted draws nothing (FR-DLS-037), and so does a
/// paint kind that the paint tasks of S25.03 have not implemented yet.
/// </para>
/// <para>
/// <b>Coverage.</b> With <c>RenderContext.Antialias</c> on, the cells of the walk are swept into 8-bit coverage; with it off the
/// pixel-centre crossings of <see cref="AliasedScanConverter"/> are swept instead, so every span has coverage 255 (FR-RAS-043).
/// </para>
/// <para>
/// <b>Clip.</b> The box of a fill is the device bounds of its path cut to the integer box of the <see cref="ClipStack"/> of the context, so
/// a pixel-aligned rectangular clip cuts a fill exactly and allocates no mask. Any other clip has a coverage mask, which is built by the
/// first fill that has pixels to change, and the coverage of every span is multiplied by it before compositing (FR-RAS-071, FR-RAS-072,
/// FR-RAS-074, T25.01.07). A fill inside an empty clip is skipped.
/// </para>
/// <para>
/// <b>Allocation.</b> The edge lists, the cell buffer and the span list are kept from fill to fill and rented from the memory budget, so
/// a page allocates no managed memory per path once they have grown to the largest one (NFR-RAS-003). The <see cref="RenderContext"/>
/// creates the renderer with its first fill and disposes it when the page ends. A renderer belongs to one render on one thread.
/// </para>
/// </remarks>
internal sealed class FillRenderer : IDisposable
{
    private readonly DeviceFlattener _flattener = new();
    private readonly EdgeList _edges;
    private readonly FixedEdgeList _fixedEdges;
    private readonly CellBuffer _cells;
    private readonly SpanList _spans;
    private readonly SpanList _clippedSpans;

    /// <summary>Initializes a renderer whose buffers are rented from a budget.</summary>
    /// <param name="budget">The resource budget of the render.</param>
    /// <param name="simd">The kernels that the compositor uses.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    internal FillRenderer(ResourceBudget budget, RasterSimd simd)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _edges = new EdgeList(budget);
        _fixedEdges = new FixedEdgeList(budget);
        _cells = new CellBuffer(budget);
        _spans = new SpanList(budget);
        _clippedSpans = new SpanList(budget);
        Compositor = new SpanCompositor(simd);
    }

    /// <summary>Gets the compositor, whose counters tell what the fills did.</summary>
    internal SpanCompositor Compositor { get; }

    /// <summary>
    /// Fills the path of a command into <see cref="RasterState.Target"/> of the context. Does nothing for a paint that the <see cref="ShaderFactory"/>
    /// has no source for and for a command that the guards refuse.
    /// </summary>
    /// <param name="context">The context of the render, with the current state.</param>
    /// <param name="command">The command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    internal void Fill(RenderContext context, FillPathView command)
    {
        ArgumentNullException.ThrowIfNull(context);
        DisplayList? page = context.Page;
        if (page is null
            || !page.Resources.Paints.TryGet(command.Paint, out Paint? paint)
            || !page.Resources.Paths.TryGet(command.Path, out Path? path)
            || !ShaderFactory.TryCreate(context, paint, context.State.Transform, out SpanSource source, box: path.Bounds)
            || !HandlerGuards.TryGetFillBox(context, command, out HandlerGuards.PixelBox box))
        {
            return;
        }

        source = context.Layers.ApplyDirectOpacity(in source, context.Simd.Kernels);
        if (source.IsTransparent)
        {
            return;
        }

        if (!TryCutToClip(context, ref box))
        {
            return;
        }

        _edges.Clear();
        _flattener.Flatten(path, context.State.Transform, _edges);
        Rasterize(context, Opcode.FillPath, in box, command.FillRule, in source);
    }

    /// <summary>
    /// Fills the closed contours of a polygon outline, such as the outline of a stroke (T25.02.01), with a paint source through the same
    /// coverage, clip and compositing steps as <see cref="Fill"/>.
    /// </summary>
    /// <param name="context">The context of the render, with the current state.</param>
    /// <param name="opcode">The command that draws, named in the diagnostics.</param>
    /// <param name="points">The points of all contours, in the space that <paramref name="transform"/> maps from.</param>
    /// <param name="contours">The contours as ranges of <paramref name="points"/>.</param>
    /// <param name="transform">The transform from the space of the points to device space.</param>
    /// <param name="box">The pixels that the outline may change, from <see cref="HandlerGuards"/>.</param>
    /// <param name="rule">The fill rule.</param>
    /// <param name="source">The source of the paint; a transparent one draws nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    internal void FillOutline(
        RenderContext context,
        Opcode opcode,
        ReadOnlySpan<Vector2> points,
        ReadOnlySpan<FlatSubpath> contours,
        in Matrix3x2 transform,
        HandlerGuards.PixelBox box,
        FillRule rule,
        in SpanSource source)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (source.IsTransparent || !TryCutToClip(context, ref box))
        {
            return;
        }

        _edges.Clear();
        DeviceFlattener.FlattenOutline(points, contours, transform, _edges);
        Rasterize(context, opcode, in box, rule, in source);
    }

    // The pixels a fill may change: the box of the path, cut to the integer box of the clip stack, which is exact where the box of the
    // guard is rounded outward (FR-RAS-071).
    private static bool TryCutToClip(RenderContext context, ref HandlerGuards.PixelBox box)
    {
        RectClip drawBox = new RectClip(box.Left, box.Top, box.Right, box.Bottom).Intersect(context.Clips.Box);
        if (drawBox.IsEmpty)
        {
            return false;
        }

        box = new HandlerGuards.PixelBox(drawBox.Left, drawBox.Top, drawBox.Right, drawBox.Bottom);
        return true;
    }

    // Draws the edges of the edge list: clips and converts them to fixed point, accumulates and sweeps the coverage and composites.
    private void Rasterize(RenderContext context, Opcode opcode, in HandlerGuards.PixelBox box, FillRule rule, in SpanSource source)
    {
        if (!EdgeClipper.TryClip(context, opcode, _edges, in box, _fixedEdges) || _fixedEdges.Count == 0)
        {
            return;
        }

        // The edges were cut at the box of the draw; the coverage is needed for the pixels that the surface keeps.
        RectClip window = new RectClip(box.Left, box.Top, box.Right, box.Bottom).Intersect(context.Clips.Window);
        if (window.IsEmpty)
        {
            return;
        }

        var kept = new HandlerGuards.PixelBox(window.Left, window.Top, window.Right, window.Bottom);

        // The mask of a clip is built here, by the first fill that has pixels to change (FR-RAS-074); a clip that turns out to leave
        // nothing skips the fill.
        if (!context.Clips.TryResolve(context, out ClipView clip))
        {
            return;
        }

        // Antialias off: the coverage of every pixel is 0 or 255 by the winding number at its centre (FR-RAS-043).
        bool aliased = AliasedScanConverter.IsAliased(context, clipAntialias: true);
        if (aliased)
        {
            AliasedScanConverter.Accumulate(_fixedEdges.Edges, in kept, _cells);
        }
        else
        {
            CellAccumulator.Accumulate(_fixedEdges.Edges, in kept, _cells);
        }

        Compositor.Composite(context.State.Target, _cells, rule, _spans, in source, context, aliased, clip.Mask, _clippedSpans);
    }

    /// <summary>Returns the buffers to the budget.</summary>
    public void Dispose()
    {
        _clippedSpans.Dispose();
        _spans.Dispose();
        _cells.Dispose();
        _fixedEdges.Dispose();
        _edges.Dispose();
    }
}
