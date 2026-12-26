// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Strokes;
using PowerSharp.Rendering.Raster.Surfaces;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Raster.Text;

/// <summary>
/// Draws the fill and the stroke of a <c>DrawGlyphRun</c> command and gives <c>PushClipGlyphs</c> the outline of its run, all from the same
/// quantized glyph placement (spec 25 section 4.5, FR-RAS-090 to FR-RAS-092, FR-RAS-094, FR-RAS-095, FR-RAS-073; T25.10.01 to T25.10.04).
/// </summary>
/// <remarks>
/// <para>
/// <b>Outlines.</b> The em-unit outline of each glyph comes from <see cref="IFontFaceRef.GetOutline(uint)"/>, which the faces of
/// <c>PowerSharp.Text</c> serve from the shared outline cache; the renderer asks a face for each glyph ID at most once per page and keeps the
/// outline until the page ends, so a glyph that a page repeats is fetched once per render. A run with a synthetic bold width uses the
/// emboldened outline of <see cref="SyntheticGlyphs.MaskOutline"/> (the union of the glyph and its round-joined stroke of that width, from
/// <see cref="SyntheticStyle.EmboldenOutline(Path, float)"/>), also once per glyph and width (FR-RAS-091, T25.10.03).
/// </para>
/// <para>
/// <b>Placement.</b> The matrix of glyph i is the one of <see cref="GlyphRunGeometry.CopyGlyphTransforms"/> (em size, origin, offset,
/// orientation and oblique skew) times the current transform, quantized by <see cref="GlyphPlacement"/>: em size to 1/64 pixel, the
/// normalized 2 × 2 part to 1/4096 and the origin to a whole pixel plus a phase of 1/4 pixel (FR-RAS-093, with or without a cache). The
/// per-glyph offsets and the oblique skew are inside that matrix, so they apply before the quantization.
/// </para>
/// <para>
/// <b>Vertical runs (T25.10.02).</b> The glyph matrices of a vertical run follow S03.07: the pen of glyph i is
/// <see cref="GlyphRun.GetGlyphOrigin(int)"/> (the vertical advances of the glyphs before it plus its own offset, on the em-box centre line of
/// the column); an <see cref="VerticalGlyphForm.Upright"/> glyph keeps its orientation, centred on the centre line by half its horizontal
/// advance with its baseline an ascender below the pen; a <see cref="VerticalGlyphForm.Rotated90"/> glyph is turned a quarter turn clockwise
/// with its em box centred across the column. The renderer needs nothing of its own for this: every glyph is placed and drawn on its own,
/// in visual order, whatever its form, so a run that mixes the two forms renders glyph by glyph.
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
/// <b>Mask cache (T25.10.05).</b> When the context has a <see cref="GlyphMaskCache"/>, each glyph is placed first and looked up by its
/// <see cref="GlyphCacheKey"/> (the <see cref="GlyphMaskKey"/> of the glyph and whether coverage is aliased).
/// A hit gives the 8-bit mask of the whole glyph, which is turned back into the canonical spans of its rows and composited at the whole pixel,
/// so the compositor receives the same spans as after a sweep and the bytes are identical; the outline is not fetched, flattened or
/// swept. A miss rasterizes the glyph as without a cache, and a glyph that the clip box of the draw did not cut is stored while its rows
/// are composited. A glyph that the clip box cuts (a hit whose mask would leave the box, or a miss with a cut box) is rasterized and cut
/// as without a cache and is not stored, because clipping edges to the box is not guaranteed to leave the unclipped coverage of the pixels
/// inside it unchanged.
/// </para>
/// <para>
/// <b>Glyph clips.</b> <see cref="TryBuildDeviceOutline"/> gives the clip of a run as one device-space path made of the same gridded
/// vertices moved by the same whole pixels, so the clip of a run and the fill of that run cover exactly the same pixels (inside the
/// surface; where a glyph is cut by the edge of the surface or the clip, each is cut on its own).
/// </para>
/// <para>
/// <b>Paints.</b> The source of the fill and of the stroke comes from the <see cref="ShaderFactory"/> with the current transform, as for a
/// <c>FillPath</c>, with the opacity of a layer that was flattened into its parent; a paint kind without a shader, or a transparent source,
/// draws nothing.
/// </para>
/// <para>
/// <b>Strokes (T25.10.04).</b> When the command has a stroke, the glyph outlines (emboldened when the style says so) are placed with the same
/// quantized matrices as the fill, carried back into the space of the command through the inverse of the current transform, joined into
/// one centreline path of the run and stroked with the run's <see cref="StrokeStyle"/> and stroke paint after every glyph is filled
/// (FR-RAS-092). The stroke goes through the stroke pipeline of S25.02 as a <c>StrokePath</c> does: <see cref="Stroker"/> in the space of
/// the command with the tolerance of <see cref="StrokeTolerance"/>, then <see cref="FillRenderer.FillOutline"/> under the current
/// transform with the non-zero rule. So the stroke of a run is the stroke of the run's outline path: overlapping glyph strokes are one
/// shape, and a translucent stroke is not blended twice where two glyphs meet. Contours of a glyph are closed, as a font defines them.
/// A hairline stroke draws nothing until the hairline rasterizer of T25.02.02 is wired in, as for a <c>StrokePath</c>; a transform that
/// cannot place a stroke draws no stroke.
/// </para>
/// <para>
/// <b>Nothing to draw (FR-RAS-095).</b> A command with neither fill nor stroke returns before it reads the run, so it draws nothing and
/// looks up no outline; a fill or stroke whose paint gives no source is skipped before any outline is looked up, too.
/// </para>
/// <para>
/// <b>Allocation.</b> The buffers are rented from the memory budget and kept from glyph to glyph and run to run; the
/// <see cref="RenderContext"/> creates the renderer with the first glyph command of a page and disposes it when the page ends. A renderer
/// belongs to one render on one thread.
/// </para>
/// </remarks>
internal sealed class GlyphRunRenderer : IDisposable
{
    // The pad of a stroke box is capped, as HandlerGuards caps the pad of a StrokePath, so that the double arithmetic stays far from the
    // range of a double; a surface never has a side this long.
    private const double MaxStrokePad = 1e9;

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
    private RentedBuffer<FlatSubpath>? _contours;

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
    /// Draws the glyphs of a command into <see cref="RasterState.Target"/> of the context: the fill, then the stroke, with the synthetic
    /// style of the run (<see cref="GlyphClipBuilder.StyleOf"/>). Does nothing for a command with neither fill nor stroke, without looking
    /// up the run or any outline (FR-RAS-095).
    /// </summary>
    /// <param name="context">The context of the render, with the current state.</param>
    /// <param name="command">The command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    internal void Draw(RenderContext context, DrawGlyphRunView command)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Neither fill nor stroke: nothing is drawn and no outline is looked up (FR-RAS-095).
        if ((!command.HasFill && !command.HasStroke)
            || context.Page is not { } page
            || !page.Resources.GlyphRuns.TryGet(command.GlyphRun, out object? resource)
            || resource is not GlyphRun run)
        {
            return;
        }

