// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Raster.Clipping;

/// <summary>What a fill needs to know about the clip: the pixels it may change and the coverage mask inside them.</summary>
/// <param name="Box">The pixels the clip leaves; never empty for a view that <see cref="ClipStack.TryResolve"/> returned.</param>
/// <param name="Mask">The coverage inside <paramref name="Box"/>, or <see langword="null"/> when every pixel of the box has coverage 255.</param>
internal readonly record struct ClipView(RectClip Box, ClipMask? Mask);

/// <summary>The clip state that a layer hides while it is open and that <see cref="ClipStack.ExitLayer"/> restores (T25.05.01).</summary>
/// <param name="Floor">The index of the first open clip that was visible.</param>
/// <param name="BaseBox">The pixels of the surface that drawing went to.</param>
/// <param name="Window">The part of that surface whose pixels are kept.</param>
internal readonly record struct ClipFrame(int Floor, RectClip BaseBox, RectClip Window);

/// <summary>
/// The clips of a render: <c>PushClip</c> intersects the current clip with a path under its fill rule and antialias flag, <c>PopClip</c>
/// restores the previous clip exactly (spec 25 section 4.4, FR-RAS-070 to FR-RAS-074, RR-RAS-011, T25.01.07). <c>PushClipGlyphs</c> opens
/// the same kind of clip over the union of the glyph outlines of a run (<see cref="PushGlyphs"/>, FR-RAS-073, T25.01.08).
/// </summary>
/// <remarks>
/// <para>
/// <b>Two kinds of clip.</b> A path that is an axis-aligned rectangle on whole device pixels after the transform
/// (<see cref="RectClip.TryFromPath"/>) stays an integer <see cref="RectClip"/>: it cuts the box of every draw and no mask is ever rented
/// for it (FR-RAS-071). Every other path becomes an 8-bit <see cref="ClipMask"/> over the device bounds of the path rounded outward and
/// cut to the clip it is nested in (FR-RAS-072, FR-RAS-074). A rectangle nested in a mask clip keeps sharing the mask of the outer clip; a
/// mask nested in a mask multiplies the coverage of the outer one into its own with <see cref="Div255"/>, so the innermost mask is the
/// whole clip.
/// </para>
/// <para>
/// <b>Laziness.</b> <see cref="Push"/> only records the path, the transform, the fill rule and the antialias flag, and computes the box of
/// the clip. The mask is rasterized and rented from the <see cref="Surfaces.SurfacePool"/> by <see cref="TryResolve"/>, which the first
/// draw that can change a pixel calls (FR-RAS-074); a clip that nothing draws into costs nothing, and neither does a draw that the box
/// already excludes. The masks of all clips that are open and not built yet are built together, outermost first, because an inner mask
/// needs the outer one. <see cref="Pop"/> returns the mask of the clip it closes to the pool.
/// </para>
/// <para>
/// <b>Empty clips.</b> A clip whose box has no pixel (a path outside the clip it is nested in, a rectangle of no area, a path of no area,
/// or a path that cannot be placed on the surface) is empty, and so is every clip nested in it; drawing inside is skipped
/// (<see cref="TryResolve"/> returns <see langword="false"/>) and touches no pixel.
/// </para>
/// <para>
/// <b>Non-antialiased clips.</b> A clip whose antialias flag is off, or every clip of a render with <c>Antialias</c> off, is rasterized by
/// <see cref="AliasedScanConverter"/>: coverage is 0 or 255 by the winding number at the pixel centre (RR-RAS-011, FR-RAS-043).
/// </para>
/// <para>
/// A stack belongs to one render on one thread. <see cref="Reset"/> returns everything it holds and is called when the page ends,
/// whatever its outcome.
/// </para>
/// </remarks>
internal sealed class ClipStack : IDisposable
{
    private const int InitialCapacity = 16;

    private readonly ResourceBudget _budget;
    private readonly RectClip _pageBox;
    private readonly RectClip _pageWindow;
    private RectClip _baseBox;
    private RectClip _window;
    private Node[]? _nodes;
    private int _count;
    private int _floor;
    private Scratch? _scratch;

