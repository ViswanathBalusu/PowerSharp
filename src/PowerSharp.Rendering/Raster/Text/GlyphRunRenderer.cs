// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Surfaces;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Raster.Text;

/// <summary>
/// Draws the fill of a <c>DrawGlyphRun</c> command and gives <c>PushClipGlyphs</c> the outline of its run, both from the same quantized
/// glyph placement (spec 25 section 4.5, FR-RAS-090, FR-RAS-094, FR-RAS-073, T25.10.01).
/// </summary>
/// <remarks>
/// <para>
/// <b>Outlines.</b> The em-unit outline of each glyph comes from <see cref="IFontFaceRef.GetOutline(uint)"/>, which the faces of
/// <c>PowerSharp.Text</c> serve from the shared outline cache; the renderer asks a face for each glyph ID at most once per page and keeps the
/// outline until the page ends, so a glyph that a page repeats is fetched once per render. A run with a synthetic bold width uses the
/// emboldened outline of <see cref="SyntheticStyle.EmboldenOutline(Path, float)"/>, also once per glyph.
/// </para>
/// <para>
/// <b>Placement.</b> The matrix of glyph i is the one of <see cref="GlyphRunGeometry.CopyGlyphTransforms"/> (em size, origin, offset,
/// orientation and oblique skew) times the current transform, quantized by <see cref="GlyphPlacement"/>: em size to 1/64 pixel, the
/// normalized 2 × 2 part to 1/4096 and the origin to a whole pixel plus a phase of 1/4 pixel (FR-RAS-093, with or without a cache).
/// </para>
/// <para>
/// <b>One mask per glyph.</b> Each glyph is rasterized on its own in the local frame of its whole pixel: the outline is flattened under
/// <see cref="GlyphPlacement.LocalTransform"/>, its vertices are put on the 24.8 grid of the coverage walk (round half to even, as
/// <see cref="FixedPoint.ToFixed(double)"/> does, so the walk sees the same values it would anyway), and the cells are swept into rows of
/// non-zero coverage with the analytic coverage of the fills (FR-RAS-041, FR-RAS-042): no hinting, no gamma and no contrast adjustment
/// (FR-RAS-094). The rows are this glyph's coverage mask in run-length form; they are moved by the whole pixel, multiplied by the clip
/// mask and composited source-over with the fill paint, glyph after glyph in visual order. Because the vertices are on the grid, moving
/// the mask by a whole pixel gives exactly the coverage of the glyph rasterized in place, so a cached mask (T25.10.05) cannot differ from
/// one rasterized again. With <c>Antialias</c> off, coverage is sampled at pixel centres (FR-RAS-043).
/// </para>
/// <para>
/// <b>Glyph clips.</b> <see cref="TryBuildDeviceOutline"/> gives the clip of a run as one device-space path made of the same gridded
/// vertices moved by the same whole pixels, so the clip of a run and the fill of that run cover exactly the same pixels (inside the
/// surface; where a glyph is cut by the edge of the surface or the clip, each is cut on its own).
/// </para>
/// <para>
/// <b>Paints.</b> A <see cref="SolidPaint"/> fills the glyphs with its colour quantized and premultiplied as a <c>FillPath</c> does. The
/// other paint kinds draw nothing until the shaders of the paint tasks of S25.03 are wired in here. The stroke of a run is drawn by
/// T25.10.04; a run without a fill draws nothing here and looks up no outline.
/// </para>
/// <para>
/// <b>Allocation.</b> The buffers are rented from the memory budget and kept from glyph to glyph and run to run; the
/// <see cref="RenderContext"/> creates the renderer with the first glyph command of a page and disposes it when the page ends. A renderer
/// belongs to one render on one thread.
/// </para>
/// </remarks>
internal sealed class GlyphRunRenderer : IDisposable
{
    private readonly ResourceBudget _budget;
    private readonly DeviceFlattener _flattener = new();
    private readonly EdgeList _flattened;
    private readonly EdgeList _edges;
    private readonly FixedEdgeList _fixedEdges;
    private readonly CellBuffer _cells;
    private readonly SpanList _spans;
    private readonly SpanList _placed;
    private readonly SpanList _clipped;
    private readonly Dictionary<OutlineKey, Path> _outlines = [];
    private RentedBuffer<Matrix3x2>? _transforms;

