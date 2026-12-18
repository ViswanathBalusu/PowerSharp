// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;

namespace PowerSharp.Rendering.Raster.Compositing;

/// <summary>
/// Draws a <c>FillPath</c> command with a solid paint end to end: flattens the path in device space, clips and converts its edges to
/// fixed point, accumulates the cells, sweeps each row under the fill rule and composites the spans with the
/// <see cref="SpanCompositor"/> (spec 25 sections 6.2 to 6.4, FR-RAS-040 to FR-RAS-046, T25.01.06).
/// </summary>
/// <remarks>
/// <para>
/// <b>Paint.</b> A <see cref="SolidPaint"/> is quantized with <see cref="ColorFExtensions.ToRgba8"/> and premultiplied with
/// <see cref="Div255"/> once per command, and the compositor uses its constant-colour path (so an opaque colour takes the fill fast path
/// and a transparent one draws nothing). The other paint kinds are drawn by the paint tasks of S25.03 and later; until then they draw
/// nothing.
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

    /// <summary>Converts the straight-alpha colour of a solid paint to the constant source of the compositor.</summary>
    /// <param name="color">The colour of the paint.</param>
    /// <returns>The premultiplied 8-bit colour: each channel div255(channel × alpha) of the quantized colour.</returns>
    internal static SpanSource SolidSource(ColorF color)
    {
        Rgba32 rgba = color.ToRgba8();
        return SpanSource.Solid(
            Div255.Multiply(rgba.R, rgba.A),
            Div255.Multiply(rgba.G, rgba.A),
            Div255.Multiply(rgba.B, rgba.A),
            rgba.A);
    }

    /// <summary>
    /// Fills the path of a command into <see cref="RasterState.Target"/> of the context. Does nothing for a paint that is not solid and for
    /// a command that the guards refuse.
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
            || paint is not SolidPaint solid
            || !page.Resources.Paths.TryGet(command.Path, out Path? path)
            || !HandlerGuards.TryGetFillBox(context, command, out HandlerGuards.PixelBox box))
        {
            return;
        }

        SpanSource source = SolidSource(solid.Color);
        if (source.IsTransparent)
        {
            return;
        }

        // The pixels the fill may change: the box of the path, cut to the integer box of the clip stack, which is exact where the box of
        // the guard is rounded outward (FR-RAS-071).
        RectClip drawBox = new RectClip(box.Left, box.Top, box.Right, box.Bottom).Intersect(context.Clips.Box);
        if (drawBox.IsEmpty)
        {
            return;
        }

        box = new HandlerGuards.PixelBox(drawBox.Left, drawBox.Top, drawBox.Right, drawBox.Bottom);
        _edges.Clear();
        _flattener.Flatten(path, context.State.Transform, _edges);
        if (!EdgeClipper.TryClip(context, Opcode.FillPath, _edges, in box, _fixedEdges) || _fixedEdges.Count == 0)
        {
            return;
        }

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
            AliasedScanConverter.Accumulate(_fixedEdges.Edges, in box, _cells);
        }
        else
        {
            CellAccumulator.Accumulate(_fixedEdges.Edges, in box, _cells);
        }

        Compositor.Composite(context.State.Target, _cells, command.FillRule, _spans, in source, context, aliased, clip.Mask, _clippedSpans);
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