    /// <summary>Initializes a stack with no clip: every pixel of a box is open.</summary>
    /// <param name="budget">The budget that the buffers of the mask builder are rented from.</param>
    /// <param name="baseBox">The pixels of the surface that drawing goes to.</param>
    /// <param name="window">The part of the surface whose pixels are kept (<see cref="Surfaces.Surface.Window"/>), or <see langword="null"/> for all of it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    internal ClipStack(ResourceBudget budget, RectClip baseBox, RectClip? window = null)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _budget = budget;
        _pageBox = baseBox;
        _pageWindow = window ?? baseBox;
        _baseBox = baseBox;
        _window = _pageWindow;
    }

    /// <summary>
    /// Gets the part of the surface whose pixels are kept. The boxes of the clips are not cut to it, because the edges of a path are cut
    /// and rounded at the box of a draw: the coverage of a pixel would depend on the window. Masks and coverage cells are kept for it only.
    /// </summary>
    internal RectClip Window => _window;

    /// <summary>Gets the number of open clips of the surface that drawing goes to (the clips outside an open layer are hidden, see <see cref="EnterLayer"/>).</summary>
    internal int Depth => _count - _floor;

    /// <summary>Gets the pixels that the current clip leaves open: the surface when no clip is open.</summary>
    internal RectClip Box => _count == _floor ? _baseBox : _nodes![_count - 1].Box;

    /// <summary>Gets a value that tells whether the current clip leaves no pixel, so that drawing can be skipped.</summary>
    internal bool IsEmpty => Box.IsEmpty;

    /// <summary>Gets a value that tells whether the current clip has a coverage mask, built or not yet built.</summary>
    internal bool HasMask => Owner >= 0;

    /// <summary>Gets the number of masks that were built since the stack was created (a test hook; it has no effect on the output).</summary>
    internal long MasksBuilt { get; private set; }

    private int Owner => _count == _floor ? -1 : _nodes![_count - 1].Owner;

    /// <summary>
    /// Intersects the current clip with the path of a <c>PushClip</c> under its fill rule and antialias flag. Rents nothing: a mask is
    /// built when a draw needs it. Always opens one clip, so that the matching <see cref="Pop"/> has something to close; a clip that
    /// cannot be placed is an empty one.
    /// </summary>
    /// <remarks>
    /// The executor calls this after it pushed the state of the clip, so <see cref="RasterState.ClipBounds"/> of the context already holds
    /// the device bounds of the clip path cut to the clips around it; they size the mask.
    /// </remarks>
    /// <param name="context">The context of the render, with the state of the new clip scope.</param>
    /// <param name="view">The command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    internal void Push(RenderContext context, PushClipView view)
    {
        ArgumentNullException.ThrowIfNull(context);
        Path? path = null;
        if (context.Page is { } page)
        {
            page.Resources.Paths.TryGet(view.Path, out path);
        }

        Open(context, path, context.State.Transform, view.FillRule, view.Antialias);
    }

    /// <summary>
    /// Intersects the current clip with the glyph outlines of the run of a <c>PushClipGlyphs</c> (FR-RAS-073, T25.01.08): the union of the
    /// outlines, placed by <see cref="GlyphClipBuilder"/> exactly as the glyph fills place them, is one path that is rasterized together
    /// under the non-zero rule with antialiasing, so overlapping glyphs never exceed coverage 255, and from here on the clip is the one
    /// that <see cref="Push"/> makes of that path: an axis-aligned rectangle on whole pixels needs no mask, any other outline becomes a mask
    /// that is built lazily at the first draw and multiplied into the clip it is nested in. A run without outlines, a run that cannot be
    /// placed on the surface and a glyph-run resource that is not a glyph run are an empty clip.
    /// </summary>
    /// <remarks>
    /// The executor calls this after it pushed the state of the clip with unknown bounds; the device bounds of the outlines are cut into
    /// <see cref="RasterState.ClipBounds"/> here, so that the guards of the drawing handlers see them as they see those of a path clip.
    /// </remarks>
    /// <param name="context">The context of the render, with the state of the new clip scope.</param>
    /// <param name="view">The command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    internal void PushGlyphs(RenderContext context, PushClipGlyphsView view)
    {
        ArgumentNullException.ThrowIfNull(context);
        Path? outline = null;
        if (!Box.IsEmpty && !context.State.IsClipEmpty && GlyphClipBuilder.TryBuildOutline(context, view.GlyphRun, out Path built) && !built.IsEmpty)
        {
            // The outline is in device space: its glyphs were placed with their quantized transforms (T25.10.01).
            context.State.NarrowClip(built.Bounds);
            outline = built;
        }
        else
        {
            context.State.NarrowClip(default);
        }

        Open(context, outline, Matrix3x2.Identity, FillRule.NonZero, antialias: true);
    }

    /// <summary>
    /// Opens a clip around a layer (<c>LayerParams.ClipPathId</c>, FR-RAS-200): the same clip that <see cref="Push"/> makes of a path under
    /// the non-zero rule with antialiasing, but of a path that no command carries. It is built lazily like any other and applies when the
    /// layer is composited, not to its content. A <see langword="null"/> path (a clip that cannot be found) is an empty clip.
    /// </summary>
    /// <remarks>The caller has narrowed <see cref="RasterState.ClipBounds"/> to the device bounds of the path, as the executor does for a <c>PushClip</c>.</remarks>
    /// <param name="context">The context of the render, with the state of the layer scope.</param>
    /// <param name="path">The clip path in the space of the <c>PushLayer</c> command, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    internal void PushLayerClip(RenderContext context, Path? path)
    {
        ArgumentNullException.ThrowIfNull(context);
        Open(context, path, context.State.Transform, FillRule.NonZero, antialias: true);
    }

    /// <summary>
    /// Starts the clips of a layer surface: until <see cref="ExitLayer"/>, no clip that is open now applies, and the box of a draw with no
    /// clip of its own is <paramref name="box"/>, the pixels of the layer surface in its own device space. The clips around the layer
    /// are in the space of its parent; they cut the layer when it is composited onto the parent.
    /// </summary>
    /// <param name="box">The pixels of the layer surface, <c>[0, width) × [0, height)</c>, or <see cref="RectClip.Empty"/> for a layer whose content is skipped.</param>
    /// <param name="window">The part of the layer surface whose pixels are kept, or <see langword="null"/> for all of it.</param>
    /// <returns>What <see cref="ExitLayer"/> needs to restore.</returns>
    internal ClipFrame EnterLayer(RectClip box, RectClip? window = null)
    {
        var saved = new ClipFrame(_floor, _baseBox, _window);
        _floor = _count;
        _baseBox = box;
        _window = window ?? box;
        return saved;
    }

    /// <summary>
    /// Ends the clips of a layer surface: closes the clips that are still open inside it (none, when the scopes are balanced), returning
    /// their masks, and makes the clips that <see cref="EnterLayer"/> hid current again.
    /// </summary>
    /// <param name="saved">The value that <see cref="EnterLayer"/> returned.</param>
    internal void ExitLayer(ClipFrame saved)
    {
        while (_count > _floor)
        {
            Pop();
        }

        _floor = saved.Floor;
        _baseBox = saved.BaseBox;
        _window = saved.Window;
    }

    /// <summary>Closes clips until no more than <paramref name="depth"/> of them are open on the current surface.</summary>
    /// <param name="depth">The number of clips to keep.</param>
    internal void PopTo(int depth)
    {
        while (Depth > depth)
        {
            Pop();
        }
    }

    /// <summary>
    /// Closes the innermost clip, returning its mask to the pool, and restores the clip that was current before it exactly. Does nothing
    /// when no clip is open on the current surface.
    /// </summary>
    internal void Pop()
    {
        if (_count <= _floor)
        {
            return;
        }

        ref Node node = ref _nodes![--_count];
        node.Mask?.Dispose();
        node = default;
    }

    /// <summary>
    /// Gives the clip that a draw has to respect, building the masks of the open clips that were not needed until now (FR-RAS-074).
    /// </summary>
    /// <param name="context">The context of the render; the masks are rented from its surface pool and its cancellation is observed.</param>
    /// <param name="view">The box and the mask, when the result is <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the clip leaves no pixel, so that the draw is skipped.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled while a mask was built.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A mask or its buffers do not fit in the memory budget.</exception>
    internal bool TryResolve(RenderContext context, out ClipView view)
    {
        ArgumentNullException.ThrowIfNull(context);
        view = default;
        if (IsEmpty)
        {
            return false;
        }

        int owner = Owner;
        if (owner < 0)
        {
            view = new ClipView(Box, null);
            return true;
        }

        BuildMasks(context, owner);
        if (IsEmpty)
        {
            return false;
        }

        view = new ClipView(Box, _nodes![Owner].Mask);
        return true;
    }

    /// <summary>Closes every open clip, returns every mask and the buffers of the mask builder, and forgets every path. The stack can be used again.</summary>
    internal void Reset()
    {
        if (_nodes is not null)
        {
            for (int i = 0; i < _count; i++)
            {
                _nodes[i].Mask?.Dispose();
            }

            ArrayPool<Node>.Shared.Return(_nodes, clearArray: true);
            _nodes = null;
        }

        _count = 0;
        _floor = 0;
        _baseBox = _pageBox;
        _window = _pageWindow;
        _scratch?.Dispose();
        _scratch = null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Reset();
    }

    // Opens the clip of a path in the space that transform maps to device space (null for a clip with no shape: empty).
    // RasterState.ClipBounds holds the device bounds of the path cut to the clips around it.
    private void Open(RenderContext context, Path? path, Matrix3x2 transform, FillRule rule, bool antialias)
    {
        RectClip parentBox = Box;
        int parentOwner = Owner;
        var node = new Node { Box = default, Owner = -1, ParentOwner = parentOwner };
        if (!parentBox.IsEmpty && !context.State.IsClipEmpty && path is not null)
        {
            if (RectClip.TryFromPath(path, in transform, out RectClip rectangle))
            {
                node.Box = parentBox.Intersect(rectangle);
                node.Owner = node.Box.IsEmpty ? -1 : parentOwner;
            }
            else
            {
                var box = RectClip.FromBoundsOutward(context.State.ClipBounds, parentBox);
                if (!box.IsEmpty)
                {
                    node.Box = box;
                    node.Path = path;
                    node.Transform = transform;
                    node.Rule = rule;
                    node.Antialias = antialias;
                    node.Owner = _count;
                }
            }
        }

        Append(node);
    }

    private void Append(Node node)
    {
        if (_nodes is null)
        {
            _nodes = ArrayPool<Node>.Shared.Rent(InitialCapacity);
        }
        else if (_count == _nodes.Length)
        {
            Node[] larger = ArrayPool<Node>.Shared.Rent(checked(_nodes.Length * 2));
            Array.Copy(_nodes, larger, _count);
            ArrayPool<Node>.Shared.Return(_nodes, clearArray: true);
            _nodes = larger;
        }

        _nodes[_count++] = node;
    }

    // Builds every mask up to the one at index owner that is not built, outermost first. A clip that cannot be rasterized (a path that
    // leaves no coverage, or that has coordinates which are not finite) turns itself and every clip nested in it into an empty clip.
    private void BuildMasks(RenderContext context, int owner)
    {
        for (int i = _floor; i <= owner; i++)
        {
            ref Node node = ref _nodes![i];
            if (node.Path is null || node.Mask is not null || node.Box.IsEmpty)
            {
                continue;
            }

            if (!BuildMask(context, i))
            {
                for (int j = i; j < _count; j++)
                {
                    _nodes[j].Box = default;
                    _nodes[j].Owner = -1;
                }

                return;
            }
        }
    }

    // Rasterizes the path of a clip into a mask over its box. False when the clip excludes every pixel.
    private bool BuildMask(RenderContext context, int index)
    {
        ref Node node = ref _nodes![index];
        RectClip box = node.Box;
        Scratch scratch = _scratch ??= new Scratch(_budget);
        var pixels = new HandlerGuards.PixelBox(box.Left, box.Top, box.Right, box.Bottom);

        scratch.Edges.Clear();
        scratch.Flattener.Flatten(node.Path!, node.Transform, scratch.Edges);
        if (!EdgeClipper.TryClip(context, Opcode.PushClip, scratch.Edges, in pixels, scratch.FixedEdges) || scratch.FixedEdges.Count == 0)
        {
            return false;
        }

        // Only the kept pixels need a mask; the edges were cut at the box of the clip, so their coverage does not depend on the window.
        box = box.Intersect(_window);
        if (box.IsEmpty)
        {
            return false;
        }

        pixels = new HandlerGuards.PixelBox(box.Left, box.Top, box.Right, box.Bottom);

        // Pixel-centre sampling for a clip without antialiasing, or for a render without it (RR-RAS-011).
        bool aliased = AliasedScanConverter.IsAliased(context, node.Antialias);
        if (aliased)
        {
            AliasedScanConverter.Accumulate(scratch.FixedEdges.Edges, in pixels, scratch.Cells);
        }
        else
        {
            CellAccumulator.Accumulate(scratch.FixedEdges.Edges, in pixels, scratch.Cells);
        }

        ClipMask? outer = node.ParentOwner >= 0 ? _nodes[node.ParentOwner].Mask : null;
        ClipMask mask = context.Surfaces.RentMask(box.Left, box.Top, box.Width, box.Height);
        node.Mask = mask;
        MasksBuilt++;

        CellBuffer cells = scratch.Cells;
        int first = Math.Max(cells.Top, box.Top);
        int last = Math.Min(cells.Bottom, box.Bottom);
        int sinceCheck = 0;
        for (int y = first; y < last; y++)
        {
            if (sinceCheck == 0)
            {
                context.ThrowIfCancellationRequested();
            }

            sinceCheck = (sinceCheck + 1) % SpanCompositor.CancellationCheckRows;
            if (aliased)
            {
                AliasedScanConverter.SweepRow(cells, y, node.Rule, scratch.Spans);
            }
            else
            {
                RowSweeper.SweepRow(cells, y, node.Rule, scratch.Spans);
            }

            WriteRow(context.Simd.Kernels, mask, outer, y, scratch.Spans.Spans);
        }

        return true;
    }

    // Writes the spans of one row into the mask, multiplied by the coverage of the mask of the clip around it.
    private static void WriteRow(SimdKernelSet kernels, ClipMask mask, ClipMask? outer, int y, ReadOnlySpan<CoverageSpan> spans)
    {
        Span<byte> row = mask.GetRow(y);
        ReadOnlySpan<byte> outerRow = default;
        if (outer is not null)
        {
            if (y < outer.Top || y >= outer.Bottom)
            {
                return;
            }

            outerRow = outer.GetRow(y);
        }

        foreach (CoverageSpan span in spans)
        {
            int start = Math.Max(span.X, mask.Left);
            int end = (int)Math.Min((long)span.X + span.Length, mask.Right);
            if (outer is null)
            {
                if (end > start)
                {
                    row[(start - mask.Left)..(end - mask.Left)].Fill(span.Coverage);
                }

                continue;
            }

            // The outer mask covers at least the pixels of this one.
            start = Math.Max(start, outer.Left);
            end = Math.Min(end, outer.Right);
            if (end > start)
            {
                Span<byte> values = row[(start - mask.Left)..(end - mask.Left)];
                outerRow[(start - outer.Left)..(end - outer.Left)].CopyTo(values);
                if (span.Coverage != 255)
                {
                    SpanKernels.Multiply(kernels, values, span.Coverage);
                }
            }
        }
    }

    // What one open clip is: its box, where its coverage comes from and, for a clip with a mask, how to rasterize it.
    private struct Node
    {
        // The pixels the clip leaves, cut to the clips around it; empty for an empty clip.
        internal RectClip Box;

        // The index of the clip whose mask is the coverage inside Box (this clip, or the one that this clip shares it with), or -1 when
        // every pixel of the box has coverage 255.
        internal int Owner;

        // The Owner of the clip that this one is nested in: its mask is multiplied into this clip's mask.
        internal int ParentOwner;

        // What a clip with a mask rasterizes from; null for a rectangle, an inherited clip and an empty clip.
        internal Path? Path;
        internal Matrix3x2 Transform;
        internal FillRule Rule;
        internal bool Antialias;

        // The mask of this clip once it is built; the clip owns it.
        internal ClipMask? Mask;
    }

    // The buffers that rasterize a mask, rented from the budget when the first mask is built and kept until the page ends.
    private sealed class Scratch : IDisposable
    {
        internal Scratch(ResourceBudget budget)
        {
            Edges = new EdgeList(budget);
            FixedEdges = new FixedEdgeList(budget);
            Cells = new CellBuffer(budget);
            Spans = new SpanList(budget);
        }

        internal DeviceFlattener Flattener { get; } = new();

        internal EdgeList Edges { get; }

        internal FixedEdgeList FixedEdges { get; }

        internal CellBuffer Cells { get; }

        internal SpanList Spans { get; }

        public void Dispose()
        {
            Spans.Dispose();
            Cells.Dispose();
            FixedEdges.Dispose();
            Edges.Dispose();
        }
    }
}