        Draw(context, command, run, GlyphClipBuilder.StyleOf(run));
    }

    /// <summary>
    /// Draws a glyph run with a given synthetic style: fills every glyph with the fill paint of the command, glyph after glyph in visual
    /// order, then strokes the outlines of the run with its stroke style and stroke paint. A part whose paint or stroke style is missing,
    /// whose paint gives no source or whose stroke is a hairline is skipped; a run without glyphs and a clip that leaves no pixel draw
    /// nothing.
    /// </summary>
    /// <param name="context">The context of the render, with the current state and the page that holds the paints and strokes of the command.</param>
    /// <param name="command">The command.</param>
    /// <param name="run">The glyph run of the command.</param>
    /// <param name="style">The synthetic style of the run: its bold width emboldens the outlines and its oblique angle skews the glyph matrices.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    internal void Draw(RenderContext context, DrawGlyphRunView command, GlyphRun run, SyntheticStyle style)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(run);
        if (context.Page is not { } page || run.GlyphCount == 0 || context.State.IsClipEmpty)
        {
            return;
        }

        // The sources are made before any outline is looked up, so a part that draws nothing costs no lookup.
        bool fills = TryGetSource(context, page, command.FillPaint, out SpanSource fillSource);
        StrokeStyle? stroke = null;
        SpanSource strokeSource = default;
        bool strokes = command.Stroke is { } strokeId
            && page.Resources.Strokes.TryGet(strokeId, out stroke)
            && !stroke.IsHairline
            && TryGetSource(context, page, command.StrokePaint, out strokeSource);
        if ((!fills && !strokes) || !TryPlaceRun(context, Opcode.DrawGlyphRun, run, style, out int count))
        {
            return;
        }

        if (fills)
        {
            FillRun(context, run, style, count, in fillSource);
        }

        if (strokes)
        {
            StrokeRun(context, run, style, stroke!, count, in strokeSource);
        }
    }


    /// <summary>
    /// Builds the outline of the run of a <c>PushClipGlyphs</c> in device space: every glyph flattened with its quantized placement, its
    /// vertices on the 24.8 grid and moved by its whole pixel, exactly as <see cref="Draw(RenderContext, DrawGlyphRunView, GlyphRun, SyntheticStyle)"/>
    /// fills it, in visual order. The clip stack fills it with the non-zero rule and the identity transform.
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
        _contours?.Dispose();
        _contours = null;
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
        if (!ShaderFactory.TryCreate(context, paint, context.State.Transform, out source))
        {
            return false;
        }

        source = context.Layers.ApplyDirectOpacity(in source, context.Simd.Kernels);
        return !source.IsTransparent;
    }

    // The source of an optional paint of the command; false for no paint, a paint that does not exist and a source that draws nothing.
    private static bool TryGetSource(RenderContext context, DisplayList page, PaintId? id, out SpanSource source)
    {
        source = default;
        return id is { } paintId && page.Resources.Paints.TryGet(paintId, out Paint? paint) && TryGetSource(context, paint, out source);
    }

    // The inverse of the current transform in double precision, without negative zeros; false when it has none or it is not finite.
    private static bool TryInvert(in Matrix3x2 m, out DoubleMatrix inverse)
    {
        double a = m.M11;
        double b = m.M12;
        double c = m.M21;
        double d = m.M22;
        double e = m.M31;
        double f = m.M32;
        double determinant = (a * d) - (b * c);
        inverse = new DoubleMatrix(
            (d / determinant) + 0d,
            (-b / determinant) + 0d,
            (-c / determinant) + 0d,
            (a / determinant) + 0d,
            (((c * f) - (d * e)) / determinant) + 0d,
            (((b * e) - (a * f)) / determinant) + 0d);
        return determinant != 0d && inverse.IsFinite;
    }

    // Appends the subpaths of an em-unit outline mapped by a matrix, each closed (a glyph contour is closed, as a fill closes it). False when a
    // point leaves the range of a float.
    private static bool AppendClosed(PathBuilder builder, Path outline, in DoubleMatrix matrix)
    {
        ReadOnlySpan<Vector2> points = outline.Points;
        int next = 0;
        foreach (PathVerb verb in outline.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    builder.Close();
                    if (!matrix.TryMap(points[next++], out Vector2 start))
                    {
                        return false;
                    }

                    builder.MoveTo(start);
                    break;
                case PathVerb.LineTo:
                    if (!matrix.TryMap(points[next++], out Vector2 end))
                    {
                        return false;
                    }

                    builder.LineTo(end);
                    break;
                case PathVerb.QuadTo:
                    if (!matrix.TryMap(points[next], out Vector2 control) || !matrix.TryMap(points[next + 1], out Vector2 quadEnd))
                    {
                        return false;
                    }

                    builder.QuadTo(control, quadEnd);
                    next += 2;
                    break;
                case PathVerb.CubicTo:
                    if (!matrix.TryMap(points[next], out Vector2 first)
                        || !matrix.TryMap(points[next + 1], out Vector2 second)
                        || !matrix.TryMap(points[next + 2], out Vector2 cubicEnd))
                    {
                        return false;
                    }

                    builder.CubicTo(first, second, cubicEnd);
                    next += 3;
                    break;
                default:
                    builder.Close();
                    break;
            }
        }

        builder.Close();
        return true;
    }

    // Fills the glyphs of a placed run one after the other in visual order, each as its own coverage mask (T25.10.01).
    private void FillRun(RenderContext context, GlyphRun run, SyntheticStyle style, int count, in SpanSource source)
    {
        RectClip region = DrawRegion(context);
        if (region.IsEmpty)
        {
            return;
        }

        Matrix3x2 current = context.State.Transform;
        bool aliased = AliasedScanConverter.IsAliased(context, clipAntialias: true);
        GlyphMaskCache? cache = context.GlyphMasks is { IsEnabled: true } enabled ? enabled : null;
        int faceHash = cache is null ? 0 : run.Face.Identity.GetHashCode();
        bool resolved = false;
        ClipView clip = default;
        int sinceCheck = 0;
        for (int i = 0; i < count; i++)
        {
            Matrix3x2 glyph = _transforms!.Array[i];
            if (!TryRasterizeGlyph(
                context,
                run.Face,
                run.GetGlyphId(i),
                style,
                in glyph,
                in current,
                region,
                aliased,
                cache,
                faceHash,
                out GlyphPlacement placement,
                out GlyphMask? cached,
                out GlyphCacheKey? pending))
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

            if (cached is not null)
            {
                CompositeMask(context, placement, cached, clip.Mask, in source, ref sinceCheck);
            }
            else
            {
                CompositeGlyph(context, placement, aliased, clip.Mask, in source, ref sinceCheck, cache, pending);
            }
        }
    }

    // Strokes the outlines of a placed run after its fill (T25.10.04, FR-RAS-092): the centreline of the run in the space of the command, the
    // stroker in that space at the tolerance of a StrokePath, and the fill pipeline under the current transform with the non-zero rule.
    private void StrokeRun(RenderContext context, GlyphRun run, SyntheticStyle style, StrokeStyle stroke, int count, in SpanSource source)
    {
        Matrix3x2 transform = context.State.Transform;
        if (!StrokeTolerance.TryFor(transform, out float tolerance))
        {
            return;
        }

        if (!TryBuildStrokeCentreline(run, style, in transform, count, out Path centreline))
        {
            HandlerGuards.ReportNonFinite(context, Opcode.DrawGlyphRun, "glyph stroke outline");
            return;
        }

        // The pixels the stroke can reach, as for a StrokePath: the device bounds of the centreline widened by half the width times the
        // larger of the miter limit and 1.5, plus one pixel, cut to the clip.
        double reach = 0.5 * stroke.Width * Math.Max(stroke.MiterLimit, 1.5f);
        double pad = Math.Min((reach * StrokeTolerance.LargestScale(transform)) + 1.0, MaxStrokePad);
        if (centreline.IsEmpty
            || !HandlerGuards.TryGetBox(context, Opcode.DrawGlyphRun, centreline.Bounds, transform, double.IsNaN(pad) ? MaxStrokePad : pad, out HandlerGuards.PixelBox box))
        {
            return;
        }

        Path outline;
        try
        {
            outline = Stroker.Stroke(centreline, stroke, tolerance);
        }
        catch (ArgumentException)
        {
            // The style is not a hairline and the tolerance is valid, so the one reason left is an outline beyond the range of a float.
            HandlerGuards.ReportNonFinite(context, Opcode.DrawGlyphRun, "glyph stroke outline");
            return;
        }

        if (outline.IsEmpty)
        {
            return;
        }

        int contourCount = WriteContours(outline);
        context.Fills.FillOutline(
            context,
            Opcode.DrawGlyphRun,
            outline.Points,
            _contours!.Array.AsSpan(0, contourCount),
            in transform,
            box,
            FillRule.NonZero,
            in source);
    }

    // The centreline of the stroke of a run in the space of the command: every glyph outline (emboldened by the style) placed with the
    // quantized device matrix that its fill uses, carried back through the inverse of the current transform, every contour closed, in visual
    // order. False when the transform has no finite inverse or a point leaves the range of a float.
    private bool TryBuildStrokeCentreline(GlyphRun run, SyntheticStyle style, in Matrix3x2 transform, int count, out Path centreline)
    {
        centreline = Path.Empty;
        if (!TryInvert(in transform, out DoubleMatrix inverse))
        {
            return false;
        }

        var builder = new PathBuilder();
        for (int i = 0; i < count; i++)
        {
            Path outline = OutlineOf(run.Face, run.GetGlyphId(i), style.BoldWidth);
            if (outline.IsEmpty || !GlyphPlacement.TryCreate(in _transforms!.Array[i], in transform, out GlyphPlacement placement))
            {
                continue;
            }

            // The quantized matrix from em units to device pixels, as the fill uses it, then back to the space of the command, in double.
            DoubleMatrix user = DoubleMatrix.From(placement.DeviceTransform).Multiply(in inverse);
            if (!AppendClosed(builder, outline, in user))
            {
                return false;
            }
        }

        centreline = builder.ToPath();
        return true;
    }

    // Writes the contours of a stroke outline (closed polygons: a MoveTo, LineTos and a Close each) as point ranges into the rented contour
    // buffer and returns their number.
    private int WriteContours(Path outline)
    {
        int needed = Math.Max(outline.SubpathCount, 1);
        if (_contours is null || _contours.Length < needed)
        {
            _contours?.Dispose();
            _contours = null;
            _contours = _budget.Buffers.Rent<FlatSubpath>(needed);
        }

        Span<FlatSubpath> contours = _contours.Span;
        int count = 0;
        int point = 0;
        int start = 0;
        bool open = false;
        foreach (PathVerb verb in outline.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    if (open)
                    {
                        contours[count++] = new FlatSubpath(start, point - start, true);
                    }

                    start = point;
                    point++;
                    open = true;
                    break;
                case PathVerb.LineTo:
                    point++;
                    break;
                case PathVerb.QuadTo:
                    point += 2;
                    break;
                case PathVerb.CubicTo:
                    point += 3;
                    break;
                default:
                    if (open)
                    {
                        contours[count++] = new FlatSubpath(start, point - start, true);
                        open = false;
                    }

                    break;
            }
        }

        if (open)
        {
            contours[count++] = new FlatSubpath(start, point - start, true);
        }

        return count;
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
            ? SyntheticGlyphs.MaskOutline(OutlineOf(face, glyphId, 0f), boldWidth)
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
    //
    // With a glyph mask cache (T25.10.05) the glyph is placed first and looked up by its key. A hit whose mask lies inside the draw region is
    // returned in 'cached' and nothing is rasterized; a hit that the region would cut is rasterized again, cut as an uncached render cuts
    // it, because the clipped coverage of an edge is not guaranteed to equal the cut of the unclipped coverage. A miss is rasterized, and
    // when the draw region does not cut the glyph and the mask is small enough to keep, 'pending' holds the key that CompositeGlyph stores
    // the mask under. A glyph that collapses on the 24.8 grid is stored as an empty mask.
    private bool TryRasterizeGlyph(
        RenderContext context,
        IFontFaceRef face,
        uint glyphId,
        SyntheticStyle style,
        in Matrix3x2 glyph,
        in Matrix3x2 current,
        RectClip region,
        bool aliased,
        GlyphMaskCache? cache,
        int faceHash,
        out GlyphPlacement placement,
        out GlyphMask? cached,
        out GlyphCacheKey? pending)
    {
        cached = null;
        pending = null;
        GlyphCacheKey key = default;
        Path outline;
        if (cache is null)
        {
            outline = OutlineOf(face, glyphId, style.BoldWidth);
            if (outline.IsEmpty || !GlyphPlacement.TryCreate(in glyph, in current, out placement))
            {
                placement = default;
                return false;
            }
        }
        else
        {
            if (!GlyphPlacement.TryCreate(in glyph, in current, out placement))
            {
                placement = default;
                return false;
            }

            key = GlyphCacheKey.Create(SyntheticGlyphs.MaskKey(face, glyphId, style, in placement), faceHash, aliased);
            if (cache.TryGet(in key, out GlyphMask? found))
            {
                if (found!.IsEmpty)
                {
                    return false;
                }

                if (IsInside(found, in placement, region))
                {
                    cached = found;
                    return true;
                }
            }

            outline = OutlineOf(face, glyphId, style.BoldWidth);
            if (outline.IsEmpty)
            {
                return false;
            }
        }

        FlattenLocal(outline, placement);
        if (_edges.HasNonFinite)
        {
            HandlerGuards.ReportNonFinite(context, Opcode.DrawGlyphRun, "device coordinates");
            return false;
        }

        if (!_edges.HasBounds)
        {
            _ = cache?.Add(new GlyphMask(in key, 0, 0, 0, 0, []));
            return false;
        }

        // The local box: the bounds of the gridded edges rounded outward, cut to the draw region moved into the local frame. Double
        // arithmetic, cut before the conversion: the whole pixel is at most 2^30 away, so every limit fits in an int.
        RectangleF bounds = _edges.Bounds;
        double fullLeft = Math.Floor((double)bounds.X);
        double fullTop = Math.Floor((double)bounds.Y);
        double fullRight = Math.Ceiling((double)bounds.X + bounds.Width);
        double fullBottom = Math.Ceiling((double)bounds.Y + bounds.Height);
        double left = Math.Max(fullLeft, (double)region.Left - placement.WholeX);
        double top = Math.Max(fullTop, (double)region.Top - placement.WholeY);
        double right = Math.Min(fullRight, (double)region.Right - placement.WholeX);
        double bottom = Math.Min(fullBottom, (double)region.Bottom - placement.WholeY);
        if (!(right > left) || !(bottom > top))
        {
            return false;
        }

        var box = new HandlerGuards.PixelBox(checked((int)left), checked((int)top), checked((int)right), checked((int)bottom));
        if (!EdgeClipper.TryClip(context, Opcode.DrawGlyphRun, _edges, in box, _fixedEdges) || _fixedEdges.Count == 0)
        {
            return false;
        }

        // The edges were cut at the draw region; the coverage is needed for the pixels that the surface keeps.
        RectClip window = context.Clips.Window;
        double keptLeft = Math.Max(left, (double)window.Left - placement.WholeX);
        double keptTop = Math.Max(top, (double)window.Top - placement.WholeY);
        double keptRight = Math.Min(right, (double)window.Right - placement.WholeX);
        double keptBottom = Math.Min(bottom, (double)window.Bottom - placement.WholeY);
        if (!(keptRight > keptLeft) || !(keptBottom > keptTop))
        {
            return false;
        }

        box = new HandlerGuards.PixelBox(checked((int)keptLeft), checked((int)keptTop), checked((int)keptRight), checked((int)keptBottom));
        if (aliased)
        {
            AliasedScanConverter.Accumulate(_fixedEdges.Edges, in box, _cells);
        }
        else
        {
            CellAccumulator.Accumulate(_fixedEdges.Edges, in box, _cells);
        }

        // Only a mask of the whole glyph is stored: the box was not cut by the draw region or the window, and the cells have rows and columns.
        if (cache is not null
            && keptLeft == fullLeft && keptTop == fullTop && keptRight == fullRight && keptBottom == fullBottom
            && _cells.Bottom > _cells.Top && _cells.Right > _cells.Left
            && cache.Accepts((long)(_cells.Right - _cells.Left) * (_cells.Bottom - _cells.Top)))
        {
            pending = key;
        }

        return true;
    }

    // Tells whether a cached mask, moved to the whole pixel of a placement, lies inside the draw region. Long arithmetic: the whole pixel is at
    // most 2^30 away and the mask is far smaller than that.
    private static bool IsInside(GlyphMask mask, in GlyphPlacement placement, RectClip region)
    {
        long left = (long)mask.Left + placement.WholeX;
        long top = (long)mask.Top + placement.WholeY;
        return left >= region.Left && top >= region.Top && left + mask.Width <= region.Right && top + mask.Height <= region.Bottom;
    }

    // Sweeps the cells of one glyph row by row under the non-zero rule, moves each row by the whole pixel of the glyph, multiplies it by the
    // clip mask and composites it. Cancellation is checked before the first row and then every CancellationCheckRows rows of the run. With a
    // pending key, the rows are also written into a coverage array that is stored in the cache once every row is composited, so a render that
    // stops on an exception stores nothing.
    private void CompositeGlyph(
        RenderContext context,
        GlyphPlacement placement,
        bool aliased,
        ClipMask? mask,
        in SpanSource source,
        ref int sinceCheck,
        GlyphMaskCache? cache,
        GlyphCacheKey? pending)
    {
        Surface target = context.State.Target;
        int left = _cells.Left;
        int top = _cells.Top;
        int width = _cells.Right - left;
        byte[]? capture = pending is null ? null : new byte[(long)width * (_cells.Bottom - top)];
        for (int y = top; y < _cells.Bottom; y++)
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
                if (capture is not null)
                {
                    // A span outside the columns of the cells cannot be stored; the rows are still composited, and nothing is kept.
                    if (span.X < left || span.X + span.Length > left + width)
                    {
                        capture = null;
                    }
                    else
                    {
                        capture.AsSpan(((y - top) * width) + (span.X - left), span.Length).Fill(span.Coverage);
                    }
                }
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

        if (capture is not null)
        {
            _ = cache!.Add(new GlyphMask(pending!.Value, left, top, width, _cells.Bottom - top, capture));
        }
    }

    // Composites a cached mask as CompositeGlyph composites swept rows: row by row, with the spans that the sweeper would have made from the
    // same coverage (runs of equal non-zero coverage, SpanList keeps them canonical), so the compositor sees identical input and writes
    // identical bytes. The mask lies inside the draw region, so these sums are inside the surface.
    private void CompositeMask(RenderContext context, GlyphPlacement placement, GlyphMask glyph, ClipMask? mask, in SpanSource source, ref int sinceCheck)
    {
        Surface target = context.State.Target;
        int deviceLeft = glyph.Left + placement.WholeX;
        for (int row = 0; row < glyph.Height; row++)
        {
            if (sinceCheck == 0)
            {
                context.ThrowIfCancellationRequested();
            }

            sinceCheck = (sinceCheck + 1) % SpanCompositor.CancellationCheckRows;
            ReadOnlySpan<byte> coverage = glyph.Row(row);
            _placed.Clear();
            int x = 0;
            while (x < coverage.Length)
            {
                byte value = coverage[x];
                int end = x + 1;
                while (end < coverage.Length && coverage[end] == value)
                {
                    end++;
                }

                _placed.Add(deviceLeft + x, end - x, value);
                x = end;
            }

            if (_placed.Count == 0)
            {
                continue;
            }

            int deviceY = glyph.Top + row + placement.WholeY;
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

    // A 2 × 3 matrix in double precision, in the row-vector convention of spec 03 section 3, for the stroke centreline: composing the quantized
    // device matrix with the inverse transform in double keeps the centreline on the quantized placement within the rounding of one float.
    private readonly record struct DoubleMatrix(double M11, double M12, double M21, double M22, double M31, double M32)
    {
        internal bool IsFinite => double.IsFinite(M11) && double.IsFinite(M12) && double.IsFinite(M21)
            && double.IsFinite(M22) && double.IsFinite(M31) && double.IsFinite(M32);

        internal static DoubleMatrix From(Matrix3x2 m)
        {
            return new DoubleMatrix(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32);
        }

        // This matrix followed by another: a point is mapped by this one first.
        internal DoubleMatrix Multiply(in DoubleMatrix next)
        {
            return new DoubleMatrix(
                (M11 * next.M11) + (M12 * next.M21),
                (M11 * next.M12) + (M12 * next.M22),
                (M21 * next.M11) + (M22 * next.M21),
                (M21 * next.M12) + (M22 * next.M22),
                (M31 * next.M11) + (M32 * next.M21) + next.M31,
                (M31 * next.M12) + (M32 * next.M22) + next.M32);
        }

        // Maps a point and rounds it once to float; false when it leaves the range of a float.
        internal bool TryMap(Vector2 point, out Vector2 mapped)
        {
            double x = point.X;
            double y = point.Y;
            mapped = new Vector2((float)((x * M11) + (y * M21) + M31), (float)((x * M12) + (y * M22) + M32));
            return float.IsFinite(mapped.X) && float.IsFinite(mapped.Y);
        }
    }
}