    /// <summary>Initializes a renderer whose buffers are rented from a budget.</summary>
    /// <param name="budget">The resource budget of the render.</param>
    /// <param name="simd">The kernels that the compositor uses.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    internal GlyphRunRenderer(ResourceBudget budget, RasterSimd simd)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _budget = budget;
        _flattened = new EdgeList(budget);
        _edges = new EdgeList(budget);
        _fixedEdges = new FixedEdgeList(budget);
        _cells = new CellBuffer(budget);
        _spans = new SpanList(budget);
        _placed = new SpanList(budget);
        _clipped = new SpanList(budget);
        Compositor = new SpanCompositor(simd);
    }

    /// <summary>Gets the compositor, whose counters tell what the glyph fills did.</summary>
    internal SpanCompositor Compositor { get; }

    /// <summary>
    /// Fills the glyphs of a command into <see cref="RasterState.Target"/> of the context. Does nothing for a run without a fill, a paint
    /// that is not solid, a run without glyphs and a clip that leaves no pixel.
    /// </summary>
    /// <param name="context">The context of the render, with the current state.</param>
    /// <param name="command">The command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    internal void Draw(RenderContext context, DrawGlyphRunView command)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Neither fill nor stroke: nothing is drawn and no outline is looked up (FR-RAS-095). The stroke is T25.10.04.
        if (command.FillPaint is not { } fillPaint
            || context.Page is not { } page
            || !page.Resources.GlyphRuns.TryGet(command.GlyphRun, out object? resource)
            || resource is not GlyphRun run
            || run.GlyphCount == 0
            || !page.Resources.Paints.TryGet(fillPaint, out Paint? paint)
            || !TryGetSource(context, paint, out SpanSource source)
            || context.State.IsClipEmpty)
        {
            return;
        }

        RectClip region = DrawRegion(context);
        SyntheticStyle style = GlyphClipBuilder.StyleOf(run);
        if (region.IsEmpty || !TryPlaceRun(context, Opcode.DrawGlyphRun, run, style, out int count))
        {
            return;
        }

        Matrix3x2 current = context.State.Transform;
        bool aliased = AliasedScanConverter.IsAliased(context, clipAntialias: true);
        bool resolved = false;
        ClipView clip = default;
        int sinceCheck = 0;
        for (int i = 0; i < count; i++)
        {
            Matrix3x2 glyph = _transforms!.Array[i];
            if (!TryRasterizeGlyph(context, run.Face, run.GetGlyphId(i), style, in glyph, in current, region, aliased, out GlyphPlacement placement))
            {
                continue;
            }

            // The mask of a clip is built by the first glyph that has pixels to change (FR-RAS-074); a clip that turns out to leave nothing
            // skips the run.
            if (!resolved)
            {
                if (!context.Clips.TryResolve(context, out clip))
                {
                    return;
                }

                resolved = true;
            }

            CompositeGlyph(context, placement, aliased, clip.Mask, in source, ref sinceCheck);
        }
    }

    /// <summary>
    /// Builds the outline of the run of a <c>PushClipGlyphs</c> in device space: every glyph flattened with its quantized placement, its
    /// vertices on the 24.8 grid and moved by its whole pixel, exactly as <see cref="Draw"/> rasterizes it, in visual order. The clip stack
    /// fills it with the non-zero rule and the identity transform.
    /// </summary>
    /// <param name="context">The context of the render, with the current transform.</param>
    /// <param name="run">The glyph run.</param>
    /// <param name="style">The synthetic style of the run.</param>
    /// <param name="outline">The device-space outline of the run; <see cref="Path.Empty"/> for a run whose glyphs draw nothing, and when the result is <see langword="false"/>.</param>
    /// <returns><see langword="false"/> when the glyphs cannot be placed (reported as <c>PS2503</c>); the clip is then empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    internal bool TryBuildDeviceOutline(RenderContext context, GlyphRun run, SyntheticStyle style, out Path outline)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(run);
        outline = Path.Empty;
        if (run.GlyphCount == 0)
        {
            return true;
        }

        if (!TryPlaceRun(context, Opcode.PushClipGlyphs, run, style, out int count))
        {
            return false;
        }

        Matrix3x2 current = context.State.Transform;
        var builder = new PathBuilder();
        for (int i = 0; i < count; i++)
        {
            Path glyphOutline = OutlineOf(run.Face, run.GetGlyphId(i), style.BoldWidth);
            if (glyphOutline.IsEmpty || !GlyphPlacement.TryCreate(in _transforms!.Array[i], in current, out GlyphPlacement placement))
            {
                continue;
            }

            FlattenLocal(glyphOutline, placement);
            if (_edges.HasNonFinite)
            {
                HandlerGuards.ReportNonFinite(context, Opcode.PushClipGlyphs, "glyph outlines");
                return false;
            }

            AppendDevice(builder, _edges.Edges, placement.WholeX, placement.WholeY);
        }

        outline = builder.ToPath();
        return true;
    }

    /// <summary>Returns the buffers to the budget and forgets the outlines of the page.</summary>
    public void Dispose()
    {
        _outlines.Clear();
        _transforms?.Dispose();
        _transforms = null;
        _clipped.Dispose();
        _placed.Dispose();
        _spans.Dispose();
        _cells.Dispose();
        _fixedEdges.Dispose();
        _edges.Dispose();
        _flattened.Dispose();
    }

    // The source of the fill, from the shader factory as for FillPath, with the opacity of a layer that was flattened into its parent;
    // a transparent source draws nothing.
    private static bool TryGetSource(RenderContext context, Paint paint, out SpanSource source)
    {
        if (!ShaderFactory.TryCreate(paint, context.State.Transform, out source))
        {
            return false;
        }

        source = context.Layers.ApplyDirectOpacity(in source);
        return !source.IsTransparent;
    }

    // The pixels a glyph may change: the integer box of the clip stack, inside the surface that drawing goes to.
    private static RectClip DrawRegion(RenderContext context)
    {
        Surface target = context.State.Target;
        return context.Clips.Box.Intersect(new RectClip(0, 0, target.Width, target.Height));
    }

    // A rounding of a local coordinate to the 24.8 grid of the coverage walk, the halves to even like FixedPoint.ToFixed; exact in float for
    // coordinates below 2^15 pixels. NaN and infinities pass through, so that the path is still recognized as not finite.
    private static float Snap(float value)
    {
        return (float)(Math.Round(value * (double)FixedPoint.One, MidpointRounding.ToEven) / FixedPoint.One);
    }

    // Appends the gridded local edges of one glyph, moved by its whole pixel, as closed subpaths. The edges of a flattened path form closed
    // chains (each subpath ends with the edge back to its start), so a subpath starts where an edge does not begin at the end of the one
    // before it.
    private static void AppendDevice(PathBuilder builder, ReadOnlySpan<DeviceEdge> edges, int wholeX, int wholeY)
    {
        bool open = false;
        float lastX = 0f;
        float lastY = 0f;
        foreach (DeviceEdge edge in edges)
        {
            if (!open || edge.X0 != lastX || edge.Y0 != lastY)
            {
                builder.Close();
                builder.MoveTo(Device(edge.X0, edge.Y0, wholeX, wholeY));
                open = true;
            }

            builder.LineTo(Device(edge.X1, edge.Y1, wholeX, wholeY));
            lastX = edge.X1;
            lastY = edge.Y1;
        }

        builder.Close();
    }

    // A gridded local point moved by the whole pixel: exact while the device coordinate is below 2^15 pixels.
    private static Vector2 Device(float x, float y, int wholeX, int wholeY)
    {
        return new Vector2((float)(x + (double)wholeX), (float)(y + (double)wholeY));
    }

    // Writes the matrices of the glyphs of a run into the rented buffer. False, with PS2503, when a matrix leaves the range of a float.
    private bool TryPlaceRun(RenderContext context, Opcode opcode, GlyphRun run, SyntheticStyle style, out int count)
    {
        count = run.GlyphCount;
        if (_transforms is null || _transforms.Length < count)
        {
            _transforms?.Dispose();
            _transforms = null;
            _transforms = _budget.Buffers.Rent<Matrix3x2>(count);
        }

        try
        {
            GlyphRunGeometry.CopyGlyphTransforms(run, style, _transforms.Span);
        }
        catch (ArgumentException)
        {
            // An entry of a glyph matrix leaves the range of a float: the run cannot be placed.
            HandlerGuards.ReportNonFinite(context, opcode, opcode == Opcode.PushClipGlyphs ? "glyph outlines" : "glyph transforms");
            return false;
        }

        return true;
    }

    // The outline of a glyph in em units, emboldened when the style says so, fetched from the face once per page.
    private Path OutlineOf(IFontFaceRef face, uint glyphId, float boldWidth)
    {
        var key = new OutlineKey(face, glyphId, boldWidth);
        if (_outlines.TryGetValue(key, out Path? outline))
        {
            return outline;
        }

        outline = boldWidth > 0f
            ? SyntheticStyle.EmboldenOutline(OutlineOf(face, glyphId, 0f), boldWidth)
            : face.GetOutline(glyphId);
        _outlines.Add(key, outline);
        return outline;
    }

    // Flattens an outline in the local frame of its mask into _edges, every vertex on the 24.8 grid; edges that the grid makes empty are
    // left out.
    private void FlattenLocal(Path outline, GlyphPlacement placement)
    {
        _flattened.Clear();
        _edges.Clear();
        _flattener.Flatten(outline, placement.LocalTransform, _flattened);
        foreach (DeviceEdge edge in _flattened.Edges)
        {
            float x0 = Snap(edge.X0);
            float y0 = Snap(edge.Y0);
            float x1 = Snap(edge.X1);
            float y1 = Snap(edge.Y1);
            // A NaN compares unequal, so an edge that is not finite is kept for the PS2503 check.
            if (x0 != x1 || y0 != y1)
            {
                _edges.Add(x0, y0, x1, y1);
            }
        }
    }

    // Rasterizes one glyph into the cells, in its local frame, cut to the part of the draw region that it can reach. False when the glyph
    // has nothing to draw there (or cannot be drawn: PS2503).
    private bool TryRasterizeGlyph(
        RenderContext context,
        IFontFaceRef face,
        uint glyphId,
        SyntheticStyle style,
        in Matrix3x2 glyph,
        in Matrix3x2 current,
        RectClip region,
        bool aliased,
        out GlyphPlacement placement)
    {
        Path outline = OutlineOf(face, glyphId, style.BoldWidth);
        if (outline.IsEmpty || !GlyphPlacement.TryCreate(in glyph, in current, out placement))
        {
            placement = default;
            return false;
        }

        FlattenLocal(outline, placement);
        if (_edges.HasNonFinite)
        {
            HandlerGuards.ReportNonFinite(context, Opcode.DrawGlyphRun, "device coordinates");
            return false;
        }

        if (!_edges.HasBounds)
        {
            return false;
        }

        // The local box: the bounds of the gridded edges rounded outward, cut to the draw region moved into the local frame. Double
        // arithmetic, cut before the conversion: the whole pixel is at most 2^30 away, so every limit fits in an int.
        RectangleF bounds = _edges.Bounds;
        double left = Math.Max(Math.Floor((double)bounds.X), (double)region.Left - placement.WholeX);
        double top = Math.Max(Math.Floor((double)bounds.Y), (double)region.Top - placement.WholeY);
        double right = Math.Min(Math.Ceiling((double)bounds.X + bounds.Width), (double)region.Right - placement.WholeX);
        double bottom = Math.Min(Math.Ceiling((double)bounds.Y + bounds.Height), (double)region.Bottom - placement.WholeY);
        if (!(right > left) || !(bottom > top))
        {
            return false;
        }

        var box = new HandlerGuards.PixelBox(checked((int)left), checked((int)top), checked((int)right), checked((int)bottom));
        if (!EdgeClipper.TryClip(context, Opcode.DrawGlyphRun, _edges, in box, _fixedEdges) || _fixedEdges.Count == 0)
        {
            return false;
        }

        if (aliased)
        {
            AliasedScanConverter.Accumulate(_fixedEdges.Edges, in box, _cells);
        }
        else
        {
            CellAccumulator.Accumulate(_fixedEdges.Edges, in box, _cells);
        }

        return true;
    }

    // Sweeps the cells of one glyph row by row under the non-zero rule, moves each row by the whole pixel of the glyph, multiplies it by the
    // clip mask and composites it. Cancellation is checked before the first row and then every CancellationCheckRows rows of the run.
    private void CompositeGlyph(RenderContext context, GlyphPlacement placement, bool aliased, ClipMask? mask, in SpanSource source, ref int sinceCheck)
    {
        Surface target = context.State.Target;
        for (int y = _cells.Top; y < _cells.Bottom; y++)
        {
            if (sinceCheck == 0)
            {
                context.ThrowIfCancellationRequested();
            }

            sinceCheck = (sinceCheck + 1) % SpanCompositor.CancellationCheckRows;
            if (aliased)
            {
                AliasedScanConverter.SweepRow(_cells, y, FillRule.NonZero, _spans);
            }
            else
            {
                RowSweeper.SweepRow(_cells, y, FillRule.NonZero, _spans);
            }

            if (_spans.Count == 0)
            {
                continue;
            }

            // The box of the cells lies in the draw region moved by the whole pixel, so these sums are inside the surface.
            int deviceY = y + placement.WholeY;
            _placed.Clear();
            foreach (CoverageSpan span in _spans.Spans)
            {
                _placed.Add(span.X + placement.WholeX, span.Length, span.Coverage);
            }

            if (mask is null)
            {
                Compositor.CompositeRow(target, deviceY, _placed.Spans, in source);
            }
            else
            {
                mask.Apply(deviceY, _placed.Spans, _clipped);
                Compositor.CompositeRow(target, deviceY, _clipped.Spans, in source);
            }
        }
    }

    // The face, glyph and bold width of a cached outline. Faces compare by reference: a face is immutable, and its outlines are its own.
    private readonly struct OutlineKey : IEquatable<OutlineKey>
    {
        private readonly IFontFaceRef _face;
        private readonly uint _glyphId;
        private readonly float _boldWidth;

        internal OutlineKey(IFontFaceRef face, uint glyphId, float boldWidth)
        {
            _face = face;
            _glyphId = glyphId;
            _boldWidth = boldWidth;
        }

        public bool Equals(OutlineKey other)
        {
            return ReferenceEquals(_face, other._face) && _glyphId == other._glyphId && _boldWidth.Equals(other._boldWidth);
        }

        public override bool Equals(object? obj)
        {
            return obj is OutlineKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(RuntimeHelpers.GetHashCode(_face), _glyphId, _boldWidth);
        }
    }
}
